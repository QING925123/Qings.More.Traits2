using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    public partial class GameComponent_HediffExtension : GameComponent
    {
        /// <summary>
        /// 注册单个新Spawn的Pawn（事件驱动入口）
        /// 由 Patch_事件监听器 的 SpawnSetup Postfix 调用
        /// </summary>
        public static void RegisterSinglePawn(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || pawn.Destroyed || pawn.story?.traits == null) return;

            var mgr = GetManager();
            if (mgr == null) return;
            bool ready = Current.ProgramState == ProgramState.Playing && mgr.eventBuckets != null;
            if (ready && mgr.runtimeInstancesIndex.TryGetValue(pawn, out _))
            {
                mgr.UpdatePawn(pawn);
                return;
            }

            // 1. 特性消息检查（仅玩家阵营）
            if (pawn.Faction == Faction.OfPlayer)
            {
                try
                {
                    Qing_MessagePatcher.CheckTraitMessages(pawn);
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"Message check error for {pawn.LabelShort}: {ex}");
                }
            }

            // 保留开局特性消息，但要等交叉引用和事件桶就绪后再应用健康状态。
            if (!ready || pawn.story.traits.allTraits.Count == 0) return;

            mgr.UpdatePawn(pawn);
            TraitAbilityUtility.CleanupOrphanedAbilities(pawn);
        }

        /// <summary>保留存档中的运行实例，按当前有效特性补齐缺项，最后一次性重建事件桶。</summary>
        public void RescanAllPawns()
        {
            if (Current.ProgramState != ProgramState.Playing) return;

            eventBuckets = null;
            coveredLocal = null;
        runtimeInstancesIndex = new();
            var seen = new HashSet<(Pawn, TraitDef)>();
            runtimeInstances.RemoveAll(instance =>
            {
                Pawn holder = instance?.pawn;
                TraitDef def = instance?.traitDef;
                if (holder == null || holder.Dead || holder.Destroyed || def == null ||
                    holder.story?.traits?.allTraits?.Exists(t => t?.def == def) != true ||
                    def.GetModExtension<TraitHediffExtension>() is not { hediffApplications.Count: > 0 } extension ||
                    !seen.Add((holder, def)))
                    return true;

                instance.extension = extension;
                runtimeInstancesIndex.GetValue(holder, static _ => []).Add(instance);
                return false;
            });

            foreach (Map map in Find.Maps)
            {
                var spawned = map.mapPawns.AllPawnsSpawned;
                for (int i = 0; i < spawned.Count; i++)
                    CachePawn(spawned[i]);
            }

            if (Find.WorldPawns != null)
            {
                foreach (var worldPawn in Find.WorldPawns.AllPawnsAlive)
                    if (!worldPawn.Spawned && !worldPawn.Destroyed)
                        CachePawn(worldPawn);
            }
            RebuildEventBuckets();
        }

        /// <summary>
        /// 缓存单个角色的特性健康状态
        /// </summary>
        public void CachePawn(Pawn pawn) => CachePawn(pawn, activateStatic: true);

        private void CachePawn(Pawn pawn, bool activateStatic)
        {
            if (pawn?.story?.traits == null) return;

            // 进入游戏时沿用地图和世界角色的同一轮登记，恢复非持久化的临时人格。
            SoulforgerUtility.Refresh(pawn);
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
                    coveredLocal = null;
            pawnInstances.Add(newInstance);

                    if (activateStatic)
                        RegisterToEventBuckets(newInstance);
                    else
                        IndexInstance(newInstance);
                }
            }
        }
    }
}
