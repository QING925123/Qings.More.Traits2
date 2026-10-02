using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn需求状态检测器
    /// 检测Pawn的需求等级（饥饿、休息、娱乐等）
    /// </summary>
    public class PawnNeedChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 目标需求定义
        /// </summary>
        public NeedDef TargetNeedDef { get; set; }

        /// <summary>
        /// 最小需求等级
        /// </summary>
        public float MinLevel { get; set; } = 0f;

        /// <summary>
        /// 最大需求等级
        /// </summary>
        public float MaxLevel { get; set; } = 1f;

        /// <summary>
        /// 是否检测低于最小值（饥饿、疲惫等）
        /// </summary>
        public bool CheckBelowMin { get; set; } = false;

        public override string CheckerId => "PawnNeed_" + (TargetNeedDef?.defName ?? "Unknown");

        public override string Label => $"需求检测: {TargetNeedDef?.label ?? "未知"}";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        /// <summary>
        /// 禁用冷却机制：需求值变化需要实时响应，桥接方法已有60/180tick间隔控制
        /// </summary>
        public override int CooldownTicks => 0;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (TargetNeedDef == null || context.Pawn?.needs == null)
                return false;

            Need need = context.Pawn.needs.TryGetNeed(TargetNeedDef);

            if (need == null)
                return false;

            float curLevel = need.CurLevel;

            if (CheckBelowMin)
            {
                // 检测低于最小值
                if (curLevel < MinLevel)
                {
                    context.ResultDetail = $"Need: {TargetNeedDef.label}, 当前等级: {curLevel:F2} < {MinLevel:F2}";
                    return true;
                }
                return false;
            }

            // 检测在范围内
            if (curLevel >= MinLevel && curLevel <= MaxLevel)
            {
                context.ResultDetail = $"Need: {TargetNeedDef.label}, 当前等级: {curLevel:F2}";
                return true;
            }

            return false;
        }
    }
}
