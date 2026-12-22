using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 心情Worker：检测海洋环境并产生相应的心情效果
    /// </summary>
    public class ThoughtWorker_SeaSensitive : ThoughtWorker
    {
        private static readonly QING_Traits.ConditionCheckers.PawnSeaChecker mapSeaChecker = new()
        {
            Mode = QING_Traits.ConditionCheckers.PawnSeaChecker.SeaCheckMode.MapHasSea,
            RequiredSeaTiles = 40
        };

        /// <summary>
        /// 检查当前状态，判断是否应该触发心情
        /// </summary>
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || !p.Spawned || p.Map == null)
            {
                return ThoughtState.Inactive;
            }

            // 执行检测
            var context = new QING_Traits.ConditionCheckers.ConditionCheckContext(p);
            bool hasSea = mapSeaChecker.Check(context);

            if (hasSea)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            return ThoughtState.Inactive;
        }
    }

    /// <summary>
    /// 心情Worker：检测附近海洋环境并产生相应的心情效果
    /// </summary>
    public class ThoughtWorker_NearbySeaSensitive : ThoughtWorker
    {
        private static readonly QING_Traits.ConditionCheckers.PawnSeaChecker nearbySeaChecker = new()
        {
            Mode = QING_Traits.ConditionCheckers.PawnSeaChecker.SeaCheckMode.NearbySea,
            DetectionRadius = 5
        };

        /// <summary>
        /// 检查当前状态，判断是否应该触发心情
        /// </summary>
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || !p.Spawned || p.Map == null)
            {
                return ThoughtState.Inactive;
            }

            // 执行检测
            var context = new QING_Traits.ConditionCheckers.ConditionCheckContext(p);
            bool hasNearbySea = nearbySeaChecker.Check(context);

            if (hasNearbySea)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            return ThoughtState.Inactive;
        }
    }
}