using RimWorld;
using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性工作器统一 Tick 调度器
    ///
    /// 性能优化（v8 — 修复 TickRare/TickLong 频率被放大 42 倍）：
    /// 旧实现同时用了「全局计数器门禁」和「相位过滤」两道限制，两者叠加导致
    /// 单个 Pawn 的 TickRare 实际周期是设计值的约 42 倍、TickLong 约 1000 倍。
    /// 现改为纯错峰：每帧只处理 1/N 的 Pawn，N 帧轮完覆盖全员一遍。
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

        /// <summary>
        /// 错峰相位索引：每次 DoTick 调用递增一次（纯运行期状态，无需存档）
        /// 用于把 Pawn 均匀分配到 TickRare(42 相位) / TickLong(1000 相位) 的错峰槽位上。
        /// v8：取代旧的 _tickRareCounter / _tickLongCounter ——
        /// 旧计数器与循环内的相位过滤叠加，会把 TickRare 的实际周期放大 42 倍。
        /// </summary>
        private int _phaseIndex;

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
            using var sample = PerfMonitor.Measure(PerfModule.Worker);
            ticker?.DoTickInternal();
        }

        #endregion

        /// <summary>
        /// 内部Tick逻辑（v8 — 错峰相位重构）
        ///
        /// v8 修复：TickRare / TickLong 的频率被双重限制放大。
        /// 旧代码先要求 _tickRareCounter >= 2500（每 42 帧才成立一次），
        /// 又要求 rareOffset == rarePhase（只放行约 1/41 的 Pawn），
        /// 两者叠加后单个 Pawn 的实际周期 ≈ 42 × 2520t，是设计值的约 42 倍。
        /// 现改为：每帧都按相位放行 1/N，N 帧覆盖全员一遍。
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

            QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.EventSystemPatches.ClearTraitCacheIfNeeded();

            // 无活跃Pawn直接返回
            if (activeTickPawns.Count == 0) return;

            // === 错峰相位（v8 修复）===
            // 旧实现用 _tickRareCounter >= 2500 做全局门禁：因为 2500 不能被 60 整除，
            // 门禁每 42 次调用才开一次，而循环内又用 rarePhase 把 Pawn 切成 41 份，
            // 导致每一轮只有约 1/41 的 Pawn 收到 TickRare，单个 Pawn 的实际周期被放大到
            // 42 × 2520t ≈ 105840t（约 1.76 游戏天），比设计值慢约 42 倍。
            //
            // 正确语义：错峰 = 每帧只处理 1/N 的 Pawn，N 帧轮完刚好覆盖全员一遍。
            //   - rareSlotCount 向上取整：ceil(2500 / 60) = 42，每 42 帧（2520t）覆盖全员一次
            //   - longSlotCount 整除：60000 / 60 = 1000，每 1000 帧（60000t）覆盖全员一次
            // 相位用独立的调用计数器而非 TicksGame 派生值，避免调度器漏帧时相位错拍。
            const int rareSlotCount = (TICK_RARE_INTERVAL + TICK_INTERVAL - 1) / TICK_INTERVAL; // 42
            const int longSlotCount = TICK_LONG_INTERVAL / TICK_INTERVAL;                        // 1000

            int rarePhase = _phaseIndex % rareSlotCount;
            int longPhase = _phaseIndex % longSlotCount;

            // 每帧推进一次相位；21000 是 42 与 1000 的最小公倍数，
            // 在此归零可保持相位连续，同时避免 long 运行后的 int 溢出
            if (++_phaseIndex >= 21000) _phaseIndex = 0;

            // v7修复：HashOffset 错峰 Tick
            // 使用 callIndex = TicksGame / TICK_INTERVAL 作为调用序号
            // currentPhase = callIndex % TICK_INTERVAL 每调用轮转一次
            int callIndex = GenTicks.TicksGame / TICK_INTERVAL;
            int currentPhase = callIndex % TICK_INTERVAL;

            // 三个注册表属性在循环外取一次：避免 per-Pawn 重复访问静态属性
            bool hasTickWorkers = TraitWorkerRegistry.HasAnyTickWorkers;
            bool hasRareWorkers = TraitWorkerRegistry.HasAnyTickRareWorkers;
            bool hasLongWorkers = TraitWorkerRegistry.HasAnyTickLongWorkers;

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
                    // 同步清掉池中的强引用，否则已移除/死亡的 Pawn 会一直挂在池里无法被 GC
                    _snapshotPool[i] = null;
                    continue;
                }

                // 正常 Tick：每个 Pawn 按 thingIDNumber % 60 分配到60个相位之一
                // 每个相位在对应的 callIndex % 60 时被触发
                int pawnHashOffset = pawn.thingIDNumber % TICK_INTERVAL;

                if (hasTickWorkers && pawnHashOffset == currentPhase)
                {
                    TraitWorkerDispatch.DispatchTick(pawn);
                }

                // TickRare（每个 Pawn 每 42 帧 ≈ 2520t ≈ 1 游戏小时触发一次）
                if (hasRareWorkers && pawn.thingIDNumber % rareSlotCount == rarePhase)
                {
                    TraitWorkerDispatch.DispatchTickRare(pawn);
                }

                // TickLong（每个 Pawn 每 1000 帧 = 60000t ≈ 1 游戏天触发一次）
                if (hasLongWorkers && pawn.thingIDNumber % longSlotCount == longPhase)
                {
                    TraitWorkerDispatch.DispatchTickLong(pawn);
                }
            }

            // 循环结束后清空 count 之后的历史槽位：
            // 池只扩容不减容，若不清理，先前扩容留下的 Pawn 引用会永久驻留
            if (_snapshotPool.Length > count)
                System.Array.Clear(_snapshotPool, count, _snapshotPool.Length - count);
        }
    }
}
