using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn殖民地财富检测器
    /// 检测殖民地的总财富值是否达到指定阈值
    /// 对应 HediffApplicationConfig.minColonyWealth 条件
    /// </summary>
    public class PawnColonyWealthChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 最小财富值阈值
        /// 殖民地财富必须大于等于此值才通过检测
        /// </summary>
        public int MinWealth { get; set; } = 0;

        /// <summary>
        /// 最大财富值阈值（-1表示不限制上限）
        /// </summary>
        public int MaxWealth { get; set; } = -1;

        public override string CheckerId => "PawnColonyWealth";

        public override string Label => "殖民地财富检测";

        public override string Description => "检测殖民地的总财富值是否达到指定阈值";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        public override bool OnlyColonists => true;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.Map == null)
                return false;

            int colonyWealth = (int)context.Pawn.Map.wealthWatcher.WealthTotal;

            if (colonyWealth < MinWealth)
            {
                context.ResultDetail = $"殖民地财富: {colonyWealth} (低于最小值: {MinWealth})";
                return false;
            }

            if (MaxWealth >= 0 && colonyWealth > MaxWealth)
            {
                context.ResultDetail = $"殖民地财富: {colonyWealth} (高于最大值: {MaxWealth})";
                return false;
            }

            context.ResultDetail = $"殖民地财富: {colonyWealth}";
            return true;
        }
    }
}
