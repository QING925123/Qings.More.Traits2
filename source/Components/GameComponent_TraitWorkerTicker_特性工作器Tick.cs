using RimWorld;
using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性工作器统一 Tick 调度器
    ///
    /// 性能优化（v4 — 事件驱动）：
    /// - 维护活跃Pawn集合（只有拥有Tick Worker特性的角色才在其中）
    /// - 通过 TraitAdded/TraitRemoved/SpawnSetup/DeSpawn 事件自动注册/注销
    /// - Tick时只遍历活跃集合，不再全量扫描所有地图×所有殖民者
    ///
    /// 预期性能提升：
    /// - 20人档中只有3-5人有Tick Worker特性 → 从扫描20人降至3-5人（~75%减少）
    /// - 多地图场景下收益更显著（原方案每地图都全量扫一遍）
    /// </summary>
    public class GameComponent_TraitWorkerTicker : GameComponent
    {
        public GameComponent_TraitWorkerTicker()
        {
        }

        public GameComponent_TraitWorkerTicker(Game _)
        {
        }

        private int _tickCounter;
        private int _tickRareCounter;
        private int _tickLongCounter;

        private const int TICK_INTERVAL = 60;
        private const int TICK_RARE_INTERVAL = 300;
        private const int TICK_LONG_INTERVAL = 500;

        /// <summary>
        /// 活跃Pawn集合：只包含拥有需要Tick分发的Worker特性的角色
        /// 通过 RegisterActivePawn / UnregisterActivePawn 事件驱动维护
        /// </summary>
        private readonly HashSet<Pawn> activeTickPawns = [];

        #region 公开注册接口（供 TraitWorkerDispatch 和 Patch_事件监听器 调用）

        /// <summary>
        /// 注册Pawn到活跃集合
        /// 当Pawn获得一个带 [TraitWorkerTick] 的特性时调用
        /// 幂等：重复注册不会产生副作用
        /// </summary>
        public static void RegisterActivePawn(Pawn pawn)
        {
            var ticker = Current.Game?.GetComponent<GameComponent_TraitWorkerTicker>();
            if (ticker == null || pawn == null) return;
            ticker.activeTickPawns.Add(pawn);
        }

        /// <summary>
        /// 从活跃集合注销Pawn
        /// 当Pawn失去所有带 [TraitWorkerTick] 的特性时调用
        /// 或 Pawn 死亡/销毁时调用
        /// </summary>
        public static void UnregisterActivePawn(Pawn pawn)
        {
            var ticker = Current.Game?.GetComponent<GameComponent_TraitWorkerTicker>();
            if (ticker == null || pawn == null) return;
            ticker.activeTickPawns.Remove(pawn);
        }

        /// <summary>
        /// 重新评估Pawn是否应该留在活跃集合中
        /// 在特性移除后调用：检查该Pawn是否仍有其他带Tick Worker的特性
        /// </summary>
        public static void ReevaluateActiveStatus(Pawn pawn)
        {
            if (pawn?.story?.traits?.allTraits == null) return;

            bool shouldActivate = false;
            var traits = pawn.story.traits.allTraits;
            for (int i = 0; i < traits.Count; i++)
            {
                var trait = traits[i];
                if (trait != null && !trait.Suppressed && TraitWorkerRegistry.TraitDefHasAnyTickWorker(trait.def))
                {
                    shouldActivate = true;
                    break;
                }
            }

            if (shouldActivate)
                RegisterActivePawn(pawn);
            else
                UnregisterActivePawn(pawn);
        }

        #endregion

        public override void GameComponentTick()
        {
            if (!TraitWorkerRegistry.HasAnyTickWorkers &&
                !TraitWorkerRegistry.HasAnyTickRareWorkers &&
                !TraitWorkerRegistry.HasAnyTickLongWorkers)
                return;

            _tickCounter++;
            if (_tickCounter < TICK_INTERVAL)
            {
                _tickRareCounter++;
                _tickLongCounter++;
                return;
            }
            _tickCounter = 0;

            QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.EventSystemPatches.ClearTraitCacheIfNeeded();

            // ✅ v4优化：只遍历活跃Pawn集合，而非 Find.Maps × FreeColonistsSpawned 全量扫描
            // 使用ToArray快照避免遍历时修改集合导致的异常
            if (activeTickPawns.Count == 0) return;

            var snapshot = new Pawn[activeTickPawns.Count];
            activeTickPawns.CopyTo(snapshot);

            for (int i = 0; i < snapshot.Length; i++)
            {
                Pawn pawn = snapshot[i];

                if (pawn == null || pawn.Dead || pawn.Destroyed || !pawn.Spawned)
                {
                    activeTickPawns.Remove(pawn);
                    continue;
                }

                if (TraitWorkerRegistry.HasAnyTickWorkers)
                    TraitWorkerDispatch.DispatchTick(pawn);

                _tickRareCounter++;
                if (_tickRareCounter >= TICK_RARE_INTERVAL)
                {
                    _tickRareCounter = 0;
                    if (TraitWorkerRegistry.HasAnyTickRareWorkers)
                        TraitWorkerDispatch.DispatchTickRare(pawn);
                }

                _tickLongCounter++;
                if (_tickLongCounter >= TICK_LONG_INTERVAL)
                {
                    _tickLongCounter = 0;
                    if (TraitWorkerRegistry.HasAnyTickLongWorkers)
                        TraitWorkerDispatch.DispatchTickLong(pawn);
                }
            }
        }
    }
}
