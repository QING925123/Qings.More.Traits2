using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using QING_Traits.TraitRaritySystem;

namespace QING_Traits
{
    /// <summary>
    /// 生体发电机 - 建筑主类
    /// 
    /// 继承 Building_ContainerBase<Pawn> → 利用框架的容器系统和处理流程
    /// 持续运行模式：殖民者躺入后生理冻结，根据特性稀有度提供动态电力输出
    /// 最高输出 25000W，离开时获得"低温休眠症"惩罚
    /// </summary>
    public class Building_BioGenerator : Building_ContainerBase<Pawn>, IThingHolderWithDrawnPawn
    {
        #region 常量定义

        private CompBioGenerator bioComp;
        private const string CryptosleepSicknessDefName = "CryptosleepSickness";
        private const float MaxPowerOutput = 25000f;

        /// <summary> 缓存的电力输出值（进入时一次性计算，之后不再重复计算） </summary>
        private float cachedPowerOutput = -1f;

        #endregion

        #region 属性

        public CompBioGenerator BioComp
        {
            get
            {
                bioComp ??= GetComp<CompBioGenerator>();
                return bioComp;
            }
        }

        /// <summary> 当前容器内的Pawn（便捷属性） </summary>
        public Pawn Occupant => GetSubject();

        #endregion

        #region 框架配置 - 持续运行模式

        /// <summary> 持续运行模式：发电机持续输出电力直到手动弹出 </summary>
        protected override bool IsContinuousOperation => true;

        #endregion

        #region 基类方法重写

        /// <summary> 验证是否可以接受该Pawn进入容器 </summary>
        protected override bool CanAccept(Pawn pawn)
        {
            if (pawn == null || pawn.Dead) return false;
            if (!pawn.IsColonist) return false;
            return true;
        }

        /// <summary>
        /// 显式override Tick() — 解决多人联机模组对开放泛型基类Tick()的Harmony补丁失败问题
        /// Multiplayer扫描到具体类型 Building_BioGenerator 时可以正常打补丁
        /// DoContainerTick()替代了基类的Tick逻辑，避免开放泛型导致Harmony失败
        /// </summary>
        protected override void Tick()
        {
            base.Tick();
            DoContainerTick();
        }

        /// <summary> 处理开始时触发 - 一次性计算电力输出并缓存 </summary>
        protected override void OnProcessingStarted()
        {
            Pawn pawn = GetSubject();
            if (pawn != null)
            {
                float rawOutput = CalculatePowerOutput(pawn);
                cachedPowerOutput = Mathf.Clamp(rawOutput, 0f, MaxPowerOutput);

                CompBioGenerator comp = BioComp;
                if (comp != null && cachedPowerOutput > 0)
                {
                    comp.SetPowerOutput(cachedPowerOutput);
                }
            }
        }

        /// <summary> 持续运行模式下的Tick回调 - 使用缓存的电力输出值 </summary>
        protected override void OnContinuousOperationTick()
        {
            CompBioGenerator comp = BioComp;
            if (comp == null) return;

            if (HasSubject() && cachedPowerOutput > 0)
            {
                if (!comp.PowerOn)
                {
                    comp.SetPowerOutput(cachedPowerOutput);
                }
            }
            else
            {
                if (comp.PowerOn)
                {
                    comp.SetPowerOutput(0f);
                }
            }
        }

        /// <summary> 弹出前的回调 - 重置电力输出并应用惩罚 </summary>
        protected override void OnBeforeEject()
        {
            CompBioGenerator comp = BioComp;
            comp?.SetPowerOutput(0f);

            cachedPowerOutput = -1f;

            Pawn pawn = GetSubject();
            if (pawn != null)
            {
                ApplyCryptosleepSickness(pawn);
            }
        }

        #endregion

        #region 电力计算

        private float CalculatePowerOutput(Pawn pawn)
        {
            if (pawn?.story?.traits == null) return 0f;

            float totalPower = 0f;
            List<Trait> traits = pawn.story.traits.allTraits;

            for (int i = 0; i < traits.Count; i++)
            {
                Trait trait = traits[i];
                RarityType rarity = TraitColorLoader.GetTraitRarityType(trait.def, trait.Degree);

                totalPower += rarity switch
                {
                    RarityType.B => -100f,
                    RarityType.N => 100f,
                    RarityType.R => 200f,
                    RarityType.SR => 600f,
                    RarityType.SSR => 1800f,
                    RarityType.UR => 5400f,
                    _ => 0f
                };
            }

            return totalPower;
        }

        #endregion

