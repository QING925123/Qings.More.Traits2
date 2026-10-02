// QING_Traits/Defs/QING_TraitsDefOf.cs
using RimWorld;
using Verse;

namespace QING_Traits
{
    [DefOf]
    public static class QING_TraitsDefOf
    {
        // 健康状态
        public static HediffDef QING_AcidErosion;

        public static HediffDef QING_MechanistNetworkResonance;
        public static HediffDef QING_H_YLGQ_Sloth;
        public static HediffDef QING_ClearanceOrder;
        public static HediffDef QING_CraftsmanAlliance;

        // 心情
        public static ThoughtDef QING_T_YLGQ_ThreatExcitement;
        public static ThoughtDef QING_T_WarmColony;
        public static ThoughtDef QING_T_WarmHeart;
        public static ThoughtDef QING_T_QX_VsMechanitor;
        public static ThoughtDef QING_T_QX_IsMechanitor;
        public static ThoughtDef QING_T_QX_NearMechanoids;
   

        // 特性
        public static TraitDef QING_HXJL;
        public static TraitDef QING_YLGQ;
        public static TraitDef QING_RL;
        public static TraitDef QING_LP;
        public static TraitDef QING_HYBM;
        public static TraitDef QING_STJS;
        public static TraitDef QING_QDTG;
        public static TraitDef QING_HTHG;
        public static TraitDef QING_WT;
        public static TraitDef QING_CSCJ;
        public static TraitDef QING_SDZ;
        public static TraitDef QING_QXH;
        public static TraitDef QING_MXZ;
        public static TraitDef QING_SSZY;
        public static TraitDef QING_RSZY;
        public static TraitDef QING_XY;
        public static TraitDef QING_XLD;

        // 特性（社交类）
        public static TraitDef QING_BTQL; // 不通情理
        public static TraitDef QING_RXC;  // 热心肠
        public static TraitDef QING_KGMX; // 刻骨铭心

        // 特性（文化联动）
        [MayRequireIdeology]
        public static TraitDef QING_WXZ;  // 无信者
        [MayRequireIdeology]
        public static TraitDef QING_JJSX; // 激进思想

        // 食物心情
        public static ThoughtDef QING_SSZY_AteGood;
        public static ThoughtDef QING_SSZY_AteBad;
        public static ThoughtDef QING_RSZY_AteGood;
        public static ThoughtDef QING_RSZY_AteBad;

        // 自定义属性
        public static StatDef QING_RangeCriticalChance;
        public static StatDef QING_MeleeStunChance;
        public static StatDef QING_RangeDodgeChance;
        public static StatDef QING_BodyPartMaxHealthFactor;
        public static StatDef QING_SkillForgetRateFactor;
        public static StatDef QING_BreachDamageFactor;
        public static StatDef QING_EntityDamageFactor;
        public static StatDef QING_MechanoidDamageFactor; // 机械体伤害倍率
        public static StatDef QING_CarryingCapacityFactor;
        public static StatDef QING_MeleeCooldownFactor;

        static QING_TraitsDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(QING_TraitsDefOf));
        }
    }
}