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

        /// <summary>
        /// 待搬运的目标：已通过"选择置入"指定、尚未进入容器、且仍然有效的Pawn
        /// 用于"取消装载"Gizmo 与检视面板的等待搬运提示
        /// </summary>
        private Pawn PendingPawn
        {
            get
            {
                // 防御性检查：目标可能已经死亡或被销毁（例如囚犯在等待搬运期间被击杀）
                if (selectedPawn == null) return null;
                if (selectedPawn.Destroyed || selectedPawn.Dead) return null;
                return selectedPawn;
            }
        }

        #endregion

        #region 框架配置 - 持续运行模式

        /// <summary> 持续运行模式：发电机持续输出电力直到手动弹出 </summary>
        protected override bool IsContinuousOperation => true;

        #endregion

        #region 基类方法重写

        /// <summary>
        /// 验证是否可以接受该Pawn进入容器
        /// 放行范围：殖民者 / 本殖民地囚犯 / 奴隶（与原版基因提取仓一致）
        /// 生体发电机本身是"人体能源设备"，囚犯与奴隶同样可以作为能源投入
        /// </summary>
        protected override bool CanAccept(Pawn pawn)
        {
            if (pawn == null || pawn.Dead) return false;
            // 必须是类人生物（动物、机械体不可作为能源）
            if (!pawn.RaceProps.Humanlike) return false;
            // 排除任务借宿者（Quest Lodger），与原版基因提取仓保持一致的防白嫖规则
            if (pawn.IsQuestLodger()) return false;

            return pawn.IsColonist || pawn.IsPrisonerOfColony || pawn.IsSlaveOfColony;
        }

        /// <summary>
        /// 该Pawn是否必须依靠搬运工才能进入容器
        /// 判定条件与原版基因提取仓的搬运条件保持一致：本殖民地囚犯 / 倒地 / 丧失移动能力
        /// </summary>
        private static bool NeedsCarrier(Pawn pawn)
        {
            if (pawn == null) return false;
            if (pawn.IsPrisonerOfColony || pawn.Downed) return true;
            return pawn.health?.capacities != null && !pawn.health.capacities.CapableOf(PawnCapacityDefOf.Moving);
        }

        /// <summary>
        /// 覆盖基类判定，附加"取消装载"保护：
        /// 对需要搬运工的目标（囚犯 / 倒地者），必须仍处于"已选中"状态才允许交付。
        /// 这样玩家点击"取消装载"清空 selectedPawn 后，已在路上的搬运工会因
        /// JobDriver_CarryToBuilding 的 FailOn 条件立即中止并放下目标。
        /// （原版基因提取仓没有这一步，取消后搬运工仍会把目标送进去）
        /// </summary>
        public override AcceptanceReport CanAcceptPawn(Pawn pawn)
        {
            AcceptanceReport report = base.CanAcceptPawn(pawn);
            if (!report.Accepted) return report;

            if (NeedsCarrier(pawn) && selectedPawn != pawn)
            {
                return "QING_BioGenerator_LoadCancelled".Translate();
            }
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
                if (trait == null || trait.Suppressed) continue;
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
            Pawn pending = PendingPawn;

            // 空置 → "选择置入"（点击殖民者/囚犯/奴隶将其装入）
            if (!HasSubject())
            {
                yield return new Command_Action
                {
                    defaultLabel = "QING_BioGenerator_SelectPawn".Translate(),
                    defaultDesc = "QING_BioGenerator_SelectPawnDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/Commands/EnterCryptosleep", true),
                    action = delegate { StartTargeting(); },
                };

                // 已指定目标但尚未被送入（例如囚犯正在等待搬运工）→ 允许反悔
                if (pending != null)
                {
                    yield return new Command_Action
                    {
                        defaultLabel = "QING_BioGenerator_CancelLoad".Translate(),
                        defaultDesc = "QING_BioGenerator_CancelLoadDesc".Translate(),
                        icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel", true),
                        action = delegate { CancelLoad(); },
                    };
                }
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

        /// <summary>
        /// 取消装载：清空已选中的目标，并中断目标自身正在执行的"进入建筑"任务
        /// 清空后，仍在路上的搬运工会因 CanAcceptPawn 判定失败而自动中止（见上方覆盖）
        /// </summary>
        private void CancelLoad()
        {
            Pawn pending = PendingPawn;
            if (pending != null && pending.CurJobDef == JobDefOf.EnterBuilding)
            {
                pending.jobs.EndCurrentJob(JobCondition.InterruptForced);
            }

            selectedPawn = null;
        }

        /// <summary> 开启目标选择器：选择要装入的Pawn（殖民者/囚犯/奴隶） </summary>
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
                        // 殖民者 / 本殖民地囚犯 / 奴隶 均可作为能源
                        // 更严格的活体、类人、非任务借宿者校验由 CanAccept 二次把关
                        return target.Thing is Pawn p
                            && p.Spawned && !p.Dead
                            && (p.IsColonist || p.IsPrisonerOfColony || p.IsSlaveOfColony);
                    }
            };
            return tp;
        }

        private void TryLoadViaTargeter(LocalTargetInfo target)
        {
            if (target.Thing is not Pawn pawn) return;
            if (!CanAccept(pawn)) return;

            // 统一走 SelectPawn 入口：
            // - 能自主行走的非囚犯（殖民者/奴隶）→ 下达 EnterBuilding Job，本人走进去
            // - 囚犯 / 倒地者 → 仅记录为选中目标，由 WorkGiver_CarryToBioGenerator 派搬运工搬入
            SelectPawn(pawn);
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
                Pawn pending = PendingPawn;
                if (sb.Length > 0) sb.AppendLine();

                if (pending != null && NeedsCarrier(pending))
                {
                    // 已选中囚犯/倒地者，正在等待搬运工送入
                    sb.Append("QING_BioGenerator_WaitingForCarrier".Translate(pending.LabelShortCap));
                }
                else
                {
                    sb.Append("QING_BioGenerator_Empty".Translate());
                }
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

        /// <summary>
        /// 选择要装入的Pawn（对齐原版 Building_Enterable 语义）
        ///
        /// 分支逻辑：
        /// 1. 能自主行走的非囚犯（殖民者 / 奴隶）→ 直接下达 EnterBuilding Job，本人走入
        /// 2. 囚犯 / 倒地者 → 只记录 selectedPawn，交由 WorkGiver_CarryToBioGenerator 派遣搬运工
        /// </summary>
        protected override void SelectPawn(Pawn pawn)
        {
            if (pawn == null) return;

            // 记录选中目标（建筑会向该目标绘制一条连线提示）
            selectedPawn = pawn;

            // 囚犯无法执行"进入建筑"任务、倒地者无法行走 → 交给搬运工处理
            if (!pawn.IsPrisonerOfColony && !pawn.Downed)
            {
                pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.EnterBuilding, this), new JobTag?(JobTag.Misc), false);
            }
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