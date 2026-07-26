using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;

namespace QING_Traits
{
    public partial class GameComponent_HediffExtension : GameComponent
    {
        /// <summary>
        /// 注册单个新Spawn的Pawn（事件驱动入口）
        /// 由 Patch_事件监听器 的 SpawnSetup Postfix 调用
        /// 替代原来每60Tick全量扫描 DetectAndRegisterNewPawns
        /// </summary>
        public static void RegisterSinglePawn(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || pawn.Destroyed || pawn.story?.traits == null) return;

            var mgr = GetManager();
            if (mgr == null) return;

            // 已注册则跳过
            if (mgr.runtimeInstancesIndex.TryGetValue(pawn, out _)) return;

            // 1. 特性消息检查（仅玩家阵营）
            if (pawn.Faction == Faction.OfPlayer)
            {
                try
                {
                    Qing_MessagePatcher.CheckTraitMessages(pawn);
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"[QING_Traits] Message check error for {pawn.LabelShort}: {ex.Message}");
                }
            }

            // 2. 跳过无特性Pawn
            if (pawn.story.traits.allTraits.Count == 0) return;

            // 3. 注册并处理健康状态
            mgr.CachePawn(pawn);

            // 4. 立即触发强制检查
            if (mgr.runtimeInstancesIndex.TryGetValue(pawn, out var newInstancesSet))
            {
                foreach (var inst in newInstancesSet)
                    inst?.Tick(true);
            }

            // 5. 清理孤儿技能
            TraitAbilityUtility.CleanupOrphanedAbilities(pawn);
        }

        /// <summary>
        /// 低频兜底：扫描未注册的世界Pawn（caravan中的角色）
        /// 
        /// v3.0优化说明：
        /// 地图上的Pawn已通过 SpawnSetup 事件驱动注册，无需轮询
        /// 只有世界Pawn（不在任何地图上的caravan角色）需要定期兜底扫描
        /// 因为它们不经过 SpawnSetup/DeSpawn 流程
        /// </summary>
        private void ScanUnregisteredWorldPawns()
        {
            if (Find.WorldPawns?.AllPawnsAliveOrDead == null) return;

            foreach (var worldPawn in Find.WorldPawns.AllPawnsAliveOrDead)
            {
                if (worldPawn == null || worldPawn.Dead || worldPawn.Destroyed) continue;
                if (worldPawn.Spawned) continue; // 已在地图上，由SpawnSetup处理
                if (worldPawn.story?.traits == null) continue;

                bool alreadyRegistered = runtimeInstancesIndex.TryGetValue(worldPawn, out _);

                if (!alreadyRegistered && worldPawn.story.traits.allTraits.Count > 0)
                {
                    CachePawn(worldPawn);

                    if (runtimeInstancesIndex.TryGetValue(worldPawn, out var newInstancesSet))
                    {
                        foreach (var inst in newInstancesSet)
                            inst?.Tick(true);
                    }
                }
            }
        }

        /// <summary>
        /// 检测并注册新Spawn的Pawn（保留兼容性，供 RescanAllPawns 等场景使用）
        /// v3.0后仅用于初始化阶段的全量扫描（FinalizeInit/LoadedGame）
        /// 正常运行时由 RegisterSinglePawn(事件驱动) + ScanUnregisteredWorldPawns(兜底) 替代
        /// </summary>
        private void DetectAndRegisterNewPawns()
        {
            if (Current.ProgramState != ProgramState.Playing) return;

            var maps = Find.Maps;
            if (maps == null) return;

            foreach (var map in maps)
            {
                if (map?.mapPawns == null) continue;

                var allPawns = map.mapPawns.AllPawnsSpawned;
                if (allPawns == null) continue;

                foreach (var pawn in allPawns)
                {
                    if (pawn == null || pawn.Dead || pawn.Destroyed || pawn.story?.traits == null)
                        continue;

                    bool alreadyRegistered = runtimeInstancesIndex.TryGetValue(pawn, out _);

                    if (!alreadyRegistered)
                    {
                        if (pawn.Faction == Faction.OfPlayer)
                        {
                            try { Qing_MessagePatcher.CheckTraitMessages(pawn); }
                            catch (Exception ex) { LogUtil.Error($"[QING_Traits] Message check error: {ex.Message}"); }
                        }

                        if (pawn.story.traits.allTraits.Count == 0) continue;

                        CachePawn(pawn);

                        if (runtimeInstancesIndex.TryGetValue(pawn, out var newInstancesSet))
                        {
                            foreach (var inst in newInstancesSet)
                                inst?.Tick(true);
                        }

                        TraitAbilityUtility.CleanupOrphanedAbilities(pawn);
                    }
                }
            }

            ScanUnregisteredWorldPawns();
        }

        /// <summary>
        /// 重新扫描所有角色
        /// </summary>
        public void RescanAllPawns()
        {
            RuntimeInstances?.Clear();
            runtimeInstancesIndex = new ConditionalWeakTable<Pawn, HashSet<TraitHediffRuntimeInstance>>();

            if (Current.ProgramState != ProgramState.Playing) return;

            var maps = Find.Maps;
            if (maps != null)
            {
                foreach (var map in maps)
                {
                    if (map?.mapPawns == null) continue;

                    var allPawns = map.mapPawns.AllPawnsSpawned;
                    if (allPawns == null) continue;

                    foreach (var pawn in allPawns)
                        CachePawn(pawn);
                }
            }

            if (Find.WorldPawns != null && Find.WorldPawns.AllPawnsAliveOrDead != null)
            {
                foreach (var worldPawn in Find.WorldPawns.AllPawnsAliveOrDead)
                {
                    if (worldPawn == null || worldPawn.Dead || worldPawn.Destroyed) continue;
                    if (worldPawn.Spawned) continue;
                    CachePawn(worldPawn);
                }
            }

            RebuildEventBuckets();
        }

        /// <summary>
        /// 缓存单个角色的特性健康状态
        /// </summary>
        public void CachePawn(Pawn pawn)
        {
            if (pawn?.story?.traits == null) return;

            var allTraits = pawn.story.traits.allTraits;
            if (allTraits == null) return;

            foreach (var trait in allTraits)
            {
                if (trait == null || trait.Suppressed) continue;

                var ext = trait.def?.GetModExtension<TraitHediffExtension>();
                if (ext == null || ext.hediffApplications == null || ext.hediffApplications.Count == 0)
                    continue;

                bool alreadyExists = false;
                if (runtimeInstancesIndex.TryGetValue(pawn, out var existingInstances))
                {
                    foreach (var existing in existingInstances)
                    {
                        if (existing.traitDef == trait.def)
                        {
                            alreadyExists = true;
                            break;
                        }
                    }
                }

                if (!alreadyExists)
                {
                    var newInstance = new TraitHediffRuntimeInstance(pawn, trait.def, ext);

                    RuntimeInstances.Add(newInstance);

                    var pawnInstances = runtimeInstancesIndex.GetValue(pawn, _ => []);
                    pawnInstances.Add(newInstance);

                    RegisterToEventBuckets(newInstance);
                }
            }
        }
    }
}
