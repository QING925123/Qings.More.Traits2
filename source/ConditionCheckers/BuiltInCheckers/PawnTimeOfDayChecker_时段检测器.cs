using Verse;
using RimWorld;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn时段检测器
    /// 检测当前是否处于配置的时段内
    /// 纯属性驱动：调用方直接设置属性后调用Check()
    ///
    /// 使用方式：
    /// 1. 默认白天/夜晚检测（06:00-18:00为白天）：
    ///    checker.Mode = TimeOfDayMode.Daytime;  // 或 Nighttime
    ///    checker.Check(context);
    /// 2. 自定义时段检测（如23:00-05:00）：
    ///    checker.UseCustomHours = true;
    ///    checker.DaytimeStartPercent = 23f / 24f;
    ///    checker.DaytimeEndPercent = 5f / 24f;
    ///    checker.Check(context);
    /// </summary>
    public class PawnTimeOfDayChecker : ConditionCheckerBase
    {

        /// <summary>
        /// 检测模式
        /// </summary>
        public enum TimeOfDayMode
        {
            /// <summary>
            /// 检测是否为白天（默认06:00-18:00）
            /// </summary>
            Daytime,

            /// <summary>
            /// 检测是否为夜晚（默认18:00-06:00）
            /// </summary>
            Nighttime
        }

        /// <summary>
        /// 检测模式（仅UseCustomHours=false时生效）
        /// </summary>
        public TimeOfDayMode Mode { get; set; } = TimeOfDayMode.Daytime;

        /// <summary>
        /// 时段开始时间（百分比，0-1）
        /// 默认0.25（早上6点）
        /// </summary>
        public float DaytimeStartPercent { get; set; } = 0.25f;

        /// <summary>
        /// 时段结束时间（百分比，0-1）
        /// 默认0.75（下午6点）
        /// </summary>
        public float DaytimeEndPercent { get; set; } = 0.75f;

        /// <summary>
        /// 是否使用自定义时段
        /// 设为true后，Mode将被忽略，直接使用DaytimeStartPercent/DaytimeEndPercent定义激活时段
        /// </summary>
        public bool UseCustomHours { get; set; } = false;

        public override string CheckerId => "PawnTimeOfDay";

        public override string Label => "时段检测";

        public override string Description => "检测当前是否处于配置的时段内";

        public override CheckFrequency Frequency => CheckFrequency.EventDriven;

        public override int CooldownTicks => 0;

        /// <summary>
        /// 执行时段检测
        /// 支持默认白天/夜晚模式和自定义时段模式
        /// 支持跨午夜时段（如23:00-05:00）
        /// 
        /// 性能优化：
        /// - 移除字符串格式化（仅在调试日志中按需生成）
        /// - 优先使用TimeOfDayEventBridge传入的缓存数据（如果可用）
        /// - 简化判断逻辑，减少分支
        /// </summary>
        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.Map == null)
                return false;

            // 尝试从上下文获取预计算的DayPercent（由TimeOfDayEventBridge提供）
            float dayPercent;
            if (context.ExtraData.TryGetValue("TimeOfDay_DayPercent", out object cachedPercentObj) && cachedPercentObj is float cachedFloat)
            {
                dayPercent = cachedFloat;
            }
            else
            {
                // 回退到自行计算（兼容非事件驱动的调用场景）
                dayPercent = GenLocalDate.DayPercent(context.Pawn.Map);
            }

            if (UseCustomHours)
            {
                // 自定义时段模式：直接判断是否在配置时段内
                return IsInPeriod(dayPercent, DaytimeStartPercent, DaytimeEndPercent);
            }
            else
            {
                // 默认时段模式(06:00-18:00为白天)：根据Mode判断
                bool isDaytime = IsInPeriod(dayPercent, 0.25f, 0.75f);

                return Mode switch
                {
                    TimeOfDayMode.Daytime => isDaytime,
                    TimeOfDayMode.Nighttime => !isDaytime,
                    _ => false,
                };
            }
        }

        /// <summary>
        /// 判断给定时间是否在指定时段内
        /// 支持跨午夜时段（startPercent > endPercent）
        /// </summary>
        /// <param name="dayPercent">当前时间百分比</param>
        /// <param name="startPercent">时段开始百分比</param>
        /// <param name="endPercent">时段结束百分比</param>
        private static bool IsInPeriod(float dayPercent, float startPercent, float endPercent)
        {
            if (startPercent > endPercent)
            {
                // 跨午夜时段（如23:00-05:00 → 0.958-0.208）
                return dayPercent >= startPercent || dayPercent <= endPercent;
            }
            else
            {
                // 正常时段（如06:00-18:00 → 0.25-0.75）
                return dayPercent >= startPercent && dayPercent <= endPercent;
            }
        }

        /// <summary>
        /// 将百分比格式化为可读时间字符串（如 0.25 → "06:00"）
        /// </summary>
        private static string FormatDayPercent(float percent)
        {
            int totalMinutes = (int)(percent * 24f * 60f + 0.5f);
            int hours = (totalMinutes / 60) % 24;
            int minutes = totalMinutes % 60;
            return $"{hours:D2}:{minutes:D2}";
        }
    }
}
