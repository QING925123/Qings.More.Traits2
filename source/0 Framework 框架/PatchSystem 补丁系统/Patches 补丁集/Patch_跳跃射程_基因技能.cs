using HarmonyLib;
using QING_Traits.PatchSystem;
using RimWorld;
using Verse;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 跳跃射程修正工具
    ///
    /// 原版 Verb_Jump 与 Verb_CastAbilityJump 只在 EquipmentSource != null 时读取装备的 JumpRange；
    /// 基因授予的跳跃（如 Longjump）没有装备来源，走 base.EffectiveRange 直接使用技能自带的 range。
    /// 两者都把 EffectiveRange 永久缓存在私有字段 cachedEffectiveRange 里，换装、增减特质后不会失效。
    /// 因此装备路径必须每次重新读取装备的 JumpRange（其 StatPart 会按当前持有者施加倍率/偏移）；
    /// 无装备路径则把同一对属性按 原射程 × 倍率 + 偏移 施加到技能自带的 range 上。
    /// </summary>
    internal static class JumpRangeGeneUtility
    {
        private const string FactorStatDefName = "QING_JumpRangeFactor";
        private const string OffsetStatDefName = "QING_JumpRangeOffset";

        /// <summary>
        /// 修改后射程的正数下限。原版 Verb_CastAbility.CanHitTarget 把 EffectiveRange &lt;= 0 当作
        /// 「无射程限制」，若负面修正把射程压到 0 以下直接钳到 0，反而会放开全图目标。
        /// </summary>
        private const float MinPositiveRange = 0.01f;

        /// <summary>
        /// 修正跳跃动词的射程：装备路径绕过原版永不过期的缓存，技能路径应用施法者的跳跃距离修正。
        /// 不缓存 StatDef：Def 重载后缓存引用会失效，而每次查询只是一次字典查找。
        /// </summary>
        internal static void Apply(Verb verb, ref float range)
        {
            if (verb == null) return;

            // 装备路径：原版 getter 只在 cachedEffectiveRange < 0 时计算一次，之后换装、后加特质
            // 或特性被压制都仍返回旧值。这里直接重读装备的 JumpRange；该属性上的 StatPart 已经
            // 按当前持有者算入了 QING_JumpRangeFactor / QING_JumpRangeOffset，不能再乘一次。
            Thing equipment = verb.EquipmentSource;
            if (equipment != null)
            {
                float freshRange = equipment.GetStatValue(StatDefOf.JumpRange, true, -1);
                if (float.IsNaN(freshRange) || float.IsInfinity(freshRange)) return;
                range = freshRange < MinPositiveRange ? MinPositiveRange : freshRange;
                return;
            }

            if (range <= 0f) return; // 非正射程在原版里有特殊语义，不碰

            Pawn pawn = verb.CasterPawn;
            if (pawn == null) return;

            StatDef factorDef = DefDatabase<StatDef>.GetNamedSilentFail(FactorStatDefName);
            StatDef offsetDef = DefDatabase<StatDef>.GetNamedSilentFail(OffsetStatDefName);
            if (factorDef == null || offsetDef == null) return;

            float factor = pawn.GetStatValue(factorDef, true, -1);
            float offset = pawn.GetStatValue(offsetDef, true, -1);
            if (float.IsNaN(factor) || float.IsInfinity(factor)) factor = 1f;
            if (float.IsNaN(offset) || float.IsInfinity(offset)) offset = 0f;
            if (factor == 1f && offset == 0f) return; // 无修正：保持原版射程

            float modified = range * factor + offset;
            range = modified < MinPositiveRange ? MinPositiveRange : modified;
        }
    }

    /// <summary>
    /// 装备跳跃射程补丁
    /// 装备路径由本补丁刷新原版缓存，JumpRange 上的 StatPart 负责按持有者施加倍率/偏移。
    /// </summary>
    [HarmonyPatch(typeof(Verb_Jump), nameof(Verb_Jump.EffectiveRange), MethodType.Getter)]
    [QingPatchOwner("Trait")]
    internal static class Patch_Verb_Jump_EffectiveRange
    {
        [HarmonyPostfix]
        public static void Postfix(Verb_Jump __instance, ref float __result)
        {
            JumpRangeGeneUtility.Apply(__instance, ref __result);
        }
    }

    /// <summary>
    /// 技能跳跃射程补丁
    /// 覆盖基因/异种授予的 Verb_CastAbilityJump 跳跃（原版 Longjump、LongjumpMech 等）。
    /// 射程环绘制、合法落点筛选与 AI 跳跃都读取同一个 EffectiveRange，因此只需改这一处。
    /// </summary>
    [HarmonyPatch(typeof(Verb_CastAbilityJump), nameof(Verb_CastAbilityJump.EffectiveRange), MethodType.Getter)]
    [QingPatchOwner("Trait")]
    internal static class Patch_Verb_CastAbilityJump_EffectiveRange
    {
        [HarmonyPostfix]
        public static void Postfix(Verb_CastAbilityJump __instance, ref float __result)
        {
            JumpRangeGeneUtility.Apply(__instance, ref __result);
        }
    }
}
