#nullable enable
using RimWorld;
using System;
using System.Collections.Generic;
using Verse;

namespace QING_Traits.EventBus
{
    /// <summary>
    /// 按定义惰性索引静态扩展，工作器注册情况在分发时检查。
    /// </summary>
    internal static class TraitEventRoutes
    {
        [Flags]
        internal enum Route { None = 0, Ability = 1, Status = 2, Message = 4, Reader = 8 }

        private static readonly Dictionary<TraitDef, Route> routes = new();

        // 每次初始化重建定义路由，不触发事件或修改角色状态。
        internal static void Rebuild()
        {
            routes.Clear();
            var defs = DefDatabase<TraitDef>.AllDefsListForReading;
            routes.EnsureCapacity(defs.Count);
            foreach (var def in defs) For(def);
        }

        // 延续原事件总线的可空性上下文。离图时需把空地图传给各缓存，由各自的失效规则处理。
#nullable restore
        // 两种派发入口共享；离图、死亡另有候选实时校验，不依赖事件能否取得旧地图。
        internal static void InvalidateIndexes(IGameEvent gameEvent)
        {
            switch (gameEvent)
            {
                case TraitAddedEvent added:
                    GlobalBondScanCache.Invalidate(added.Pawn?.Map);
                    MapTraitCache.Invalidate(added.Pawn?.Map);
                    PatchSystem.Event.PatchManager_Event_事件管理.EventSystemPatches.InvalidateMoodTraits(added.Pawn);
                    if (added.Trait?.def?.defName == ThoughtWorker_Reiatsu.TraitName)
                        ThoughtWorker_Reiatsu.Invalidate(added.Pawn?.Map);
                    GameComponent_HediffExtension.MarkAbilityDirty(added.Pawn);
                    break;
                case TraitRemovedEvent removed:
                    GlobalBondScanCache.Invalidate(removed.Pawn?.Map);
                    MapTraitCache.Invalidate(removed.Pawn?.Map);
                    PatchSystem.Event.PatchManager_Event_事件管理.EventSystemPatches.InvalidateMoodTraits(removed.Pawn);
                    if (removed.Trait?.def?.defName == ThoughtWorker_Reiatsu.TraitName)
                        ThoughtWorker_Reiatsu.Invalidate(removed.Pawn?.Map);
                    GameComponent_HediffExtension.MarkAbilityDirty(removed.Pawn);
                    break;
                case PawnSpawnedEvent spawned:
                    ThoughtWorker_Reiatsu.Invalidate(spawned.Map);
                    GameComponent_HediffExtension.MarkAbilityDirty(spawned.Pawn);
                    break;
                case PawnKilledEvent:
                    MapTraitCache.RosterChanged();
                    break;
                case PawnResurrectedEvent revived:
                    MapTraitCache.RosterChanged();
                    ThoughtWorker_Reiatsu.Invalidate(revived.Pawn?.Map);
                    GameComponent_HediffExtension.MarkAbilityDirty(revived.Pawn);
                    break;
            }
        }

#nullable enable
        internal static Route For(TraitDef def)
        {
            if (routes.TryGetValue(def, out var value)) return value;
            if (def.GetModExtension<TraitAbilityExtension>()?.abilities != null) value |= Route.Ability;
            if (def.GetModExtension<TraitHediffExtension>()?.hediffApplications is { Count: > 0 }) value |= Route.Status;
            if (def.GetModExtension<TraitMessageExtension>() != null) value |= Route.Message;
            if (def.defName == "QING_SDZ") value |= Route.Reader;
            return routes[def] = value;
        }
    }

    public class TraitAddedEventHandler : IEventHandler
    {
        public void HandleEvent(IGameEvent gameEvent)
        {
            if (gameEvent is TraitAddedEvent e)
            {
                if (e.Pawn == null || e.Trait?.def == null) return;
                var route = TraitEventRoutes.For(e.Trait.def);
                bool worker = TraitWorkerRegistry.HasWorker(e.Trait.def);
                if (route == TraitEventRoutes.Route.None && !worker)
                {
                    PerfMonitor.Add(PerfCounter.SyncOnly);
                    if (e.Superseded && e.Pawn.story?.traits?.allTraits.Contains(e.Trait) == false)
                    {
                        QING_TraitCache.InvalidateColonyTrait(e.Trait.def.defName);
                        PerfMonitor.Add(PerfCounter.EventMerged);
                        return;
                    }
                }
                if ((route & TraitEventRoutes.Route.Ability) != 0) TraitAbilityUtility.OnTraitAdded(e.Pawn, e.Trait);
                // 普通特性也能触发其他状态的依赖刷新。
                using (PerfMonitor.Measure(PerfModule.TraitAddSync))
                    TraitHediffUtility.SyncTraitAdded(e.Pawn, e.Trait, (route & TraitEventRoutes.Route.Status) != 0);
                if ((route & TraitEventRoutes.Route.Message) != 0) Qing_MessagePatcher.OnTraitAdded(e.Pawn, e.Trait);
                if (worker) TraitWorkerDispatch.OnTraitAdded(e.Pawn, e.Trait);
                if ((route & TraitEventRoutes.Route.Reader) != 0) GameComponent_SDZ_Habit.NotifyPawn(e.Pawn);
            }
        }
    }

