using RimWorld;
using Verse;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{
    /// <summary>
    /// 心情Worker：检测春天并产生相应的心情效果
    /// </summary>
    public class ThoughtWorker_SpringSensitive : ThoughtWorker
    {
        private static readonly PawnSeasonChecker seasonChecker = new() { RequiredSeason = Season.Spring };

        /// <summary>
        /// 检查当前状态，判断是否应该触发心情
        /// </summary>
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || !p.Spawned || p.MapHeld == null)
            {
                return ThoughtState.Inactive;
            }

            bool isSpring = seasonChecker.Check(new ConditionCheckContext(p));

            if (isSpring)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            return ThoughtState.Inactive;
        }
    }

    /// <summary>
    /// 心情Worker：检测夏天并产生相应的心情效果
    /// </summary>
    public class ThoughtWorker_SummerSensitive : ThoughtWorker
    {
        private static readonly PawnSeasonChecker seasonChecker = new() { RequiredSeason = Season.Summer };

        /// <summary>
        /// 检查当前状态，判断是否应该触发心情
        /// </summary>
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || !p.Spawned || p.MapHeld == null)
            {
                return ThoughtState.Inactive;
            }

            bool isSummer = seasonChecker.Check(new ConditionCheckContext(p));

            if (isSummer)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            return ThoughtState.Inactive;
        }
    }

    /// <summary>
    /// 心情Worker：检测秋天并产生相应的心情效果
    /// </summary>
    public class ThoughtWorker_FallSensitive : ThoughtWorker
    {
        private static readonly PawnSeasonChecker seasonChecker = new() { RequiredSeason = Season.Fall };

        /// <summary>
        /// 检查当前状态，判断是否应该触发心情
        /// </summary>
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || !p.Spawned || p.MapHeld == null)
            {
                return ThoughtState.Inactive;
            }

            bool isFall = seasonChecker.Check(new ConditionCheckContext(p));

            if (isFall)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            return ThoughtState.Inactive;
        }
    }

    /// <summary>
    /// 心情Worker：检测冬天并产生相应的心情效果
    /// </summary>
    public class ThoughtWorker_WinterSensitive : ThoughtWorker
    {
        private static readonly PawnSeasonChecker seasonChecker = new() { RequiredSeason = Season.Winter };

        /// <summary>
        /// 检查当前状态，判断是否应该触发心情
        /// </summary>
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || !p.Spawned || p.MapHeld == null)
            {
                return ThoughtState.Inactive;
            }

            bool isWinter = seasonChecker.Check(new ConditionCheckContext(p));

            if (isWinter)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            return ThoughtState.Inactive;
        }
    }
}
