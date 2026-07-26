using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace QING_Traits
{
    /// <summary>
    /// 共鸣场发生器 - 特性广播建筑
    /// 
    /// 功能概述：
    /// 1. 可放入神经接口插槽（Apparel_NeuralInterfaceSlot）
    /// 2. 插槽有储存的特性时，使所有殖民者获得该特性
    /// 3. 弹出插槽后，移除所有殖民者获得的特性
    /// 4. 弹出后进入5天冷却时间
    /// 
    /// 技术架构：
    /// - 继承 Building + 实现 IThingHolder 接口用于存放神经接口插槽
    /// - 使用 Rare ticker 进行周期性检查（性能优化）
    /// - 维护受影响的殖民者列表用于精确移除特性
    /// </summary>
    public class Building_ResonanceFieldGenerator : Building, IThingHolder
    {
        #region 常量定义

        private const float CooldownDays = 5f;
        private const int CheckIntervalTicks = 250;

        #endregion

        #region 容器系统

        private ThingOwner innerContainer;

        public ThingOwner GetDirectlyHeldThings() => this.innerContainer;

        #endregion

        #region 状态管理

        private long lastEjectTick = -1L;
        private bool isBroadcasting = false;

        private TraitDef activeTraitDef;
        private int activeTraitDegree;
        private Dictionary<SkillDef, int> activeSkillGains;
        private List<SkillDef> activeForcedPassions;

        private List<Pawn> affectedPawns = [];

        public bool HasSlot => this.innerContainer.Count > 0;
        public bool IsOnCooldown => this.lastEjectTick >= 0 && Find.TickManager.TicksGame - this.lastEjectTick < CooldownDays * 60000L;
        
        /// <summary>
        /// 是否正在广播 - 需要满足所有条件且地图上只有一座共鸣场发生器
        /// </summary>
        public bool IsBroadcasting => this.isBroadcasting && !IsOnCooldown && this.HasSlot && this.HasStoredTrait() && IsOnlyActiveGenerator();

        /// <summary>
        /// 检查是否是唯一活跃的共鸣场发生器（地图上只能有一座生效）
        /// </summary>
        private bool IsOnlyActiveGenerator()
        {
            if (this.Map == null || !this.Spawned) return false;

            int activeCount = 0;
            foreach (var building in this.Map.listerBuildings.AllBuildingsColonistOfDef(ThingDef.Named("QING_ResonanceFieldGenerator")))
            {
                if (building is Building_ResonanceFieldGenerator gen && gen.Spawned && !gen.Destroyed && gen.HasSlot && !gen.IsOnCooldown)
                {
                    activeCount++;
                    if (activeCount > 1) return false;
                }
            }
            return activeCount == 1;
        }

        public float CooldownRemainingDays
        {
            get
            {
                if (!IsOnCooldown) return 0f;
                long ticksRemaining = (long)(CooldownDays * 60000L) - (Find.TickManager.TicksGame - this.lastEjectTick);
                return Mathf.Max(0f, ticksRemaining / 60000f);
            }
        }

        #endregion

        #region 初始化

        public Building_ResonanceFieldGenerator()
        {
            this.innerContainer = new ThingOwner<Thing>(this, false);
        }

        #endregion

        #region 核心逻辑 - 插槽操作

        public Apparel_NeuralInterfaceSlot GetSlot()
        {
            if (!HasSlot) return null;
            return this.innerContainer[0] as Apparel_NeuralInterfaceSlot;
        }

        public bool HasStoredTrait()
        {
            Apparel_NeuralInterfaceSlot slot = GetSlot();
            if (slot == null) return false;
            return !slot.IsEmpty;
        }

        public bool TryInsertSlot(Thing slot)
        {
            if (slot == null) return false;
            if (slot is not Apparel_NeuralInterfaceSlot neuralSlot) return false;
            if (this.HasSlot)
            {
                Messages.Message("QING_Resonance_SlotAlreadyInserted".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }
            if (this.IsOnCooldown)
            {
                Messages.Message("QING_Message_CooldownActive".Translate(this.CooldownRemainingDays.ToString("F1")), MessageTypeDefOf.RejectInput);
                return false;
            }
            neuralSlot.DeSpawn();
            if (this.innerContainer.TryAdd(neuralSlot))
            {
                StartBroadcasting();
                Messages.Message("QING_Resonance_InsertSuccess".Translate(neuralSlot.LabelCap), MessageTypeDefOf.PositiveEvent);
                return true;
            }
            return false;
        }

        public void TryEjectSlot()
        {
            if (!this.HasSlot) return;

            Apparel_NeuralInterfaceSlot slot = GetSlot();
            if (slot == null) return;

            string traitLabel = "无";
            if (!slot.IsEmpty)
            {
                TraitDegreeData data = slot.traitDef.DataAtDegree(slot.traitDegree);
                traitLabel = data?.LabelCap ?? slot.traitDef.LabelCap;
            }

            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                "QING_Resonance_ConfirmEject".Translate(traitLabel),
                () =>
                {
                    StopBroadcasting();
                    this.innerContainer.TryDropAll(this.InteractionCell, this.Map, ThingPlaceMode.Near);
                    this.lastEjectTick = Find.TickManager.TicksGame;
                    this.isBroadcasting = false;
                    ClearActiveTraitData();
                    Messages.Message("QING_Resonance_EjectSuccess".Translate(), MessageTypeDefOf.NeutralEvent);
                }
            ));
        }

        #endregion

        #region 核心逻辑 - 广播系统

        private void StartBroadcasting()
        {
            Apparel_NeuralInterfaceSlot slot = GetSlot();
            if (slot == null || slot.IsEmpty) return;

            CacheTraitDataFromSlot(slot);
            this.isBroadcasting = true;
            ApplyTraitToAllColonists();
        }

        private void StopBroadcasting()
        {
            RemoveTraitFromAllColonists();
            this.isBroadcasting = false;
        }

        private void MaintainBroadcast()
        {
            if (!this.IsBroadcasting) return;

            CompPowerTrader powerComp = this.GetComp<CompPowerTrader>();
            if (powerComp != null && !powerComp.PowerOn)
            {
                return;
            }

            ApplyTraitToNewColonists();
        }

        private void CacheTraitDataFromSlot(Apparel_NeuralInterfaceSlot slot)
        {
            this.activeTraitDef = slot.traitDef;
            this.activeTraitDegree = slot.traitDegree;

            if (slot.storedSkillGains != null && slot.storedSkillGains.Count > 0)
            {
                this.activeSkillGains = new Dictionary<SkillDef, int>(slot.storedSkillGains);
            }
            else
            {
                this.activeSkillGains = [];
            }

            if (slot.storedForcedPassions != null && slot.storedForcedPassions.Count > 0)
            {
                this.activeForcedPassions = [.. slot.storedForcedPassions];
            }
            else
            {
                this.activeForcedPassions = [];
            }
        }

        private void ClearActiveTraitData()
        {
            this.activeTraitDef = null;
            this.activeTraitDegree = 0;
            this.activeSkillGains = null;
            this.activeForcedPassions = null;
            this.affectedPawns.Clear();
        }

        #endregion

        #region 核心逻辑 - 特性应用与移除

        private void ApplyTraitToAllColonists()
        {
            if (this.activeTraitDef == null) return;

            List<Pawn> colonists = [.. PawnsFinder.AllMaps_FreeColonists];
            foreach (Pawn pawn in colonists)
            {
                TryApplyTraitToPawn(pawn);
            }
        }

        private void ApplyTraitToNewColonists()
        {
            if (this.activeTraitDef == null) return;

            List<Pawn> colonists = [.. PawnsFinder.AllMaps_FreeColonists];
            foreach (Pawn pawn in colonists)
            {
                if (!this.affectedPawns.Contains(pawn))
                {
                    TryApplyTraitToPawn(pawn);
                }
            }
        }

        private void TryApplyTraitToPawn(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || !pawn.Spawned) return;
            if (pawn.story?.traits == null) return;
            if (this.activeTraitDef == null) return;

            if (pawn.story.traits.HasTrait(this.activeTraitDef))
            {
                if (Qing_Mod.Settings.ShowDebugLog)
                {
                    LogUtil.Message($"[共鸣场发生器] {pawn.LabelShort} 已有特性 {this.activeTraitDef.defName}，跳过");
                }
                return;
            }

            if (this.activeTraitDef.conflictingTraits != null)
            {
                foreach (var conflictingDef in this.activeTraitDef.conflictingTraits)
                {
                    if (pawn.story.traits.HasTrait(conflictingDef))
                    {
                        if (Qing_Mod.Settings.ShowDebugLog)
                        {
                            LogUtil.Message($"[共鸣场发生器] {pawn.LabelShort} 有冲突特性 {conflictingDef.defName}，跳过");
                        }
                        return;
                    }
                }
            }

            Trait newTrait = new(this.activeTraitDef, this.activeTraitDegree);
            pawn.story.traits.GainTrait(newTrait);

            ApplySkillAndPassion(pawn);

            this.affectedPawns.Add(pawn);

            if (Qing_Mod.Settings.ShowDebugLog)
            {
                LogUtil.Message($"[共鸣场发生器] {pawn.LabelShort} 获得了广播特性 {newTrait.LabelCap}");
            }
        }

        private void ApplySkillAndPassion(Pawn pawn)
        {
            if (pawn.skills == null) return;

            if (this.activeSkillGains != null && this.activeSkillGains.Count > 0)
            {
                foreach (var kvp in this.activeSkillGains)
                {
                    SkillRecord skill = pawn.skills.GetSkill(kvp.Key);
                    if (skill != null)
                    {
                        skill.Level += kvp.Value;
                        if (skill.Level < 0) skill.Level = 0;
                    }
                }
            }

            if (this.activeForcedPassions != null && this.activeForcedPassions.Count > 0)
            {
                foreach (var skillDef in this.activeForcedPassions)
                {
                    SkillRecord skill = pawn.skills.GetSkill(skillDef);
                    if (skill != null && skill.passion < Passion.Major)
                    {
                        skill.passion++;
                    }
                }
            }
        }

        private void RemoveTraitFromAllColonists()
        {
            if (this.activeTraitDef == null || this.affectedPawns.Count == 0) return;

            for (int i = this.affectedPawns.Count - 1; i >= 0; i--)
            {
                Pawn pawn = this.affectedPawns[i];
                if (pawn == null || pawn.Dead) continue;

                TryRemoveTraitFromPawn(pawn);
            }

            this.affectedPawns.Clear();
        }

        private void TryRemoveTraitFromPawn(Pawn pawn)
        {
            if (pawn?.story?.traits == null) return;
            if (this.activeTraitDef == null) return;

            if (!pawn.story.traits.HasTrait(this.activeTraitDef)) return;

            Trait traitToRemove = pawn.story.traits.GetTrait(this.activeTraitDef);

            if (pawn.skills != null)
            {
                if (this.activeSkillGains != null && this.activeSkillGains.Count > 0)
                {
                    foreach (var kvp in this.activeSkillGains)
                    {
                        SkillRecord skill = pawn.skills.GetSkill(kvp.Key);
                        if (skill != null)
                        {
                            skill.Level -= kvp.Value;
                            if (skill.Level < 0) skill.Level = 0;
                        }
                    }
                }

                if (this.activeForcedPassions != null && this.activeForcedPassions.Count > 0)
                {
                    foreach (var skillDef in this.activeForcedPassions)
                    {
                        SkillRecord skill = pawn.skills.GetSkill(skillDef);
                        if (skill != null && skill.passion > Passion.None)
                        {
                            skill.passion--;
                        }
                    }
                }
            }

            pawn.story.traits.RemoveTrait(traitToRemove);

            if (Qing_Mod.Settings.ShowDebugLog)
            {
                LogUtil.Message($"[共鸣场发生器] {pawn.LabelShort} 移除了广播特性 {traitToRemove.LabelCap}");
            }
        }

        #endregion

        #region Tick 系统

        public override void TickRare()
        {
            base.TickRare();

            if (!this.Spawned) return;

            // 检测容器变化：当物品被放入但尚未开始广播时，自动启动广播
            if (this.HasSlot && !this.isBroadcasting && !this.IsOnCooldown)
            {
                StartBroadcasting();
                Apparel_NeuralInterfaceSlot slot = GetSlot();
                if (slot != null)
                {
                    Messages.Message("QING_Resonance_InsertSuccess".Translate(slot.LabelCap), MessageTypeDefOf.PositiveEvent);
                }
            }

            if (this.IsBroadcasting)
            {
                MaintainBroadcast();
            }

            CleanUpInvalidPawns();
        }

        private void CleanUpInvalidPawns()
        {
            if (this.affectedPawns.Count == 0) return;

            for (int i = this.affectedPawns.Count - 1; i >= 0; i--)
            {
                Pawn pawn = this.affectedPawns[i];
                if (pawn == null || pawn.Dead || pawn.Destroyed || !pawn.Spawned)
                {
                    this.affectedPawns.RemoveAt(i);
                }
            }
        }

        #endregion

        #region Gizmo 系统

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (var gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }

            if (!this.HasSlot)
            {
                Command_Action insertCmd = new()
                {
                    defaultLabel = "QING_Resonance_InsertSlot".Translate(),
                    defaultDesc = "QING_Resonance_InsertSlotDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/Commands/EnterCryptosleep", true),
                    action = delegate { StartTargetingForSlot(); },
                };

                if (this.IsOnCooldown)
                {
                    insertCmd.Disable("QING_Message_CooldownActive".Translate(this.CooldownRemainingDays.ToString("F1")));
                }

                yield return insertCmd;
            }
            else
            {
                Command_Action ejectCmd = new()
                {
                    defaultLabel = "QING_Resonance_EjectSlot".Translate(),
                    defaultDesc = "QING_Resonance_EjectSlotDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel", true),
                    action = delegate { TryEjectSlot(); },
                };

                yield return ejectCmd;
            }
        }

        private void StartTargetingForSlot()
        {
            TargetingParameters tp = new()
            {
                canTargetItems = true,
                canTargetLocations = true,
                canTargetPawns = false,
                canTargetBuildings = false,
                canTargetFires = false,
                mapObjectTargetsMustBeAutoAttackable = false,
                validator = target =>
                {
                    return target.Thing is Apparel_NeuralInterfaceSlot slot && slot.Spawned && !slot.Destroyed;
                }
            };

            Find.Targeter.BeginTargeting(tp, delegate (LocalTargetInfo target)
            {
                if (target.Thing is Apparel_NeuralInterfaceSlot slot)
                {
                    TryStartHaulJob(slot);
                }
            });
        }

        private void TryStartHaulJob(Apparel_NeuralInterfaceSlot slot)
        {
            Pawn hauler = null;
            foreach (Pawn p in PawnsFinder.AllMaps_FreeColonists)
            {
                if (p.Spawned && !p.Dead && !p.Downed)
                {
                    hauler = p;
                    break;
                }
            }

            if (hauler == null)
            {
                Messages.Message("QING_Resonance_NoAvailableHaulers".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            Job job = JobMaker.MakeJob(JobDefOf.HaulToContainer, slot, this);
            job.count = 1;

            hauler.jobs.TryTakeOrderedJob(job, new JobTag?(JobTag.Misc), false);
            Messages.Message("QING_Resonance_HaulingStarted".Translate(slot.LabelCap, hauler.LabelShort), MessageTypeDefOf.TaskCompletion);
        }

        #endregion

        #region 右键菜单 - 已禁用，仅通过Gizmo交互

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            yield break;
        }

        #endregion

        #region 检视面板

        public override string GetInspectString()
        {
            StringBuilder sb = new();
            sb.Append(base.GetInspectString());

            if (this.HasSlot)
            {
                Apparel_NeuralInterfaceSlot slot = GetSlot();

                if (sb.Length > 0) sb.AppendLine();
                sb.Append("QING_Resonance_InstalledSlot".Translate(slot?.LabelCap ?? "未知"));

                if (slot != null && !slot.IsEmpty)
                {
                    TraitDegreeData data = slot.traitDef.DataAtDegree(slot.traitDegree);
                    if (data != null)
                    {
                        sb.AppendLine();
                        sb.Append("QING_Inspector_CopiedTraitLabel".Translate());
                        sb.Append(": ");
                        sb.Append(data.LabelCap.StripTags());
                    }
                }

                if (this.isBroadcasting)
                {
                    sb.AppendLine();
                    sb.Append("QING_Resonance_Broadcasting".Translate(this.affectedPawns.Count.ToString()));
                }
            }
            else
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.Append("QING_Resonance_Empty".Translate());
            }

            if (this.IsOnCooldown)
            {
                sb.AppendLine();
                sb.Append("QING_Message_CooldownActive".Translate(this.CooldownRemainingDays.ToString("F1")));
            }

            // 检测多建筑警告
            if (this.HasSlot && !this.IsOnCooldown && !IsOnlyActiveGenerator())
            {
                sb.AppendLine();
                sb.Append("QING_Resonance_MultipleGeneratorsWarning".Translate());
            }

            return sb.ToString().TrimEndNewlines();
        }

        #endregion

        #region 销毁处理

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            if (this.isBroadcasting)
            {
                StopBroadcasting();
            }

            if (this.innerContainer.Count > 0)
            {
                this.innerContainer.TryDropAll(this.Position, this.Map, ThingPlaceMode.Near);
            }

            base.Destroy(mode);
        }

        #endregion

        #region 序列化

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref this.innerContainer, "innerContainer", this);
            Scribe_Values.Look(ref this.lastEjectTick, "lastEjectTick", -1L);
            Scribe_Values.Look(ref this.isBroadcasting, "isBroadcasting", false);
            Scribe_Defs.Look(ref this.activeTraitDef, "activeTraitDef");
            Scribe_Values.Look(ref this.activeTraitDegree, "activeTraitDegree", 0);
            Scribe_Collections.Look(ref this.affectedPawns, "affectedPawns", LookMode.Reference);

            List<SkillDef> workingKeys = [];
            List<int> workingValues = [];
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                this.activeSkillGains ??= [];
            }
            Scribe_Collections.Look(ref this.activeSkillGains, "activeSkillGains", LookMode.Def, LookMode.Value, ref workingKeys, ref workingValues);

            if (Scribe.mode == LoadSaveMode.Saving)
            {
                this.activeForcedPassions ??= [];
            }
            Scribe_Collections.Look(ref this.activeForcedPassions, "activeForcedPassions", LookMode.Def);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                this.activeSkillGains ??= [];
                this.activeForcedPassions ??= [];
                this.affectedPawns ??= [];

                for (int i = this.affectedPawns.Count - 1; i >= 0; i--)
                {
                    if (this.affectedPawns[i] == null || this.affectedPawns[i].Destroyed)
                    {
                        this.affectedPawns.RemoveAt(i);
                    }
                }
            }
        }

        #endregion

        #region IThingHolder 接口实现

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, this.GetDirectlyHeldThings());
        }

        #endregion
    }
}
