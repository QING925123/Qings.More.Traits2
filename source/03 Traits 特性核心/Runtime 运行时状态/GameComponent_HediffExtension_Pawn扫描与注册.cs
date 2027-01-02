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
            List<TraitHediffRuntimeInstance> expired = null;
            runtimeInstances.RemoveAll(instance =>
            {
                Pawn holder = instance?.pawn;
                TraitDef def = instance?.traitDef;
                if (holder == null || holder.Dead || holder.Destroyed || def == null ||
                    holder.story?.traits?.allTraits is not { } traits ||
                    def.GetModExtension<TraitHediffExtension>() is not { hediffApplications.Count: > 0 } extension)
                    return true;

                instance.extension = extension;
                // 暂停移除后立即保存时，移除事件还在队列里。不能在 RemoveAll 回调中
                // 修改角色健康状态，也不能把仍在列表中的受抑制特性当成已移除。
                if (!traits.Exists(t => t?.def == def))
                {
                    (expired ??= []).Add(instance);
                    return true;
                }
                if (!seen.Add((holder, def))) return true;
                runtimeInstancesIndex.GetValue(holder, static _ => []).Add(instance);
                return false;
            });

            // 先建立完整索引，再处理跨角色的来源，避免按地图或世界角色遍历顺序误删。
            List<Hediff> sourced = null;
            void RestorePawn(Pawn pawn)
            {
                CachePawn(pawn);
                if (pawn == null || pawn.Dead || pawn.Destroyed ||
                    pawn.health?.hediffSet?.hediffs is not { } effects) return;
                foreach (var effect in effects)
                    if (TraitHediffRuntimeInstance.FindTraitSource(effect)?.sourceTraitDef != null)
                        (sourced ??= []).Add(effect);
            }

            foreach (Map map in Find.Maps)
            {
                var spawned = map.mapPawns.AllPawnsSpawned;
                for (int i = 0; i < spawned.Count; i++)
                    RestorePawn(spawned[i]);
            }

            if (Find.WorldPawns != null)
            {
                foreach (var worldPawn in Find.WorldPawns.AllPawnsAlive)
                    if (!worldPawn.Spawned && !worldPawn.Destroyed)
                        RestorePawn(worldPawn);
            }
            RebuildEventBuckets();

            // PostLoadInit 已恢复各实例持有的引用。只释放缺失的来源，保留其他来源及其进度。
            if (expired != null)
                foreach (var instance in expired)
                    if (!instance.pawn.story.traits.allTraits.Exists(t => t?.def == instance.traitDef))
                        CleanupInstance(instance);
            if (sourced != null)
                foreach (var effect in sourced)
                    RestoreKnownSource(effect);
        }

        // 仅处理有来源证据、且配置仍然匹配的状态。丢失引用、死亡和临时抑制不等于移除。
        private void RestoreKnownSource(Hediff effect)
        {
            if (effect.pawn?.health?.hediffSet?.hediffs.Contains(effect) != true) return;
            var source = TraitHediffRuntimeInstance.FindTraitSource(effect);
            var holder = source?.sourcePawn;
            var trait = source?.sourceTraitDef;
            if (holder == null || holder.Dead || holder.Destroyed || trait == null ||
                holder.story?.traits?.allTraits is not { } traits) return;
            var config = trait.GetModExtension<TraitHediffExtension>()?.hediffApplications?
                .Find(app => app?.hediffDef == effect.def && (app.IsRadiusEffect || holder == effect.pawn));
            if (config == null) return;
            if (!traits.Exists(t => t?.def == trait))
            {
                if (source.ReleaseSource(holder, trait)) effect.pawn.health.RemoveHediff(effect);
                return;
            }

            if (!runtimeInstancesIndex.TryGetValue(holder, out var instances)) return;
            foreach (var instance in instances)
                if (instance.traitDef == trait)
                {
                    instance.RestoreOwnership(effect, config);
                    break;
                }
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
