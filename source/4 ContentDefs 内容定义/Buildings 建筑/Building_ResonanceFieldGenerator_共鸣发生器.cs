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
        /// 检查是否是全局唯一活跃的共鸣场发生器（所有殖民地/所有地图合计只能有一座生效）
        /// 遍历 Find.Maps 全部地图，防止多殖民地场景下多台发生器同时广播导致特性无法正确移除
        /// </summary>
        private bool IsOnlyActiveGenerator()
        {
            if (this.Map == null || !this.Spawned) return false;
            if (Find.Maps == null || Find.Maps.Count == 0) return false;

            int globalActiveCount = 0;
            ThingDef generatorDef = ThingDef.Named("QING_ResonanceFieldGenerator");

            // 遍历所有地图（所有殖民地），统计全局活跃发生器数量
            foreach (Map map in Find.Maps)
            {
                if (map == null || map.listerBuildings == null) continue;

                foreach (var building in map.listerBuildings.AllBuildingsColonistOfDef(generatorDef))
                {
                    if (building is Building_ResonanceFieldGenerator gen
                        && gen.Spawned
                        && !gen.Destroyed
                        && gen.HasSlot
                        && !gen.IsOnCooldown)
                    {
                        globalActiveCount++;
                        // 超过1台直接返回，无需继续统计
                        if (globalActiveCount > 1) return false;
                    }
                }
            }
            return globalActiveCount == 1;
        }

        public long CooldownRemainingTicks
        {
            get
            {
                if (!IsOnCooldown) return 0L;
                long ticksRemaining = (long)(CooldownDays * 60000L) - (Find.TickManager.TicksGame - this.lastEjectTick);
                return Math.Max(0L, ticksRemaining);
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
                Messages.Message("QING_Message_CooldownActive".Translate(TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(this.CooldownRemainingTicks)), MessageTypeDefOf.RejectInput);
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

            // 玩家可见：该文本会作为参数塞进 QING_Resonance_ConfirmEject 的确认框，
            // 因此本身也必须走翻译 key，否则英文玩家会看到「无」
            string traitLabel = "QING_Resonance_NoneLabel".Translate();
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
                    // 已移除操作点：InteractionCell 在无操作点时会动态解析相邻格，此处统一改为建筑格，
                    // 配合 ThingPlaceMode.Near 自动向外寻找合法落点，保证任意方向弹出都不丢东西
                    this.innerContainer.TryDropAll(this.Position, this.Map, ThingPlaceMode.Near);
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
                    insertCmd.Disable("QING_Message_CooldownActive".Translate(TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(this.CooldownRemainingTicks)));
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
                    // 限制：只能选择【当前地图】上生成且未被销毁的神经接口插槽
                    // 防止多殖民地场景下，殖民地2的发生器误选到殖民地1的插槽导致跨地图搬运报错
                    if (target.Thing is not Apparel_NeuralInterfaceSlot slot) return false;
                    if (!slot.Spawned || slot.Destroyed) return false;
                    if (slot.Map != this.Map) return false;
                    return true;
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
            // ============ 防御性空值和地图一致性检查 ============
            if (slot == null || slot.Destroyed || !slot.Spawned)
            {
                Messages.Message("QING_Resonance_SlotInvalid".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }
            if (this.Map == null || slot.Map != this.Map)
            {
                // 插槽不在当前地图，强行派活会导致预订失败红字
                Messages.Message("QING_Resonance_SlotNotOnCurrentMap".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            // ============ 仅从【本地图】选择可用搬运工（禁止跨殖民地派工）============
            Pawn hauler = null;
            if (this.Map.mapPawns?.FreeColonistsSpawned != null)
            {
                // 第一优先级：找一个既能到达插槽又能到达发生器（容器）的小人
                foreach (Pawn p in this.Map.mapPawns.FreeColonistsSpawned)
                {
                    if (p == null || p.Dead || p.Downed) continue;
                    // HaulToContainer 需要小人既能到取货点（slot），也能到放货点（本建筑）
                    bool canReachSlot = p.CanReach(slot, PathEndMode.ClosestTouch, Danger.Deadly);
                    // 已移除操作点：可达性判定改为 Touch（任意相邻格即可），
                    // 与 JobDriver_HaulToContainer 内部的 PathEndMode.Touch 保持一致
                    bool canReachContainer = p.CanReach(this, PathEndMode.Touch, Danger.Deadly);
                    bool canReserveSlot = p.CanReserve(slot, 1, -1, null, false);
                    bool canReserveContainer = p.CanReserve(this, 1, -1, null, false);
                    if (canReachSlot && canReachContainer && canReserveSlot && canReserveContainer)
                    {
                        hauler = p;
                        break;
                    }
                }

                // 第二优先级：没找到完全满足的，退一步找能预订两个目标的即可
                if (hauler == null)
                {
                    foreach (Pawn p in this.Map.mapPawns.FreeColonistsSpawned)
                    {
                        if (p == null || p.Dead || p.Downed) continue;
                        if (p.CanReserve(slot, 1, -1, null, false) && p.CanReserve(this, 1, -1, null, false))
                        {
                            hauler = p;
                            break;
                        }
                    }
                }

                // 第三优先级：再退一步，只要本地图有空闲小人就先用（最后一道兜底）
                if (hauler == null)
                {
                    foreach (Pawn p in this.Map.mapPawns.FreeColonistsSpawned)
                    {
                        if (p == null || p.Dead || p.Downed) continue;
                        hauler = p;
                        break;
                    }
                }
            }

            if (hauler == null)
            {
                Messages.Message("QING_Resonance_NoAvailableHaulers".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            // ============ 创建搬运任务：用 TryTakeOrderedJob，但已通过上方预检查避免预订失败红字 ============
            Job job = JobMaker.MakeJob(JobDefOf.HaulToContainer, slot, this);
            job.count = 1;

            // TryTakeOrderedJob 返回 false 时给出友好提示，而不是让底层 TryMakePreToilReservations 炸 Warning
            bool accepted = hauler.jobs.TryTakeOrderedJob(job, new JobTag?(JobTag.Misc), false);
            if (accepted)
            {
                Messages.Message("QING_Resonance_HaulingStarted".Translate(slot.LabelCap, hauler.LabelShort), MessageTypeDefOf.TaskCompletion);
            }
            else
            {
                Messages.Message("QING_Resonance_HaulStartFailed".Translate(hauler.LabelShort, slot.LabelCap), MessageTypeDefOf.RejectInput);
            }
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
                sb.Append("QING_Resonance_InstalledSlot".Translate(slot?.LabelCap ?? "QING_Resonance_UnknownSlot".Translate()));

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
                sb.Append("QING_Message_CooldownActive".Translate(TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(this.CooldownRemainingTicks)));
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
