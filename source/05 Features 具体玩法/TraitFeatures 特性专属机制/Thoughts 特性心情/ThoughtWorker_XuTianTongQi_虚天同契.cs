using QING_Traits.Utilities;
using RimWorld;
using Verse;

namespace QING_Traits
{
    // 虚天同契特性思考工作者
    // 当附近有QING_XTTQ特性的角色时，激活心情效果
    // 注意：此特性需要异象DLC
    public class ThoughtWorker_XuTianTongQi : ThoughtWorker
    {
        // 常量：最大生效距离（15格）
        private const float MaxDistance = 15f;

        // 缓存特性定义，避免重复查找
        private static TraitDef cachedXTTQTrait = null;
        private static bool hasCheckedTrait = false;

        // 获取QING_XTTQ特性定义（安全方式，处理DLC不存在的情况）
        private static TraitDef GetXTTQTrait()
        {
            if (!hasCheckedTrait)
            {
                hasCheckedTrait = true;
                // 检查异象DLC是否加载
                if (ModDetectionUtility.IsAnomalyActive)
                {
                    cachedXTTQTrait = DefDatabase<TraitDef>.GetNamedSilentFail("QING_XTTQ");
                }
            }
            return cachedXTTQTrait;
        }

        private MapTraitCache.EmptyMap emptyMap;

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (emptyMap.Skip(p?.Map)) return ThoughtState.Inactive;
            using var sample = PerfMonitor.Measure(PerfModule.XuTianMood);
            // 1. 检查角色是否有效（在地图上、存活、非动物）
            if (!p.Spawned || p.Map == null || p.Dead || !p.RaceProps.Humanlike)
                return ThoughtState.Inactive;

            // 2. 获取特性定义（如果DLC未加载则返回Inactive）
            TraitDef xttqTrait = GetXTTQTrait();
            if (xttqTrait == null)
                return ThoughtState.Inactive;

            // 心情与征召无关。候选可复用，距离和在图状态必须实时判断。
            var holders = MapTraitCache.HumanlikeHolders(p.Map, xttqTrait);
            if (holders.Count == 0)
            {
                emptyMap.Remember(p.Map, MapTraitCache.LastScan(p.Map));
                PerfMonitor.Add(PerfCounter.AbsentTrait);
                return ThoughtState.Inactive;
            }
            foreach (Pawn other in holders)
            {
                if (other != p && !other.Dead && other.Map == p.Map &&
                    p.Position.InHorDistOf(other.Position, MaxDistance) &&
                    other.story?.traits?.HasTrait(xttqTrait) == true)
                    return ThoughtState.ActiveAtStage(0);
            }
            return ThoughtState.Inactive;
        }
    }
}
