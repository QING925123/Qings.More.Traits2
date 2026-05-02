using RimWorld;
using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性工作器统一 Tick 调度器
    /// 
    /// 职责：
    /// 作为唯一的 GameComponent 入口，将 RimWorld 的三种 Tick 频率
    /// 统一分发到 TraitWorkerDispatch，由 Dispatch 层负责找到对应的 Worker 并调用
    /// 
    /// 设计原则：
    /// - 替代各散落的 GameComponent（CSYJ/QXFZ 等）的独立 Tick 逻辑
    /// - 未来所有需要周期性检查的特性行为，都通过 Worker.OnTick/OnTickRare/OnTickLong 实现
    /// - 性能优化：只在有注册 Worker 的 Pawn 上执行分发
    /// 
    /// 接入方式：
    /// 在 Defs/ 中注册此 GameComponent（通常在 XML 中自动识别）
    /// </summary>
    public class GameComponent_TraitWorkerTicker : GameComponent
    {
        public GameComponent_TraitWorkerTicker(Game game)
        {
        }
        private int _tickRareCounter;
        private int _tickLongCounter;

        private const int TICK_RARE_INTERVAL = 250;
        private const int TICK_LONG_INTERVAL = 2000;

        /// <summary>
        /// 每 Tick (60次/秒) 调用 — 高频事件
        /// 分发给标记了 [TraitWorkerTick(TickGroup.Tick)] 的 Worker
        /// 
        /// 典型用途：
        /// - 实时状态检测（如：是否在战斗中、是否在雨中）
        /// - 短间隔计时器递减
        /// - 视觉效果更新
        /// </summary>
        public override void GameComponentTick()
        {
            if (!TraitWorkerRegistry.HasAnyTickWorkers &&
                !TraitWorkerRegistry.HasAnyTickRareWorkers &&
                !TraitWorkerRegistry.HasAnyTickLongWorkers)
                return;

            QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.EventSystemPatches.ClearTraitCacheIfNeeded();

            foreach (Map map in Find.Maps)
            {
                if (map == null) continue;
                List<Pawn> colonists = map.mapPawns.FreeColonistsSpawned;
                for (int i = 0; i < colonists.Count; i++)
                {
                    Pawn pawn = colonists[i];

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