        #region 惩罚管理

        private void ApplyCryptosleepSickness(Pawn pawn)
        {
            if (pawn?.health == null) return;
            HediffDef sicknessDef = DefDatabase<HediffDef>.GetNamedSilentFail(CryptosleepSicknessDefName);
            if (sicknessDef == null) return;

            Hediff existing = pawn.health.hediffSet.GetFirstHediffOfDef(sicknessDef);
            if (existing != null)
                existing.Severity = Mathf.Min(existing.Severity + 0.5f, 1.0f);
            else
            {
                Hediff sickness = HediffMaker.MakeHediff(sicknessDef, pawn);
                sickness.Severity = 0.5f;
                pawn.health.AddHediff(sickness);
            }
        }

        #endregion

        #region IThingHolderWithDrawnPawn 接口实现

        public override float HeldPawnDrawPos_Y => DrawPos.y - 0.08108108f;
        public override float HeldPawnBodyAngle => Rotation.Opposite.AsAngle;
        public override PawnPosture HeldPawnPosture => PawnPosture.LayingOnGroundNormal;

        #endregion

        #region Gizmo → 选择置入 + 弹出

        /// <summary> 添加自定义Gizmo（选择Pawn按钮） </summary>
        protected override IEnumerable<Gizmo> GetCustomGizmos()
        {
            // 空置 → "选择置入"（点击殖民者将其装入）
            if (!HasSubject())
            {
                yield return new Command_Action
                {
                    defaultLabel = "QING_BioGenerator_SelectPawn".Translate(),
                    defaultDesc = "QING_BioGenerator_SelectPawnDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/Commands/EnterCryptosleep", true),
                    action = delegate { StartTargeting(); },
                };
            }

            // 有殖民者 → "弹出"
            if (HasSubject())
            {
                yield return new Command_Action
                {
                    defaultLabel = "QING_BioGenerator_Eject".Translate(),
                    defaultDesc = "QING_BioGenerator_EjectDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel"),
                    action = delegate { EjectAll(); },
                };
            }
        }

        /// <summary> 开启目标选择器：选择要装入的殖民者 </summary>
        private void StartTargeting()
        {
            Find.Targeter.BeginTargeting(
                BioGeneratorTargetingParams(),
                delegate (LocalTargetInfo target) { TryLoadViaTargeter(target); }
            );
        }

        private static TargetingParameters BioGeneratorTargetingParams()
        {
            TargetingParameters tp = new()
            {
                canTargetPawns = true,
                canTargetBuildings = false,
                canTargetItems = false,
                validator = target =>
                    {
                        return target.Thing is Pawn p && p.IsColonist && !p.Dead && p.Spawned;
                    }
            };
            return tp;
        }

        private void TryLoadViaTargeter(LocalTargetInfo target)
        {
            if (target.Thing is not Pawn pawn) return;
            if (!CanAccept(pawn)) return;

            // 发出的 Job 让殖民者自己走到建筑进入
            pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.EnterBuilding, this), new JobTag?(JobTag.Misc), false);
        }

        #endregion

        #region 检视面板

        public override string GetInspectString()
        {
            StringBuilder sb = new();
            sb.Append(base.GetInspectString());

            if (HasSubject())
            {
                Pawn pawn = Occupant;
                if (pawn != null)
                {
                    if (sb.Length > 0) sb.AppendLine();
                    sb.Append("QING_BioGenerator_Occupant".Translate(pawn.LabelShortCap));

                    if (BioComp != null && BioComp.PowerOn && cachedPowerOutput > 0)
                    {
                        sb.AppendLine();
                        sb.Append("QING_BioGenerator_PowerOutput".Translate(cachedPowerOutput.ToString("F0")));
                    }
                }
            }
            else
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.Append("QING_BioGenerator_Empty".Translate());
            }

            return sb.ToString();
        }

        #endregion

        #region 右键菜单

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            if (CanAccept(selPawn))
            {
                yield return FloatMenuUtility.DecoratePrioritizedTask(
                    new FloatMenuOption("EnterBuilding".Translate(this),
                        delegate { SelectPawn(selPawn); }),
                    selPawn, this);
            }
            else
            {
                yield return new FloatMenuOption("QING_BioGenerator_ColonistOnly".Translate(), null);
            }
        }

        protected override void SelectPawn(Pawn pawn)
        {
            pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.EnterBuilding, this), new JobTag?(JobTag.Misc), false);
        }

        #endregion

        #region 序列化

        public override void ExposeData()
        {
            base.ExposeData();
        }

        #endregion
    }
}