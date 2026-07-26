using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn明暗检测器
    /// 检测Pawn当前位置的光照强度（黑暗/明亮环境）
    /// 对应 HediffApplicationConfig.requireDarkness 条件
    /// 
    /// 支持通过CheckerParameters配置参数：
    /// - requireDarkness: 是否检测黑暗环境（true=检测黑暗，false=检测明亮，默认true）
    /// - darknessThreshold: 黑暗阈值（默认0.3，光照低于此值视为黑暗）
    /// </summary>
    public class PawnLightChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 静态构造函数：自动注册检测器到注册中心
        /// </summary>
        static PawnLightChecker()
        {
            ConditionCheckerRegistry.Register(new PawnLightChecker());
        }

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

        /// <summary>
        /// 禁用冷却机制：明暗变化需要实时响应，桥接方法已有60/180tick间隔控制
        /// </summary>
        public override int CooldownTicks => 0;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.Map == null)
                return false;

            // 从上下文参数中读取配置（支持XML配置）
            ReadParameters(context);

            float glow = context.Pawn.Map.glowGrid.GroundGlowAt(context.Pawn.Position);
            bool isDark = glow < DarknessThreshold;

            if (RequireDarkness)
            {
                if (isDark)
                {
                    context.ResultDetail = $"光照强度: {glow:F2} (黑暗环境, 阈值: {DarknessThreshold:F2})";
                    return true;
                }
                context.ResultDetail = $"光照强度: {glow:F2} (明亮环境, 阈值: {DarknessThreshold:F2})";
                return false;
            }
            else
            {
                if (!isDark)
                {
                    context.ResultDetail = $"光照强度: {glow:F2} (明亮环境, 阈值: {DarknessThreshold:F2})";
                    return true;
                }
                context.ResultDetail = $"光照强度: {glow:F2} (黑暗环境, 阈值: {DarknessThreshold:F2})";
                return false;
            }
        }

        /// <summary>
        /// 从上下文参数中读取配置
        /// 支持 requireDarkness 和 darknessThreshold 参数
        /// </summary>
        private void ReadParameters(ConditionCheckContext context)
        {
            if (context == null)
                return;

            // 读取 requireDarkness 参数
            string requireDarknessStr = context.GetExtraData<string>("requireDarkness");
            if (!string.IsNullOrEmpty(requireDarknessStr))
            {
                if (bool.TryParse(requireDarknessStr, out bool parsedValue))
                {
                    RequireDarkness = parsedValue;
                }
            }

            // 读取 darknessThreshold 参数
            string thresholdStr = context.GetExtraData<string>("darknessThreshold");
            if (!string.IsNullOrEmpty(thresholdStr))
            {
                if (float.TryParse(thresholdStr, out float parsedThreshold))
                {
                    DarknessThreshold = parsedThreshold;
                }
            }
        }
    }
}
