using RimWorld;
using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性工作器统一 Tick 调度器
    ///
    /// 性能优化（v5 — 分层错峰优化）：
    /// 1. HashOffset 错峰：每个 Pawn 按 thingIDHash 分配到不同的帧，平摊计算压力
    /// 2. 修复 TickRare/TickLong 计数器：使用正确的间隔常量（2500t≈1游戏小时, 60000t≈1游戏天）
    /// 3. 稀有度分层：未来可扩展为不同稀有度特性使用不同 Tick 频率
    ///
    /// 性能优化（v4 — 事件驱动）：
    /// - 维护活跃Pawn集合（只有拥有Tick Worker特性的角色才在其中）
    /// - 通过 TraitAdded/TraitRemoved/SpawnSetup/DeSpawn 事件自动注册/注销
    /// - Tick时只遍历活跃集合，不再全量扫描所有地图×所有殖民者
    ///
    /// v6 — 统一调度器接入：
    /// - DoTick() 静态方法由 UnifiedTickScheduler 每60t调用
    /// - 不再重写 GameComponentTick，统一入口减少函数调用开销
    /// </summary>
    public class GameComponent_TraitWorkerTicker : GameComponent
    {
        public GameComponent_TraitWorkerTicker()
        {
        }

        public GameComponent_TraitWorkerTicker(Game _)
        {
        }

        private int _tickRareCounter;
        private int _tickLongCounter;

        /// <summary>
        /// 快照数组池：避免每60t分配新数组
        /// 只在 activeTickPawns 数量增长时扩容
        /// </summary>
        private Pawn[] _snapshotPool = System.Array.Empty<Pawn>();

        /// <summary>
        /// Tick 分发间隔（1秒=60tick）
        /// </summary>
        private const int TICK_INTERVAL = 60;

        /// <summary>
        /// TickRare 分发间隔（2500tick ≈ 1游戏小时）
        /// 约42秒实时时间
        /// </summary>
        private const int TICK_RARE_INTERVAL = 2500;

        /// <summary>
        /// TickLong 分发间隔（60000tick ≈ 1游戏天）
        /// 约16.7分钟实时时间
        /// </summary>
        private const int TICK_LONG_INTERVAL = 60000;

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
        /// 当Pawn失去所有带Tick Worker的特性时调用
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

        #region 统一调度器入口

        /// <summary>
        /// 由 UnifiedTickScheduler 每60tick调用
        /// 替代原来的 GameComponentTick
        /// </summary>
        public static void DoTick()
        {
            var ticker = Current.Game?.GetComponent<GameComponent_TraitWorkerTicker>();
            ticker?.DoTickInternal();
        }

        #endregion

        /// <summary>
        /// 内部Tick逻辑（v7 — 修复错峰Bug + 移除冗余计数器）
        ///
        /// 修复 Tick 错峰 Bug：
        /// DoTick() 由 UnifiedTickScheduler 每60t精确调用一次，
        /// 调用时 GenTicks.TicksGame % 60 恒为 0，
        /// 导致原来的 GenTicks.TicksGame % TICK_INTERVAL 恒为 0。
        /// 偏移 1~59 的 Pawn 永远不会收到 Tick 事件。
        ///
        /// 修复方案：使用 callIndex = TicksGame / TICK_INTERVAL 作为调用序号，
        /// currentPhase = callIndex % TICK_INTERVAL，随每次调用轮转 0→1→...→59→0。
        ///
        /// 移除冗余计数器：
        /// DoTick() 由调度器保证每60t精确调用，内部累加计数器无意义。
        /// </summary>
        private void DoTickInternal()
        {
            if (!TraitWorkerRegistry.HasAnyTickWorkers &&
                !TraitWorkerRegistry.HasAnyTickRareWorkers &&
                !TraitWorkerRegistry.HasAnyTickLongWorkers)
                return;

            // Rare/Long 计数器：每次调用递增60（已被调度器精确限频）
            _tickRareCounter += TICK_INTERVAL;
            _tickLongCounter += TICK_INTERVAL;

            QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.EventSystemPatches.ClearTraitCacheIfNeeded();

            // 无活跃Pawn直接返回
            if (activeTickPawns.Count == 0) return;

            // 检查 TickRare / TickLong 是否到了触发时间
            bool tickRareThisFrame = _tickRareCounter >= TICK_RARE_INTERVAL;
            bool tickLongThisFrame = _tickLongCounter >= TICK_LONG_INTERVAL;

            if (tickRareThisFrame) _tickRareCounter = 0;
            if (tickLongThisFrame) _tickLongCounter = 0;

            // v7修复：HashOffset 错峰 Tick
            // 使用 callIndex = TicksGame / TICK_INTERVAL 作为调用序号
            // currentPhase = callIndex % TICK_INTERVAL 每调用轮转一次
            int callIndex = GenTicks.TicksGame / TICK_INTERVAL;
            int currentPhase = callIndex % TICK_INTERVAL;

            // 使用池化快照数组，避免每60t分配新数组
            int count = activeTickPawns.Count;
            if (_snapshotPool.Length < count)
                _snapshotPool = new Pawn[count];
            activeTickPawns.CopyTo(_snapshotPool);

            for (int i = 0; i < count; i++)
            {
                Pawn pawn = _snapshotPool[i];

                // 统一走全局离图冻结闸门：离图/死亡/销毁的角色移出活跃集合
                // 回图时由 SpawnSetup → ReevaluateActiveStatus 重新注册
                if (!pawn.IsMountActive())
                {
                    activeTickPawns.Remove(pawn);
                    continue;
                }

                // 正常 Tick：每个 Pawn 按 thingIDNumber % 60 分配到60个相位之一
                // 每个相位在对应的 callIndex % 60 时被触发
                int pawnHashOffset = pawn.thingIDNumber % TICK_INTERVAL;

                if (TraitWorkerRegistry.HasAnyTickWorkers && pawnHashOffset == currentPhase)
                {
                    TraitWorkerDispatch.DispatchTick(pawn);
                }

                // TickRare（每2500t≈1游戏小时触发）
                if (TraitWorkerRegistry.HasAnyTickRareWorkers && tickRareThisFrame)
                {
                    int rareSlotCount = TICK_RARE_INTERVAL / TICK_INTERVAL;
                    int rareOffset = pawn.thingIDNumber % rareSlotCount;
                    int rarePhase = callIndex % rareSlotCount;
                    if (rareOffset == rarePhase)
                    {
                        TraitWorkerDispatch.DispatchTickRare(pawn);
                    }
                }

                // TickLong（每60000t≈1游戏天触发）
                if (TraitWorkerRegistry.HasAnyTickLongWorkers && tickLongThisFrame)
                {
                    int longSlotCount = TICK_LONG_INTERVAL / TICK_INTERVAL;
                    int longOffset = pawn.thingIDNumber % longSlotCount;
                    int longPhase = callIndex % longSlotCount;
                    if (longOffset == longPhase)
                    {
                        TraitWorkerDispatch.DispatchTickLong(pawn);
                    }
                }
            }
        }
    }
}
