using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.Stats
{
    // 技能遗忘速度倍率的StatPart类
    public class Qing_SkillForgetRateFactor : StatPart
    {
        // 应用统计修改
        public override void TransformValue(StatRequest req, ref float val)
        {
            // 检查是否是 pawn
            if (req.HasThing && req.Thing is Pawn pawn)
            {
                // 获取 pawn 的技能遗忘速度倍率属性
                float forgetRateFactor = pawn.GetStatValue(QING_TraitsDefOf.QING_SkillForgetRateFactor, true);
                // 应用倍率到基础值
                val *= forgetRateFactor;
            }
        }

        // 解释统计修改
        public override string ExplanationPart(StatRequest req)
        {
            if (req.HasThing && req.Thing is Pawn pawn)
            {
                float forgetRateFactor = pawn.GetStatValue(QING_TraitsDefOf.QING_SkillForgetRateFactor, true);
                if (forgetRateFactor != 1f)
                {
                    return "QING_SkillForgetRateFactor".Translate() + ": " + forgetRateFactor.ToStringPercent();
                }
            }
            return null;
        }
    }

    // 静态类用于注册StatPart
    [StaticConstructorOnStartup]
    internal static class Qing_SkillForgetRateFactorRegistrar
    {
        static Qing_SkillForgetRateFactorRegistrar()
        {
            // 注意：我们通过Harmony补丁来实现技能遗忘速度的修改
            // 这里不再需要注册StatPart，因为我们直接修改了技能遗忘的逻辑
        }
    }
}
