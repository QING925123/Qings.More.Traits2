// QING_Traits/Defs/QING_TraitsDefOf.cs
using RimWorld;
using Verse;

namespace QING_Traits
{
    // 注意：本类必须保持 public，不能跟着「默认 internal」的收缩走。
    // 原因：字段全部由 RimWorld 的 DefOf 机制在启动时反射填充（本程序集内没有任何赋值语句），
    // 一旦改为 internal，编译器就会认定「从未赋值」并对每个字段报 CS0649（实测 47 条）。
    // 这与可见性本身无关（GenTypes.AllTypesWithAttribute<DefOf>() 也能扫到 internal 类），
    // 纯粹是编译器的赋值分析看不见反射写入。原版 ThingDefOf / PawnKindDefOf 等同类也都是 public。
    [DefOf]
    public static class QING_TraitsDefOf
    {
        public static HediffDef QING_TitanStrength;
        public static HediffDef Hediff_Electronic_FatalAvoidance;
        public static TraitDef QING_HFRY;

        // 瞬步、火力封锁和鱼群盛宴
        public static HediffDef QING_SwiftStride;
        public static HediffDef QING_Winded;
        public static HediffDef QING_PinnedDown;
        public static FleckDef QING_Fleck_SpeedRing;
        public static FleckDef QING_Fleck_SpeedLine;
        public static FleckDef QING_Fleck_WarRing;
        public static FleckDef QING_Fleck_FireLaneTracer;
        public static FleckDef QING_Fleck_ShoalRipple;

        public static TraitDef QING_PCC;
        public static TraitDef QING_GYYJ;
        public static AbilityDef QING_HighPressureDrill;
        public static AbilityDef QING_BreachShockwave;
        public static HediffDef QING_HighPressureMining;
        public static TraitDef QING_CSJ;
        public static HediffDef QING_OverrangeReload;
        public static FleckDef QING_Fleck_QuakeWave;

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
        public static ThoughtDef QING_Thought_DKQH_HuiXiang;
   

        // 特性
        public static TraitDef QING_XXYW;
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
        public static TraitDef QING_LCTY; // 量体裁衣
        public static TraitDef QING_ZDZ; // 震地者
        public static TraitDef QING_YWZ; // 影武者
        public static TraitDef QING_DKQH; // 癫狂契护
        public static TraitDef QING_YJKR; // 应急扩容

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

        public static HediffDef QING_Hediff_Exploration;

        static QING_TraitsDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(QING_TraitsDefOf));
        }
    }
}
