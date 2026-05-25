using RimWorld;
using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性工作器统一 Tick 调度器
    ///
    /// 性能优化（v3）：
    /// - 参考Vanilla Traits Expanded的成熟配置
    /// - Tick: 60tick（1秒）- 高频实时检测
    /// - TickRare: 300tick（5秒）- 中频状态更新
    /// - TickLong: 500tick（8秒）- 低频定期检查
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

        /// <summary>
        /// 基础Tick间隔（参考VTE成熟配置）
        /// 60 Tick = 1秒，适用于大多数特性逻辑
        /// </summary>
        private const int TICK_INTERVAL = 60;

        private const int TICK_RARE_INTERVAL = 300;
        private const int TICK_LONG_INTERVAL = 500;

        /// <summary>
        /// 每 Tick (60次/秒) 调用 — 高频事件
        /// 分发给标记了 [TraitWorkerTick(TickGroup.Tick)] 的 Worker
        ///
        /// 性能优化：添加基础间隔控制（v3: 每60tick=1秒执行一次）
        /// </summary>
        public override void GameComponentTick()
        {
            if (!TraitWorkerRegistry.HasAnyTickWorkers &&
                !TraitWorkerRegistry.HasAnyTickRareWorkers &&
                !TraitWorkerRegistry.HasAnyTickLongWorkers)
                return;

            // ✅ 性能优化：基础间隔控制（v3: 每60tick=1秒）
            _tickCounter++;
            if (_tickCounter < TICK_INTERVAL)
            {
                // 即使不执行Tick，仍需更新Rare/Long计数器以保持时间准确性
                _tickRareCounter++;
                _tickLongCounter++;
                return;
            }
            _tickCounter = 0;  // 重置计数器

            QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.EventSystemPatches.ClearTraitCacheIfNeeded();

            foreach (Map map in Find.Maps)
            {
                if (map == null) continue;
                List<Pawn> colonists = map.mapPawns.FreeColonistsSpawned;
                for (int i = 0; i < colonists.Count; i++)
                {
                    Pawn pawn = colonists[i];

                    // ✅ 基础Tick（每60tick=1秒执行一次）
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
}
