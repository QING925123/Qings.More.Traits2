using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 翻译格式化工具类 — QING_Traits v3.0 新增
    /// 
    /// 用途：提供带翻译键的格式化辅助方法
    /// 1. 时间Tick数 → 人类可读字符串（含翻译单位）
    /// 2. 其他需要翻译+格式化的通用场景
    /// </summary>
    internal static class TranslationFormatUtility_翻译格式化工具
    {
        // ================================================================
        //  时间格式化系列：完全保留原有组件的换算逻辑，仅替换硬编码中文单位
        // ================================================================

        /// <summary>
        /// 时间格式化B版 — 匹配 HediffComp_周期赋予健康状态 的判断逻辑
        /// 基准：直接对 ticks 比较（使用 RimWorld 游戏内时间单位）：
        ///   - ticks >= 60000 → 天（1天 = 60000 tick）
        ///   - ticks >= 2500  → 小时（RimWorld 1小时 = 2500 tick，即 GenDate.TicksPerHour）
        ///   - ticks >= 60    → 秒（60 tick = 1秒）
        ///   - 否则           → Tick
        /// 【修复】原 TICKS_PER_HOUR=3600 错误（那是"现实分钟"的tick数），
        ///         导致 60000 tick（1游戏天）在递减后误显示为约17"小时"
        /// </summary>
        public static string FormatTicks_GiveHediffStyle(float ticks)
        {
            const float TICKS_PER_DAY = 60000f;
            const float TICKS_PER_HOUR = 2500f;
            const float TICKS_PER_SECOND = 60f;

            if (ticks >= TICKS_PER_DAY)
            {
                float days = ticks / TICKS_PER_DAY;
                return "QING_TimeUnit_Days".Translate(days.ToString("F1"));
            }
            else if (ticks >= TICKS_PER_HOUR)
            {
                float hours = ticks / TICKS_PER_HOUR;
                return "QING_TimeUnit_Hours".Translate(hours.ToString("F1"));
            }
            else if (ticks >= TICKS_PER_SECOND)
            {
                float seconds = ticks / TICKS_PER_SECOND;
                return "QING_TimeUnit_Seconds".Translate(seconds.ToString("F1"));
            }
            else
            {
                return "QING_TimeUnit_Ticks".Translate(ticks.ToString("F0"));
            }
        }
    }
}
