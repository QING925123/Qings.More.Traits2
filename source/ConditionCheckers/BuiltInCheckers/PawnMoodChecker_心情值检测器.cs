using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn心情值检测器
    /// 检测Pawn的心情值是否在指定范围内
    /// 对应 HediffApplicationConfig.minMood、maxMood 条件
    /// </summary>
    public class PawnMoodChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 最小心情值（0-100范围）
        /// 心情值必须大于等于此值才通过检测
        /// 默认-1表示不限制下限
        /// </summary>
        public float MinMood { get; set; } = -1f;

        /// <summary>
        /// 最大心情值（0-100范围）
        /// 心情值必须小于等于此值才通过检测
        /// 默认101表示不限制上限
        /// </summary>
        public float MaxMood { get; set; } = 101f;

        public override string CheckerId => "PawnMood";

        public override string Label => "心情值检测";

        public override string Description => "检测Pawn的心情值是否在指定范围内";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        public override bool OnlyHumanlike => true;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.needs?.mood == null)
                return false;

            float moodLevel = context.Pawn.needs.mood.CurLevelPercentage * 100f;

            if (moodLevel < MinMood)
            {
                context.ResultDetail = $"心情值: {moodLevel:F1}% (低于最小值: {MinMood:F1}%)";
                return false;
            }

            if (moodLevel > MaxMood)
            {
                context.ResultDetail = $"心情值: {moodLevel:F1}% (高于最大值: {MaxMood:F1}%)";
                return false;
            }

            context.ResultDetail = $"心情值: {moodLevel:F1}%";
            return true;
        }
    }
}
