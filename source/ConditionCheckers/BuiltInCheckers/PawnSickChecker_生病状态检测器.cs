using System.Collections.Generic;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn生病状态检测器
    /// 检测Pawn是否处于生病状态（拥有会引发生病想法的疾病类健康状态）
    /// 对应 HediffApplicationConfig.onlyWhenSick 条件
    /// 
    /// ✅ 优化说明：
    /// 原实现使用 hediff.def.isBad 判断，范围过宽（包括伤口、缺肢、毒素等）
    /// 现改用 makesSickThought 判断，与 RimWorld 原版 ThoughtWorker_Sick 保持一致
    /// 只有真正的疾病（流感、瘟疫、感染等）才会被判定为"生病"
    /// </summary>
    public class PawnSickChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 是否检测生病状态
        /// true = 检测是否生病
        /// false = 检测是否健康（没有疾病类健康状态）
        /// </summary>
        public bool RequireSick { get; set; } = true;

        /// <summary>
        /// 最小严重度阈值
        /// 只有严重度超过此值的疾病才算作"生病"
        /// 设为0时直接使用 AnyHediffMakesSickThought 缓存属性，性能最优
        /// </summary>
        public float MinSeverity { get; set; } = 0f;

        public override string CheckerId => "PawnSick";

        public override string Label => "生病状态检测";

        public override string Description => "检测Pawn是否处于生病状态（拥有疾病类健康状态）";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        /// <summary>
        /// 禁用冷却机制：生病状态变化需要实时响应，桥接方法已有60/180tick间隔控制
        /// </summary>
        public override int CooldownTicks => 0;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.health?.hediffSet == null)
                return false;

            // 快速路径：没有最小严重度要求时，直接使用原版缓存属性
            // 这是 RimWorld 内部维护的优化属性，与 ThoughtWorker_Sick 使用相同的判断标准
            if (MinSeverity <= 0f)
            {
                bool isSick = context.Pawn.health.hediffSet.AnyHediffMakesSickThought;

                if (RequireSick)
                {
                    if (isSick)
                    {
                        context.ResultDetail = "Pawn生病中";
                        return true;
                    }
                    return false;
                }
                else
                {
                    if (!isSick)
                    {
                        context.ResultDetail = "Pawn健康状态良好";
                        return true;
                    }
                    return false;
                }
            }

            // 带严重度阈值的慢路径：需要遍历检查每个疾病的严重度
            List<string> sickHediffs = [];

            foreach (var hediff in context.Pawn.health.hediffSet.hediffs)
            {
                // 使用 makesSickThought 判断，只算真正的疾病
                // 排除伤口、缺肢、毒素、成瘾等非疾病类负面状态
                if (hediff.def.makesSickThought && hediff.Severity > MinSeverity)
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
