using Verse;
using RimWorld;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn季节检测器
    /// 检测当前季节是否为指定季节
    /// 整合自 EnvironmentDetector_环境检测工具
    /// </summary>
    public class PawnSeasonChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 要求的季节
        /// </summary>
        public Season RequiredSeason { get; set; } = Season.Spring;

        /// <summary>
        /// 是否检测温暖季节（春天或夏天）
        /// </summary>
        public bool CheckWarmSeason { get; set; } = false;

        /// <summary>
        /// 是否检测寒冷季节（秋天或冬天）
        /// </summary>
        public bool CheckColdSeason { get; set; } = false;

        public override string CheckerId => "PawnSeason";

        public override string Label => "季节检测";

        public override string Description => "检测当前季节是否满足条件";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.MapHeld == null)
                return false;

            Season currentSeason = GenLocalDate.Season(context.Pawn.MapHeld.Tile);

            // 检测温暖季节
            if (CheckWarmSeason)
            {
                if (currentSeason == Season.Spring || currentSeason == Season.Summer)
                {
                    context.ResultDetail = $"当前季节: {GetSeasonLabel(currentSeason)} (温暖季节)";
                    return true;
                }
                return false;
            }

            // 检测寒冷季节
            if (CheckColdSeason)
            {
                if (currentSeason == Season.Fall || currentSeason == Season.Winter)
                {
                    context.ResultDetail = $"当前季节: {GetSeasonLabel(currentSeason)} (寒冷季节)";
                    return true;
                }
                return false;
            }

            // 检测特定季节
            if (currentSeason == RequiredSeason)
            {
                context.ResultDetail = $"当前季节: {GetSeasonLabel(currentSeason)}";
                return true;
            }

            return false;
        }

        /// <summary>
        /// 获取季节的中文名称
        /// </summary>
        private static string GetSeasonLabel(Season season)
        {
            return season switch
            {
                Season.Spring => "春天",
                Season.Summer => "夏天",
                Season.Fall => "秋天",
                Season.Winter => "冬天",
                Season.Undefined => "未知",
                _ => "未知"
            };
        }
    }
}
