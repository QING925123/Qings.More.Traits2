using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    public partial class GameComponent_HediffExtension : GameComponent
    {
        // 事件驱动的待校验角色。正常增删特性时由派发入口加入；60t 消费一次。
        private static readonly HashSet<Pawn> dirtyAbilityPawns = [];

        // 每批最多处理的脏角色数。处理期间新标记的 Pawn 会留在 dirtyAbilityPawns，
        // 由下一个 60t 周期处理，避免无上限的集中校验造成尖峰。
        private const int DirtyAbilityBatchSize = 16;

        // 可复用缓冲区：先把集合中的当前成员转移到列表再处理，
        // 防止 EnsurePawnAbilities 期间触发的 MarkAbilityDirty 修改正在遍历的集合。
        private readonly List<Pawn> dirtyAbilityBuffer = [];

        // 600t 全图兜底拆成 10 个 60t 批次轮转处理，每轮只构建一次可复用快照，
        // 避免每个批次重复遍历地图列表。
        private const int AbilityScanInterval = 600;
        private const int AbilityFallbackBatchCount = 10;
        private readonly List<Pawn> abilityFallbackSnapshot = [];
        private int abilityFallbackNextIndex;
        private int abilityFallbackBatchSize;
        private int abilityFallbackCycleStartTick = -1;

        internal static void MarkAbilityDirty(Pawn pawn)
        {
            if (pawn == null || pawn.Destroyed || pawn.Dead) return;
            if (pawn.story?.traits == null) return;
            if (dirtyAbilityPawns.Add(pawn))
                QING_Traits.PerfMonitor.Add(QING_Traits.PerfCounter.AbilityDirtyPawns);
        }

        /// <summary>清空增量队列与兜底轮转状态（新游戏/读档时调用）。</summary>
        private void ClearDirtyAbilityPawns()
        {
            dirtyAbilityPawns.Clear();
            dirtyAbilityBuffer.Clear();
            abilityFallbackSnapshot.Clear();
            abilityFallbackNextIndex = 0;
            abilityFallbackBatchSize = 0;
            abilityFallbackCycleStartTick = -1;
        }

        /// <summary>消费事件脏集合，每 60t 最多处理 16 名受影响 Pawn。</summary>
        private void ProcessDirtyPawnAbilities()
        {
            if (dirtyAbilityPawns.Count == 0 && dirtyAbilityBuffer.Count == 0) return;
            using var sample = QING_Traits.PerfMonitor.Measure(QING_Traits.PerfModule.AbilityDirty);

            if (dirtyAbilityBuffer.Count == 0)
            {
                foreach (var queuedPawn in dirtyAbilityPawns)
                    dirtyAbilityBuffer.Add(queuedPawn);
                dirtyAbilityPawns.Clear();
            }

            int take = Math.Min(DirtyAbilityBatchSize, dirtyAbilityBuffer.Count);
            for (int processed = 0; processed < take; processed++)
            {
                int last = dirtyAbilityBuffer.Count - 1;
                Pawn pawn = dirtyAbilityBuffer[last];
                dirtyAbilityBuffer.RemoveAt(last);
                if (pawn == null || pawn.Dead || pawn.Destroyed) continue;
                using (PerfMonitor.Measure(PerfModule.DirtyGrant)) EnsurePawnAbilities(pawn);
                using (PerfMonitor.Measure(PerfModule.DirtyRefresh)) UpdatePawn(pawn);
            }
        }

        /// <summary>
        /// 周期性全图兜底轮转：每 600t 重建一次可复用 Pawn 快照，
        /// 并在 10 个 60t 周期内分批覆盖，避免单次全图集中扫描。
        /// </summary>
        private void ProcessAbilityFallbackRotation(int currentTick)
        {
            if (Current.ProgramState != ProgramState.Playing || Find.Maps == null) return;

            // 初始化/读档后的首次调度只确立周期起点，初始全量已经由生命周期入口完成。
            if (abilityFallbackCycleStartTick < 0)
            {
                abilityFallbackCycleStartTick = currentTick;
                return;
            }

            if (currentTick < abilityFallbackCycleStartTick
                || currentTick - abilityFallbackCycleStartTick >= AbilityScanInterval)
            {
                abilityFallbackCycleStartTick = currentTick;
                abilityFallbackNextIndex = 0;
                abilityFallbackSnapshot.Clear();

                using var snapshotSample = QING_Traits.PerfMonitor.Measure(QING_Traits.PerfModule.AbilitySnapshot);
                var maps = Find.Maps;
                for (int i = 0; i < maps.Count; i++)
                {
                    var map = maps[i];
                    if (map?.mapPawns == null) continue;
                    var allPawns = map.mapPawns.AllPawnsSpawned;
                    for (int j = 0; j < allPawns.Count; j++)
                        abilityFallbackSnapshot.Add(allPawns[j]);
                }

                int snapshotCount = abilityFallbackSnapshot.Count;
                abilityFallbackBatchSize = snapshotCount == 0
                    ? 0
                    : (snapshotCount + AbilityFallbackBatchCount - 1) / AbilityFallbackBatchCount;
                QING_Traits.PerfMonitor.Add(QING_Traits.PerfCounter.AbilityPawns, snapshotCount);
            }

            if (abilityFallbackNextIndex >= abilityFallbackSnapshot.Count
                || abilityFallbackBatchSize <= 0) return;

            using var sample = QING_Traits.PerfMonitor.Measure(QING_Traits.PerfModule.Ability);
            int end = Math.Min(abilityFallbackNextIndex + abilityFallbackBatchSize,
                abilityFallbackSnapshot.Count);
            for (int i = abilityFallbackNextIndex; i < end; i++)
                EnsurePawnAbilities(abilityFallbackSnapshot[i]);
            abilityFallbackNextIndex = end;
        }

        private static void EnsurePawnAbilities(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || pawn.Destroyed) return;
            // 克隆体不走能力赋予（IsClone 会在索引被清后按分身 Hediff 自愈）。
            if (CompAbilityEffect_SelfClone.IsClone(pawn)) return;
            if (pawn.abilities == null) return;
            if (pawn.abilities.abilities != null)
                pawn.abilities.abilities.RemoveAll(a => a == null);
            if (pawn.story?.traits?.allTraits == null) return;

            foreach (var trait in pawn.story.traits.allTraits)
            {
                if (trait != null && trait.def == QING_TraitsDefOf.QING_MXZ)
                    AdventurerUtility.Component(pawn)?.Refresh(GameComponent_QuestTracker.GetTracker());
                if (trait == null || trait.Suppressed) continue;
                var ext = trait.def?.GetModExtension<TraitAbilityExtension>();
                if (ext?.abilities == null) continue;

                foreach (var abilityDef in ext.abilities)
                {
                    if (abilityDef == null) continue;
                    try
                    {
                        if (pawn.abilities?.abilities == null) continue;
                        if (pawn.abilities.GetAbility(abilityDef) == null)
                        {
                            Qing_TraitManager.IncrementAbilityRefCount(pawn, abilityDef);
                            pawn.abilities.GainAbility(abilityDef);
                            QING_Traits.PerfMonitor.Add(QING_Traits.PerfCounter.AbilityGranted);
                        }
                    }
                    catch (System.NullReferenceException ex)
                    {
                        if (LogUtil.IsDebugEnabled)
                            LogUtil.Warning($"[HediffExtension.EnsureAbilities] 获取技能 {abilityDef.defName} 时发生异常: {ex}，跳过该技能检查");
                    }
                }
            }

            TraitAbilityUtility.CleanupOrphanedAbilities(pawn);
        }
        /// <summary>
        /// 校验所有条件性健康状态（存档加载时调用）
        /// 使用非强制模式检查，确保不满足条件的健康状态被正确移除
        /// 
        /// 修复问题：Tick(true)强制模式只添加不移除，导致旧存档中的共鸣状态永久残留
        /// 例如：灵能代谢角色在曾经有亢进代谢角色的地图上获得了亢进代谢状态，
        ///       即使亢进代谢角色离开/死亡后，该状态仍会永久保留在存档中
        /// </summary>
        public void ValidateAllConditionalHediffs()
        {
            if (RuntimeInstances == null) return;

            int removedCount = 0;

            foreach (var instance in RuntimeInstances)
            {
                // 使用非强制模式校验，让条件不满足的状态被正确移除
                removedCount += instance.ValidateConditionalHediffs();
            }

        }

        /// <summary>
        /// 全面能力赋予扫描：扫描所有地图上的所有Pawn，确保拥有TraitAbilityExtension的特性都正确赋予了对应的能力
        /// 这是快速开始等场景的最终保障：由于GainTrait补丁在ProgramState非Playing时会跳过事件触发
        /// 导致OnTraitAdded从未被调用，pendingAbilityPawns队列为空，因此需要直接扫描来赋予缺失的能力
        /// 
        /// 补发只遍历未抑制的来源特性。来源已消失的技能不可能由该遍历发现，
        /// 因此补发后统一从实际能力列表反查孤儿技能，不对每个已有技能重复查找当前特性。
        /// </summary>
        public void EnsureAllPawnAbilities()
        {
            if (Current.ProgramState != ProgramState.Playing) return;

            var maps = Find.Maps;
            if (maps == null) return;

            using var sample = QING_Traits.PerfMonitor.Measure(QING_Traits.PerfModule.Ability);

            foreach (var map in maps)
            {
                if (map?.mapPawns == null) continue;

                var allPawns = map.mapPawns.AllPawnsSpawned;
                if (allPawns == null) continue;
                // 统计扫描候选数（含后续被过滤的角色），而非实际补发次数。
                QING_Traits.PerfMonitor.Add(QING_Traits.PerfCounter.AbilityPawns, allPawns.Count);

                foreach (var pawn in allPawns)
                {
                    EnsurePawnAbilities(pawn);
                }
            }
        }
    }
}
