using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn位置检测器
    /// 检测Pawn是否在室内或室外
    /// 对应 HediffComp_QING_PeriodicEffect 的 requireOutdoor/requireIndoor 条件
    /// </summary>
    public class PawnLocationChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 检测模式
        /// </summary>
        public enum LocationCheckMode
        {
            /// <summary>
            /// 检测是否在室外
            /// </summary>
            Outdoor,

            /// <summary>
            /// 检测是否在室内
            /// </summary>
            Indoor
        }

        /// <summary>
        /// 检测模式
        /// </summary>
        public LocationCheckMode Mode { get; set; } = LocationCheckMode.Outdoor;

        public override string CheckerId => "PawnLocation";

        public override string Label => "位置检测";

        public override string Description => "检测Pawn是否在室内或室外";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.Map == null)
                return false;

            bool isOutdoor = !context.Pawn.Position.Roofed(context.Pawn.Map);

            switch (Mode)
            {
                case LocationCheckMode.Outdoor:
                    if (isOutdoor)
                    {
                        context.ResultDetail = "Pawn在室外";
                        return true;
                    }
                    return false;

                case LocationCheckMode.Indoor:
                    if (!isOutdoor)
                    {
                        context.ResultDetail = "Pawn在室内";
                        return true;
                    }
                    return false;

                default:
                    return false;
            }
        }
    }
}
