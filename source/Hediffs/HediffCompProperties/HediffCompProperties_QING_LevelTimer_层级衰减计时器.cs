using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 层级衰减计时器 —— 配置（仿原版 HediffCompProperties_Disappears 风格）
    ///
    /// 【功能】
    /// 为可堆叠层级状态（Hediff_QING_Level）提供"逐层衰减"计时：
    ///   - 每层持续 ticksPerLevel 后，自动 -1 层，并重置计时器
    ///   - 层数降到 0 时，状态按 ShouldRemove 自动移除
    ///   - 升层时默认重置计时（每层独立计时），可通过 resetTimerOnLevelUp 关闭
    ///   - 健康标签括号内显示剩余时间（showRemainingTime）
    ///
    /// 【使用方式】
    /// <li Class="QING_Traits.HediffCompProperties_QING_LevelTimer">
    ///     <ticksPerLevel>120000</ticksPerLevel>   <!-- 每层 2 天，IntRange 支持随机区间 -->
    ///     <showRemainingTime>true</showRemainingTime>
    ///     <resetTimerOnLevelUp>true</resetTimerOnLevelUp>
    /// </li>
    /// </summary>
    public class HediffCompProperties_QING_LevelTimer : HediffCompProperties
    {
        /// <summary>
        /// 每层持续时间（tick，60=1秒 2500=1小时 60000=1天）。
        /// IntRange：支持固定值（单数字）或随机区间（min~max）。
        /// </summary>
        public IntRange ticksPerLevel = new IntRange(60000, 60000);

        /// <summary>
        /// 是否在健康标签括号中显示剩余时间（默认 true）
        /// </summary>
        public bool showRemainingTime = true;

        /// <summary>
        /// 层数上升时是否重置计时器（默认 true：每层独立计时）
        /// false = 升层不重置，仅按固定时长持续衰减
        /// </summary>
        public bool resetTimerOnLevelUp = true;

        public HediffCompProperties_QING_LevelTimer()
        {
            compClass = typeof(HediffComp_QING_LevelTimer);
        }
    }
}
