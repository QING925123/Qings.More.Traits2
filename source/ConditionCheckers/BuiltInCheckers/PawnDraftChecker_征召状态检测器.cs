using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn征召状态检测器
    /// 检测Pawn是否处于征召状态
    /// 对应 HediffApplicationConfig.onlyWhenDrafted 条件
    /// </summary>
    public class PawnDraftChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 是否检测征召状态（true = 检测已征召，false = 检测未征召）
        /// </summary>
        public bool RequireDrafted { get; set; } = true;

        public override string CheckerId => "PawnDraft";

        public override string GetCacheKey()
        {
            return $"PawnDraft_{RequireDrafted}";
        }

        public override string Label => "征召状态检测";

        public override string Description => "检测Pawn是否处于征召状态";

        public override CheckFrequency Frequency => CheckFrequency.EventDriven;

        /// <summary>
        /// 禁用冷却机制：征召状态变化需要立即响应，事件驱动架构已保证触发时机
        /// </summary>
        public override int CooldownTicks => 0;

        public override bool OnlyColonists => true;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn == null)
                return false;

            bool isDrafted = context.Pawn.Drafted;

            if (RequireDrafted)
            {
                if (isDrafted)
                {
                    context.ResultDetail = "Pawn处于征召状态";
                    return true;
                }
                return false;
            }
            else
            {
                if (!isDrafted)
                {
                    context.ResultDetail = "Pawn未处于征召状态";
                    return true;
                }
                return false;
            }
        }
    }
}
