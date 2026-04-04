using Verse;
using RimWorld;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn时段检测器
    /// 检测当前是否为白天或夜晚
    /// 对应 HediffComp_QING_PeriodicEvent 的 requireDaytime/requireNighttime 条件
    /// </summary>
    public class PawnTimeOfDayChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 检测模式
        /// </summary>
        public enum TimeOfDayMode
        {
            /// <summary>
            /// 检测是否为白天
            /// </summary>
            Daytime,

            /// <summary>
            /// 检测是否为夜晚
            /// </summary>
            Nighttime
        }

        /// <summary>
        /// 检测模式
        /// </summary>
        public TimeOfDayMode Mode { get; set; } = TimeOfDayMode.Daytime;

        /// <summary>
        /// 白天开始时间（百分比，0-1）
        /// 默认0.25（早上6点）
        /// </summary>
        public float DaytimeStartPercent { get; set; } = 0.25f;

        /// <summary>
        /// 白天结束时间（百分比，0-1）
        /// 默认0.75（下午6点）
        /// </summary>
        public float DaytimeEndPercent { get; set; } = 0.75f;

        public override string CheckerId => "PawnTimeOfDay";

        public override string Label => "时段检测";

        public override string Description => "检测当前是否为白天或夜晚";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.Map == null)
                return false;

            float dayPercent = GenLocalDate.DayPercent(context.Pawn.Map);
            bool isDaytime = dayPercent >= DaytimeStartPercent && dayPercent <= DaytimeEndPercent;

            switch (Mode)
            {
                case TimeOfDayMode.Daytime:
                    if (isDaytime)
                    {
                        context.ResultDetail = $"当前为白天 (时间百分比: {dayPercent:P0})";
                        return true;
                    }
                    return false;

                case TimeOfDayMode.Nighttime:
                    if (!isDaytime)
                    {
                        context.ResultDetail = $"当前为夜晚 (时间百分比: {dayPercent:P0})";
                        return true;
                    }
                    return false;

                default:
                    return false;
            }
        }
    }
}