    /// <summary>
    /// 特性移除事件处理器
    /// </summary>
    public class TraitRemovedEventHandler : IEventHandler
    {
        public void HandleEvent(IGameEvent gameEvent)
        {
            if (gameEvent is TraitRemovedEvent e)
            {
                // 处理特性移除逻辑
                if (e.Pawn == null || e.Trait?.def == null) return;
                if (e.Trait.def == QING_TraitsDefOf.QING_MXZ && !AdventurerUtility.Owns(e.Pawn))
                    GameComponent_QuestTracker.GetTracker()?.Forget(e.Pawn);
                if ((TraitEventRoutes.For(e.Trait.def) & TraitEventRoutes.Route.Ability) != 0)
                    TraitAbilityUtility.OnTraitRemoved(e.Pawn, e.Trait);
                using (PerfMonitor.Measure(PerfModule.TraitRemoveSync))
                    TraitHediffUtility.OnTraitRemoved(e.Pawn, e.Trait);
                if (TraitWorkerRegistry.HasWorker(e.Trait.def)) TraitWorkerDispatch.OnTraitRemoved(e.Pawn, e.Trait);
            }
        }
    }

    /// <summary>
    /// 殖民者死亡事件处理器
    /// </summary>
    public class PawnKilledEventHandler : IEventHandler
    {
        public void HandleEvent(IGameEvent gameEvent)
        {
            if (gameEvent is PawnKilledEvent e)
            {
                // 处理击杀者获得健康状态的逻辑
                if (e.Killer != null && e.Killer != e.Pawn)
                {
                    GameComponent_HediffExtension.NotifyKill(e.Killer, e.Pawn);
                }

                // 处理被击杀者的死亡清理逻辑
                Qing_TraitManager.OnPawnDeath(e.Pawn);
            }
        }
    }

    /// <summary>
    /// 殖民者复活事件处理器
    /// </summary>
    public class PawnResurrectedEventHandler : IEventHandler
    {
        public void HandleEvent(IGameEvent gameEvent)
        {
            if (gameEvent is PawnResurrectedEvent e)
            {
                // 处理复活逻辑
                Qing_TraitManager.OnPawnResurrected(e.Pawn);
            }
        }
    }

    /// <summary>
    /// 殖民者生成事件处理器
    /// </summary>
    public class PawnSpawnedEventHandler : IEventHandler
    {
        public void HandleEvent(IGameEvent gameEvent)
        {
            if (gameEvent is PawnSpawnedEvent e)
            {
                // 只处理非重生的情况（第一次出现）
                if (!e.RespawningAfterLoad && e.Pawn.Faction == Faction.OfPlayer)
                {
                    Qing_MessagePatcher.CheckTraitMessages(e.Pawn);
                }

                // 关键修复：只在游戏进入 Playing 状态后才处理健康状态
                if (e.Pawn == null || e.Pawn.Dead || e.Pawn.Destroyed)
                {
                    return;
                }

                // 只在游戏进入 Playing 状态后处理
                if (Current.ProgramState != ProgramState.Playing)
                {
                    return;
                }

                // 确保角色有基本的初始化（health、story等）
                if (e.Pawn.health == null || e.Pawn.story == null)
                {
                    return;
                }

                // 注册Pawn到健康状态管理器（PawnSpawnedEvent无Trait信息，使用全量注册）
                GameComponent_HediffExtension.RegisterPawn(e.Pawn);

                GameComponent_HediffExtension.RefreshSpawnedPawn(e.Pawn);

                // 清理孤儿技能
                TraitAbilityUtility.CleanupOrphanedAbilities(e.Pawn);
                // 新殖民者加入或返回地图时立即检查是否需要登记阅读记录。
                GameComponent_SDZ_Habit.NotifyPawn(e.Pawn);
            }
        }
    }
}
