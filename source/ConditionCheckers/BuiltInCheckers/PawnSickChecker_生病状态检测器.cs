using System.Collections.Generic;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn生病状态检测器
    /// 检测Pawn是否处于生病状态（拥有负面健康状态）
    /// 对应 HediffApplicationConfig.onlyWhenSick 条件
    /// </summary>
    public class PawnSickChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 是否检测生病状态
        /// true = 检测是否生病
        /// false = 检测是否健康（没有负面健康状态）
        /// </summary>
        public bool RequireSick { get; set; } = true;

        /// <summary>
        /// 最小严重度阈值
        /// 只有严重度超过此值的负面状态才算作"生病"
        /// </summary>
        public float MinSeverity { get; set; } = 0f;

        public override string CheckerId => "PawnSick";

        public override string Label => "生病状态检测";

        public override string Description => "检测Pawn是否处于生病状态（拥有负面健康状态）";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.health?.hediffSet == null)
                return false;

            List<string> sickHediffs = new List<string>();

            foreach (var hediff in context.Pawn.health.hediffSet.hediffs)
            {
                if (hediff.def.isBad && hediff.Severity > MinSeverity)
                {
                    sickHediffs.Add(hediff.def.label);

                    if (RequireSick)
                    {
                        context.ResultDetail = $"Pawn生病中: {hediff.def.label} (严重度: {hediff.Severity:F2})";
                        return true;
                    }
                }
            }

            if (!RequireSick)
            {
                if (sickHediffs.Count == 0)
                {
                    context.ResultDetail = "Pawn健康状态良好";
                    return true;
                }
                return false;
            }

            return false;
        }
    }
}
