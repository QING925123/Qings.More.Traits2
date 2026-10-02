using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn健康状态检测器
    /// 检测Pawn是否拥有指定的Hediff
    /// </summary>
    public class PawnHediffChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 目标Hediff定义
        /// </summary>
        public HediffDef TargetHediffDef { get; set; }

        /// <summary>
        /// 是否检测不存在（即检测Pawn没有该Hediff）
        /// </summary>
        public bool CheckNotExists { get; set; } = false;

        /// <summary>
        /// 最小严重度（0表示不限制）
        /// </summary>
        public float MinSeverity { get; set; } = 0f;

        /// <summary>
        /// 最大严重度（-1表示不限制）
        /// </summary>
        public float MaxSeverity { get; set; } = -1f;

        public override string CheckerId => "PawnHediff_" + (TargetHediffDef?.defName ?? "Unknown");

        public override string Label => $"健康检测: {TargetHediffDef?.label ?? "未知"}";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        /// <summary>
        /// 禁用冷却机制：健康状态变化需要实时响应，桥接方法已有60/180tick间隔控制
        /// </summary>
        public override int CooldownTicks => 0;

        public override bool OnlyColonists => false;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (TargetHediffDef == null || context.Pawn?.health?.hediffSet == null)
                return false;

            Hediff hediff = context.Pawn.health.hediffSet.GetFirstHediffOfDef(TargetHediffDef);

            if (CheckNotExists)
            {
                // 检测不存在
                return hediff == null;
            }

            if (hediff == null)
                return false;

            // 检查严重度
            if (MinSeverity > 0 && hediff.Severity < MinSeverity)
                return false;

            if (MaxSeverity > 0 && hediff.Severity > MaxSeverity)
                return false;

            context.ResultDetail = $"Hediff: {TargetHediffDef.label}, 严重度: {hediff.Severity:F2}";
            return true;
        }
    }
}
