using RimWorld;
using Verse;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{
    // 四个季节心情共用一个线程内空闲槽。借出时清空，嵌套检查不会改写外层上下文。
    internal static class SeasonThoughtCheck
    {
        [System.ThreadStatic]
        private static ConditionCheckContext? spare;

        internal static ThoughtState Evaluate(Pawn pawn, PawnSeasonChecker checker)
        {
            if (pawn == null || !pawn.Spawned || pawn.MapHeld == null)
                return ThoughtState.Inactive;

            var context = spare ?? new ConditionCheckContext();
            spare = null;
            try
            {
                context.Pawn = pawn;
                context.CurrentTick = GenTicks.TicksGame;
                return checker.Check(context) ? ThoughtState.ActiveAtStage(0) : ThoughtState.Inactive;
            }
            finally
            {
                // Pawn 的 setter 只重置惰性解析标志，先释放可能保留的地图和房间。
                context.Room = null;
                context.Map = null;
                context.Pawn = null;
                context.Instigator = null;
                context.DamageInfo = null;
                context.Source = null;
                context.ExtraData = null;
                context.ResultDetail = null;
                context.IsConditionMet = false;
                context.IncludeDetail = true;
                context.CurrentTick = 0;
                spare = context;
            }
        }
    }

    /// <summary>
    /// 心情Worker：检测春天并产生相应的心情效果
    /// </summary>
    public class ThoughtWorker_SpringSensitive : ThoughtWorker
    {
        private static readonly PawnSeasonChecker seasonChecker = new() { RequiredSeason = Season.Spring };

        /// <summary>
        /// 检查当前状态，判断是否应该触发心情
        /// </summary>
        protected override ThoughtState CurrentStateInternal(Pawn p) => SeasonThoughtCheck.Evaluate(p, seasonChecker);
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
        protected override ThoughtState CurrentStateInternal(Pawn p) => SeasonThoughtCheck.Evaluate(p, seasonChecker);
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
        protected override ThoughtState CurrentStateInternal(Pawn p) => SeasonThoughtCheck.Evaluate(p, seasonChecker);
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
        protected override ThoughtState CurrentStateInternal(Pawn p) => SeasonThoughtCheck.Evaluate(p, seasonChecker);
    }
}
