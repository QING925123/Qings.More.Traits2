using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 心情Worker：检测山脉环境并产生相应的心情效果
    /// </summary>
    public class ThoughtWorker_MountainSensitive : ThoughtWorker
    {
        private static readonly QING_Traits.ConditionCheckers.PawnMountainChecker mapMountainChecker = new()
        {
            Mode = QING_Traits.ConditionCheckers.PawnMountainChecker.MountainCheckMode.MapHasMountain,
            RequiredMountainTiles = 100
        };

        private static readonly QING_Traits.ConditionCheckers.PawnMountainChecker nearbyMountainChecker = new()
        {
            Mode = QING_Traits.ConditionCheckers.PawnMountainChecker.MountainCheckMode.NearbyMountain,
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
            bool hasMountain = mapMountainChecker.Check(context);

            if (hasMountain)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            bool hasNearbyMountain = nearbyMountainChecker.Check(context);
            if (hasNearbyMountain)
            {
                return ThoughtState.ActiveAtStage(1);
            }

            return ThoughtState.Inactive;
        }
    }
}