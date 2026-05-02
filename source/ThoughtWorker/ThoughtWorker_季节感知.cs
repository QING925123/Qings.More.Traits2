using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 心情Worker：检测春天并产生相应的心情效果
    /// </summary>
    public class ThoughtWorker_SpringSensitive : ThoughtWorker
    {
        /// <summary>
        /// 检查当前状态，判断是否应该触发心情
        /// </summary>
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || !p.Spawned || p.MapHeld == null)
            {
                return ThoughtState.Inactive;
            }

            // 创建季节检测器（春天）
            var seasonChecker = new QING_Traits.ConditionCheckers.PawnSeasonChecker
            {
                RequiredSeason = Season.Spring
            };

            // 执行检测
            var context = new QING_Traits.ConditionCheckers.ConditionCheckContext(p);
            bool isSpring = seasonChecker.Check(context);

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
        /// <summary>
        /// 检查当前状态，判断是否应该触发心情
        /// </summary>
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || !p.Spawned || p.MapHeld == null)
            {
                return ThoughtState.Inactive;
            }

            // 创建季节检测器（夏天）
            var seasonChecker = new QING_Traits.ConditionCheckers.PawnSeasonChecker
            {
                RequiredSeason = Season.Summer
            };

            // 执行检测
            var context = new QING_Traits.ConditionCheckers.ConditionCheckContext(p);
            bool isSummer = seasonChecker.Check(context);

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
        /// <summary>
        /// 检查当前状态，判断是否应该触发心情
        /// </summary>
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || !p.Spawned || p.MapHeld == null)
            {
                return ThoughtState.Inactive;
            }

            // 创建季节检测器（秋天）
            var seasonChecker = new QING_Traits.ConditionCheckers.PawnSeasonChecker
            {
                RequiredSeason = Season.Fall
            };

            // 执行检测
            var context = new QING_Traits.ConditionCheckers.ConditionCheckContext(p);
            bool isFall = seasonChecker.Check(context);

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
        /// <summary>
        /// 检查当前状态，判断是否应该触发心情
        /// </summary>
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || !p.Spawned || p.MapHeld == null)
            {
                return ThoughtState.Inactive;
            }

            // 创建季节检测器（冬天）
            var seasonChecker = new QING_Traits.ConditionCheckers.PawnSeasonChecker
            {
                RequiredSeason = Season.Winter
            };

            // 执行检测
            var context = new QING_Traits.ConditionCheckers.ConditionCheckContext(p);
            bool isWinter = seasonChecker.Check(context);

            if (isWinter)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            return ThoughtState.Inactive;
        }
    }
}