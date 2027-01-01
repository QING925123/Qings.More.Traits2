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
    /// 4. 弹出后进入冷却，基础5天，通电的超频模块每个缩短1天
    /// 
    /// 技术架构：
    /// - 继承 Building + 实现 IThingHolder 接口用于存放神经接口插槽
    /// - 使用 Rare ticker 进行周期性检查（性能优化）
    /// - 维护受影响的殖民者列表用于精确移除特性
    /// 
    /// 【2026-11 修复 A】拆除/击毁时特性漏移
    ///   1. Destroy 不再依赖 isBroadcasting 字段做判断 —— 该字段可能因读档、异常中断
    ///      而与「确实发放过特性」的事实不同步；改为以 activeTraitDef / 插槽为准，
    ///      并且缓存丢失时会从插槽重新读取一次再清理。
    ///   2. CleanUpInvalidPawns 不再剔除「未 spawn」的殖民者。远行队、运输舱、
    ///      低温休眠舱都会让 Pawn.Spawned 变成 false，旧逻辑每 250 tick 就把他们
    ///      踢出 affectedPawns，导致这些人身上的广播特性永远删不掉。
    ///   3. 单个殖民者清理出错不再中断整轮流程（旧代码里一个人抛异常，后面所有人漏删）。
    /// 
    /// 【2026-11 修复 B】必须通电才广播
    ///   1. HasPower 纳入 IsBroadcasting 判定。
    ///   2. 断电立即收回已发放的特性（不进入冷却、不清缓存）；恢复供电后
    ///      TickRare 自动重新广播，玩家不需要重新插拔插槽。
    ///   3. 唯一活跃发生器统计（IsOnlyActiveGenerator）同样计入通电条件，
    ///      避免「一台断电、一台通电」时两台互相判定为「不唯一」而集体失效。
    /// </summary>
    public class Building_ResonanceFieldGenerator : Building, IThingHolder
    {
        #region 常量定义

        private const int BaseCooldownDays = 5;
        private const int MaxOverclockModules = 4;
        private const int CheckIntervalTicks = 250;

        #endregion

        #region 容器系统

        private ThingOwner innerContainer;

        public ThingOwner GetDirectlyHeldThings() => this.innerContainer;

        #endregion

        #region 状态管理

        private long lastEjectTick = -1L;
        private int ejectionCooldownDays = BaseCooldownDays;

        /// <summary>
        /// 广播「意图」状态。true 表示玩家已经放入了可广播的插槽、且没有弹出。
        /// 注意：这个字段只表示意图，是否真正生效还要看电力/冷却/唯一性，
        /// 请优先使用下面的 IsBroadcasting 属性做业务判断。
        /// </summary>
        private bool isBroadcasting = false;

        private TraitDef activeTraitDef;
        private int activeTraitDegree;
        private Dictionary<SkillDef, int> activeSkillGains;
        private List<SkillDef> activeForcedPassions;

        private List<Pawn> affectedPawns = [];

        /// <summary>affectedPawns 的成员集合（非序列化，读档时重建），用于 O(1) 判定新殖民者是否已受影响</summary>
        private HashSet<Pawn> affectedPawnSet = [];

        public bool HasSlot => this.innerContainer != null && this.innerContainer.Count > 0;

        public bool IsOnCooldown => this.CooldownRemainingTicks > 0L;

        /// <summary>
        /// 建筑是否通电。
        /// 说明：这座建筑是电力消费者（Def 里 basePowerConsumption = 8000），
        /// CompPowerTrader.PowerOn 为 false 就代表电网没给电（含被 EMP 打断、被断电）。
        /// 若将来把 CompProperties_Power 从 Def 里去掉，则视为「无需电力、永远通电」，
        /// 这样改配置不会导致功能直接失效。
        /// </summary>
        public bool HasPower
        {
            get
            {
                CompPowerTrader powerComp = this.GetComp<CompPowerTrader>();
                return powerComp == null || powerComp.PowerOn;
            }
        }

        /// <summary>
        /// 是否正在广播 - 需要满足全部条件：
        /// 已放入插槽、插槽里有特性、不在冷却、全局只有这一台生效、且【建筑已通电】
        /// </summary>
        public bool IsBroadcasting => this.isBroadcasting
            && !IsOnCooldown
            && this.HasSlot
            && this.HasStoredTrait()
            && this.HasPower            // ← 修复 B：断电即视为未广播
            && IsOnlyActiveGenerator();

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
                        && !gen.IsOnCooldown
                        && gen.HasPower)     // ← 修复 B：断电的发生器不占用「唯一」名额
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
                if (this.lastEjectTick < 0L) return 0L;
                long ticksRemaining = this.ejectionCooldownDays * 60000L - (Find.TickManager.TicksGame - this.lastEjectTick);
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
            return TraitCopyPolicy.CanCopy(slot.traitDef);
        }

        public bool TryInsertSlot(Thing slot)
        {
            if (slot == null) return false;
            if (slot is not Apparel_NeuralInterfaceSlot neuralSlot) return false;
            if (TraitCopyPolicy.IsUnique(neuralSlot.traitDef))
            {
                TraitCopyPolicy.Reject();
                return false;
            }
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
                // StartBroadcasting 内部自己判断电力：无电时只挂起、不发放特性
                StartBroadcasting();

                if (this.HasPower)
                {
                    Messages.Message("QING_Resonance_InsertSuccess".Translate(neuralSlot.LabelCap), MessageTypeDefOf.PositiveEvent);
                }
                else
                {
                    // 修复 B：断电时不谎称「广播已启动」，改为提示供电后才会生效
                    Messages.Message("QING_Resonance_NeedsPowerOnInsert".Translate(neuralSlot.LabelCap), MessageTypeDefOf.NeutralEvent);
                }
                return true;
            }
            return false;
        }

        private int CalculateEjectionCooldownDays()
        {
            var facilities = this.GetComp<CompAffectedByFacilities>();
            if (facilities == null)
                return BaseCooldownDays;

            int poweredModules = 0;
            foreach (Thing facility in facilities.LinkedFacilitiesListForReading)
            {
                if (facility.def.defName == "QING_ResonanceOverclockModule" &&
                    facility.Spawned && facility.TryGetComp<CompPowerTrader>()?.PowerOn == true)
                    poweredModules++;
            }

            return BaseCooldownDays - Math.Min(poweredModules, MaxOverclockModules);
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
                "QING_Resonance_ConfirmEjectWithCooldown".Translate(traitLabel, this.CalculateEjectionCooldownDays()),
                () =>
                {
                    StopBroadcasting();
                    // 已移除操作点：InteractionCell 在无操作点时会动态解析相邻格，此处统一改为建筑格，
                    // 配合 ThingPlaceMode.Near 自动向外寻找合法落点，保证任意方向弹出都不丢东西
                    this.innerContainer.TryDropAll(this.Position, this.Map, ThingPlaceMode.Near);
                    this.ejectionCooldownDays = this.CalculateEjectionCooldownDays();
                    this.lastEjectTick = Find.TickManager.TicksGame;
                    this.isBroadcasting = false;
                    ClearActiveTraitData();
                    Messages.Message("QING_Resonance_EjectSuccess".Translate(), MessageTypeDefOf.NeutralEvent);
                }
            ));
        }

        #endregion

        #region 核心逻辑 - 广播系统

        /// <summary>
        /// 开始（或恢复）广播。
        /// 关键点：断电时只缓存特性数据并把 isBroadcasting 置 true，
        /// 不向殖民者发放特性；通电后由 TickRare 自动补发。
        /// </summary>
        private void StartBroadcasting()
        {
            Apparel_NeuralInterfaceSlot slot = GetSlot();
            if (!TraitCopyPolicy.CanCopy(slot?.traitDef)) return;

            CacheTraitDataFromSlot(slot);
            this.isBroadcasting = true;

            // 修复 B：没有电力就不发放特性，只保留「待广播」状态
            if (!this.HasPower) return;

            ApplyTraitToAllColonists();
        }

        // 先按存档的发放清单撤回，再让插槽清空。旧版只保存了受影响角色，不能按全图同名特性删除。
        private void RetireUniqueBroadcast()
        {
            if (activeTraitDef == null && GetSlot() is { } slot) CacheTraitDataFromSlot(slot);
            if (!TraitCopyPolicy.IsUnique(activeTraitDef)) return;
            StopBroadcasting();
            ClearActiveTraitData();
        }

        private void StopBroadcasting()
        {
            RemoveTraitFromAllColonists();
            this.isBroadcasting = false;
        }

        /// <summary>
        /// 常规维护：把还没被广播到的新殖民者补上特性。
        /// IsBroadcasting 已经包含电力/冷却/唯一性判定，这里再判一次即是最严格的闸门。
        /// </summary>
        private void MaintainBroadcast()
        {
            if (!this.IsBroadcasting) return;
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
                this.activeSkillGains = new Dictionary<SkillDef, int>();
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
            this.affectedPawns?.Clear();
            this.affectedPawnSet?.Clear();
        }

        #endregion

        #region 核心逻辑 - 特性应用与移除

        private void ApplyTraitToAllColonists()
        {
            if (this.activeTraitDef == null) return;

            // 优化：直接遍历原列表，去掉每次广播时整表复制（TraitLog 不会改殖民者列表）
            foreach (Pawn pawn in PawnsFinder.AllMaps_FreeColonists)
            {
                TryApplyTraitToPawn(pawn);
            }
        }

        private void ApplyTraitToNewColonists()
        {
            if (this.activeTraitDef == null) return;

            foreach (Pawn pawn in PawnsFinder.AllMaps_FreeColonists)
            {
                // 优化：用 HashSet 做 O(1) 成员判定，替代 List.Contains 的 O(N²)
                if (!this.affectedPawnSet.Contains(pawn))
                {
                    TryApplyTraitToPawn(pawn);
                }
            }
        }

        private void TryApplyTraitToPawn(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || !pawn.Spawned) return;
            if (pawn.story?.traits == null) return;
            if (!TraitCopyPolicy.CanCopy(this.activeTraitDef)) return;

            if (pawn.story.traits.HasTrait(this.activeTraitDef))
            {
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
            this.affectedPawnSet.Add(pawn);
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

        /// <summary>
        /// 收回所有已广播的特性。
        /// 修复 A 的三处加固：
        ///   1. 缓存丢失时从插槽补读一次，避免 activeTraitDef == null 导致「什么都不删」；
        ///   2. 不再因为 affectedPawns 为空就整段跳过（先判 null 再判 Count）；
        ///   3. 每个殖民者独立 try/catch，单个人出错不再拖累后面所有人。
        /// </summary>
        private void RemoveTraitFromAllColonists()
        {
            // 兜底：activeTraitDef 丢了但插槽还在，就重新读一次
            if (this.activeTraitDef == null)
            {
                Apparel_NeuralInterfaceSlot slot = GetSlot();
                if (slot != null && !slot.IsEmpty)
                {
                    CacheTraitDataFromSlot(slot);
                }
            }

            if (this.activeTraitDef == null) return;
            if (this.affectedPawns == null || this.affectedPawns.Count == 0) return;

            for (int i = this.affectedPawns.Count - 1; i >= 0; i--)
            {
                Pawn pawn = this.affectedPawns[i];
                if (pawn == null || (pawn.Dead && !TraitCopyPolicy.IsUnique(activeTraitDef))) continue;

                try
                {
                    TryRemoveTraitFromPawn(pawn);
                }
                catch (Exception e)
                {
                    LogUtil.Message($"[共鸣场发生器] 移除 {pawn.LabelShort} 的广播特性 {this.activeTraitDef?.defName} 时出错：{e}");
                }
            }

            this.affectedPawns.Clear();
            this.affectedPawnSet.Clear();
        }

        private void TryRemoveTraitFromPawn(Pawn pawn)
        {
            if (pawn?.story?.traits == null) return;
            if (this.activeTraitDef == null) return;

            // 注意：1.7 的 HasTrait/GetTrait(TraitDef) 都会过滤掉「被抑制（Suppressed）」的特性，
            // 一旦命中这种状态，旧代码会拿 null 去调 RemoveTrait 直接抛 NRE。
            // 这里改用 allTraits 兜底查找，保证抑制状态下也能把特性真正删掉。
            Trait traitToRemove = pawn.story.traits.GetTrait(this.activeTraitDef);
            if (traitToRemove == null && pawn.story.traits.allTraits != null)
            {
                for (int i = 0; i < pawn.story.traits.allTraits.Count; i++)
                {
                    Trait candidate = pawn.story.traits.allTraits[i];
                    if (candidate != null && candidate.def == this.activeTraitDef)
                    {
                        traitToRemove = candidate;
                        break;
                    }
                }
            }

            if (TraitCopyPolicy.IsUnique(activeTraitDef))
                traitToRemove = pawn.story.traits.allTraits?.Find(t => t?.def == activeTraitDef &&
                    t.Degree == activeTraitDegree && t.sourceGene == null);
            if (traitToRemove == null) return;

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
        }

        #endregion

        #region Tick 系统

        public override void TickRare()
        {
            base.TickRare();

            if (!this.Spawned) return;

            // ===================== 断电分支（修复 B）=====================
            // 断电立刻收回所有已发放的特性，但刻意【不清缓存、不置 isBroadcasting = false】：
            // 保留 activeTraitDef / 技能数据 / 广播意图，恢复供电后就能自动重新广播，
            // 玩家不需要重新插拔插槽。断电也不进入冷却（冷却只属于玩家主动弹出）。
            if (!this.HasPower)
            {
                if (this.activeTraitDef != null && this.affectedPawns != null && this.affectedPawns.Count > 0)
                {
                    RemoveTraitFromAllColonists();
                }

                CleanUpInvalidPawns();
                return;
            }

            // ===================== 通电分支 =====================
            if (this.HasSlot && this.HasStoredTrait() && !this.IsOnCooldown)
            {
                if (!this.isBroadcasting)
                {
                    // 检测容器变化：当物品被放入但尚未开始广播时，自动启动广播
                    //（读档后标志丢失、或通过非 TryInsertSlot 途径放入时会走到这里）
                    StartBroadcasting();
                    Apparel_NeuralInterfaceSlot slot = GetSlot();
                    if (slot != null)
                    {
                        Messages.Message("QING_Resonance_InsertSuccess".Translate(slot.LabelCap), MessageTypeDefOf.PositiveEvent);
                    }
                }
                else if (this.activeTraitDef == null)
                {
                    // 广播意图还在但特性缓存丢了：从插槽重读一次（不重复弹「插入成功」）
                    StartBroadcasting();
                }
                else
                {
                    // 常规维护，同时承担「断电恢复后重新广播」的职责
                    MaintainBroadcast();
                }
            }

            CleanUpInvalidPawns();
        }

        /// <summary>
        /// 清理失效的殖民者引用。
        /// 修复 A：这里【只清理】null / 已销毁 / 已死亡的对象，不再剔除 !Spawned 的殖民者。
        /// 原因：远行队、运输舱、低温休眠舱都会让 Pawn.Spawned 变成 false，但他们仍是殖民者、
        /// 身上确实挂着广播特性。旧逻辑每 250 tick 就把他们从名单里踢出去，
        /// 导致拆除/击毁建筑时这些人身上的特性永远删不掉。
        /// </summary>
        private void CleanUpInvalidPawns()
        {
            if (this.affectedPawns == null || this.affectedPawns.Count == 0) return;

            for (int i = this.affectedPawns.Count - 1; i >= 0; i--)
            {
                Pawn pawn = this.affectedPawns[i];
                if (pawn == null || pawn.Dead || pawn.Destroyed)
                {
                    this.affectedPawns.RemoveAt(i);
                    this.affectedPawnSet.Remove(pawn);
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

                // 修复 B：断电时明确告诉玩家「广播已暂停、恢复供电会自己回来」，
                // 不再沿用旧逻辑只要 isBroadcasting 为 true 就显示「正在广播」
                if (!this.HasPower)
                {
                    sb.AppendLine();
                    sb.Append("QING_Resonance_NoPower".Translate());
                }
                else if (this.IsBroadcasting)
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

        /// <summary>
        /// 建筑销毁（主动拆除 DestroyMode.Deconstruct / 被打爆 DestroyMode.KillFinalize 等都走这里）。
        /// 
        /// 修复 A 的要点：
        ///   1. 不再用 isBroadcasting 字段做前置判断 —— 字段可能与事实不同步；
        ///   2. 缓存丢失时先从插槽补读特性数据，再执行清理；
        ///   3. 掉落插槽那段包 try/catch，异常不再阻断 base.Destroy（否则建筑会「拆不掉」）。
        /// </summary>
        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            // 兜底：activeTraitDef 为空但插槽里还有特性，说明缓存丢了，
            // 此时直接清理会「一个特性都删不掉」，所以先补读一次
            if (this.activeTraitDef == null && this.HasSlot && this.HasStoredTrait())
            {
                CacheTraitDataFromSlot(GetSlot());
            }

            // 无条件下清理：只要 activeTraitDef 非空就一定会走到移除逻辑，
            // 不再依赖 isBroadcasting（读档/异常中断都可能让它与事实不符）
            StopBroadcasting();
            ClearActiveTraitData();

            try
            {
                // 防御空 Map：未生成状态下 Destroy 时 this.Map 可能为 null，
                // TryDropAll 内部要用到 Map，直接调用会抛异常
                if (this.Map != null && this.Spawned && this.innerContainer != null && this.innerContainer.Count > 0)
                {
                    this.innerContainer.TryDropAll(this.Position, this.Map, ThingPlaceMode.Near);
                }
            }
            catch (Exception e)
            {
                LogUtil.Message($"[共鸣场发生器] 拆除时掉落内部插槽失败：{e}");
            }
            finally
            {
                // 无论如何都要让建筑完成销毁流程
                base.Destroy(mode);
            }
        }

        #endregion

        #region 序列化

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref this.innerContainer, "innerContainer", this);
            Scribe_Values.Look(ref this.lastEjectTick, "lastEjectTick", -1L);
            Scribe_Values.Look(ref this.ejectionCooldownDays, "ejectionCooldownDays", BaseCooldownDays);
            Scribe_Values.Look(ref this.isBroadcasting, "isBroadcasting", false);
            Scribe_Defs.Look(ref this.activeTraitDef, "activeTraitDef");
            Scribe_Values.Look(ref this.activeTraitDegree, "activeTraitDegree", 0);
            Scribe_Collections.Look(ref this.affectedPawns, "affectedPawns", LookMode.Reference);

            List<SkillDef> workingKeys = [];
            List<int> workingValues = [];
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                this.activeSkillGains ??= new Dictionary<SkillDef, int>();
            }
            Scribe_Collections.Look(ref this.activeSkillGains, "activeSkillGains", LookMode.Def, LookMode.Value, ref workingKeys, ref workingValues);

            if (Scribe.mode == LoadSaveMode.Saving)
            {
                this.activeForcedPassions ??= [];
            }
            Scribe_Collections.Look(ref this.activeForcedPassions, "activeForcedPassions", LookMode.Def);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                this.innerContainer ??= new ThingOwner<Thing>(this, false);
                this.activeSkillGains ??= new Dictionary<SkillDef, int>();
                this.activeForcedPassions ??= [];
                this.affectedPawns ??= [];
                this.affectedPawnSet ??= [];
                if (TraitCopyPolicy.IsUnique(activeTraitDef ?? GetSlot()?.traitDef))
                    UniqueCopyMigration.Schedule(RetireUniqueBroadcast, broadcast: true);

                for (int i = this.affectedPawns.Count - 1; i >= 0; i--)
                {
                    if (this.affectedPawns[i] == null || this.affectedPawns[i].Destroyed)
                    {
                        this.affectedPawns.RemoveAt(i);
                    }
                }

                this.affectedPawnSet.Clear();
                for (int i = 0; i < this.affectedPawns.Count; i++)
                {
                    this.affectedPawnSet.Add(this.affectedPawns[i]);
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
