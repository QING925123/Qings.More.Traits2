using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 经验池衰减 —— 配置
    ///
    /// 【功能】
    /// 让经验池随时间流失：每 <c>decayIntervalTicks</c> 流失一次，
    /// 数量由 <see cref="Hediff_QING_ExpPool.ComputeDecayPerInterval"/> 按原版遗忘曲线算出。
    ///
    /// 【为什么默认 200 tick】
    /// 与 1.7 <c>SkillRecord.IntervalTicks</c> 对齐，这样池子流失速度与「如果这段经验
    /// 真的进了技能条，技能会掉多少」在同一个量纲上，玩家不需要记两套数字。
    ///
    /// 【使用方式（XML）】
    /// <li Class="QING_Traits.HediffCompProperties_QING_ExpPoolDecay">
    ///     <decayIntervalTicks>200</decayIntervalTicks>
    /// </li>
    /// </summary>
    public class HediffCompProperties_QING_ExpPoolDecay : HediffCompProperties
    {
        /// <summary>
        /// 衰减间隔（tick，60 = 1 秒；200 对齐原版 SkillRecord.IntervalTicks）。
        /// 小于等于 0 时按 200 处理，防止 XML 手滑写 0 导致每 tick 空转。
        /// </summary>
        public int decayIntervalTicks = 200;

        public HediffCompProperties_QING_ExpPoolDecay()
        {
            compClass = typeof(HediffComp_QING_ExpPoolDecay);
        }
    }
}
