using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn温度检测器
    /// 检测Pawn是否在舒适温度范围内
    /// </summary>
    public class PawnTemperatureChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 是否检测温度不适
        /// </summary>
        public bool CheckUncomfortable { get; set; } = true;

        /// <summary>
        /// 是否检测过热
        /// </summary>
        public bool CheckTooHot { get; set; } = false;

        /// <summary>
        /// 是否检测过冷
        /// </summary>
        public bool CheckTooCold { get; set; } = false;

        public override string CheckerId => "PawnTemperature";

        public override string Label => "温度检测";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn == null || context.Pawn.Map == null)
                return false;

            // 获取Pawn当前位置的温度
            float temperature = context.Pawn.AmbientTemperature;

            // 获取舒适温度范围
            FloatRange comfortableRange = context.Pawn.ComfortableTemperatureRange();

            bool isTooHot = temperature > comfortableRange.max;
            bool isTooCold = temperature < comfortableRange.min;
            bool isUncomfortable = isTooHot || isTooCold;

            if (CheckUncomfortable && isUncomfortable)
            {
                string reason = isTooHot ? "过热" : "过冷";
                context.ResultDetail = $"温度: {temperature:F1}°C, 舒适范围: {comfortableRange.min:F1}~{comfortableRange.max:F1}°C ({reason})";
                return true;
            }

            if (CheckTooHot && isTooHot)
            {
                context.ResultDetail = $"温度: {temperature:F1}°C, 舒适上限: {comfortableRange.max:F1}°C (过热)";
                return true;
            }

            if (CheckTooCold && isTooCold)
            {
                context.ResultDetail = $"温度: {temperature:F1}°C, 舒适下限: {comfortableRange.min:F1}°C (过冷)";
                return true;
            }

            return false;
        }
    }
}
