using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn明暗检测器
    /// 检测Pawn当前位置的光照强度（黑暗/明亮环境）
    /// 对应 HediffApplicationConfig.requireDarkness 条件
    /// </summary>
    public class PawnLightChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 黑暗阈值（光照低于此值视为黑暗）
        /// 默认0.3，与原版 TraitHediffRuntimeInstance 一致
        /// </summary>
        public float DarknessThreshold { get; set; } = 0.3f;

        /// <summary>
        /// 是否检测黑暗环境
        /// true = 检测是否在黑暗中
        /// false = 检测是否在明亮环境中
        /// </summary>
        public bool RequireDarkness { get; set; } = true;

        public override string CheckerId => "PawnLight";

        public override string Label => "明暗检测";

        public override string Description => "检测Pawn当前位置的光照强度";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.Map == null)
                return false;

            float glow = context.Pawn.Map.glowGrid.GroundGlowAt(context.Pawn.Position);
            bool isDark = glow < DarknessThreshold;

            if (RequireDarkness)
            {
                if (isDark)
                {
                    context.ResultDetail = $"光照强度: {glow:F2} (黑暗环境, 阈值: {DarknessThreshold:F2})";
                    return true;
                }
                return false;
            }
            else
            {
                if (!isDark)
                {
                    context.ResultDetail = $"光照强度: {glow:F2} (明亮环境, 阈值: {DarknessThreshold:F2})";
                    return true;
                }
                return false;
            }
        }
    }
}
