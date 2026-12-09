using System;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 酸蚀效果工具类
    /// 提供静态方法来施加酸蚀效果
    /// </summary>
    internal static class AcidErosionUtility
    {
        /// <summary>
        /// 对目标施加酸蚀效果
        /// 创建酸蚀状态并初始化相关参数
        /// </summary>
        /// <param name="pawn">目标单位</param>
        /// <param name="instigator">伤害发起者</param>
        public static void ApplyEffect(Pawn pawn, Pawn instigator)
        {
            if (pawn == null || pawn.Dead || !pawn.Spawned)
            {
                return;
            }
            HediffDef qING_AcidErosion = QING_TraitsDefOf.QING_AcidErosion;
            if (qING_AcidErosion == null)
            {
                return;
            }
            Hediff hediff = HediffMaker.MakeHediff(qING_AcidErosion, pawn, null);
            hediff.Severity = 0f;
            if (hediff == null)
            {
                return;
            }
            pawn.health.AddHediff(hediff, null, null, null);
            HediffCompProperties_AcidErosion hediffCompProperties_AcidErosion = qING_AcidErosion.CompProps<HediffCompProperties_AcidErosion>();
            AcidErosionUtility.ApplyVanillaBurn(pawn, hediffCompProperties_AcidErosion.vanillaSeverityPerAttack);
            HediffComp_AcidErosion hediffComp_AcidErosion = hediff.TryGetComp<HediffComp_AcidErosion>();
            if (hediffComp_AcidErosion != null)
            {
                hediffComp_AcidErosion.severityPerSecond = hediffCompProperties_AcidErosion.severityPerSecond;
                hediffComp_AcidErosion.damageInstigator = instigator;
            }
        }

        /// <summary>
        /// 施加原版烧伤效果
        /// 叠加原版的烧伤状态，提供额外的伤害
        /// </summary>
        /// <param name="pawn">目标单位</param>
        /// <param name="severity">烧伤严重程度</param>
        private static void ApplyVanillaBurn(Pawn pawn, float severity)
        {
            HediffDef burnDef = DefDatabase<HediffDef>.GetNamed("Burn");
            if (burnDef != null)
            {
                Hediff firstHediffOfDef = pawn.health.hediffSet.GetFirstHediffOfDef(burnDef, false);
                if (firstHediffOfDef != null)
                {
                    firstHediffOfDef.Severity += severity;
                }
                else
                {
                    Hediff hediff = HediffMaker.MakeHediff(burnDef, pawn, null);
                    if (hediff != null)
                    {
                        hediff.Severity = severity;
                        pawn.health.AddHediff(hediff, null, null, null);
                    }
                }
            }
        }
    }
}
