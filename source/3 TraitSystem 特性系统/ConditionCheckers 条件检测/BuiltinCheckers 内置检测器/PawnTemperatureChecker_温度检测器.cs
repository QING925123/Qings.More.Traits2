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
                // 原先此处有一个只赋值、从不读取的 reason 局部变量
                // （其下游唯一的消费者 context.ResultDetail 已删除），已清理
                return true;
            }

            if (CheckTooHot && isTooHot)
            {
                return true;
            }

            if (CheckTooCold && isTooCold)
            {
                return true;
            }

            return false;
        }
    }
}
