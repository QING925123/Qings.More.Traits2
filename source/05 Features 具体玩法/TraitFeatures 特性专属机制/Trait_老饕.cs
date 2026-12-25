using System;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    // 注意：「老饕喝到酒精饮料加品味美酒心情」的 Thing.Ingested postfix
    // 已于 2026-11 合并到 Patch_特性食物心情.cs（同名目标方法 + 同补丁类型，避免重复挂钩），
    // 本处只保留与醉酒/宿醉相关的两个补丁。

    // ── 2026-11 迁移说明 ─────────────────────────────────────────────
    // 本补丁原先是直接 Harmony 挂钩 Pawn_HealthTracker.AddHediff 的 Prefix，
    // 现已改为订阅 Qing_EventSystem.OnHediffAdding 事件总线。
    // 同一原版方法全仓只保留唯一 Prefix 入口：
    //   PatchManager_Event_事件管理.cs 的 EventSystemPatches.Pawn_HealthTracker_AddHediff_Prefix。
    // 迁移收益：
    //   · 总线对每个订阅者单独 try/catch，本功能异常不会连带其他订阅者；
    //   · 新增同类「拦截某种 hediff」的需求请订阅事件，不要再加 Harmony 补丁。
    // ─────────────────────────────────────────────────────────────────
    [StaticConstructorOnStartup]
    public static class Trait_OldGlutton_HediffImmunity
    {
        /// <summary>本功能的特性定义（QING_LT「老饕」）</summary>
        private static readonly TraitDef OldGluttonDef;

        static Trait_OldGlutton_HediffImmunity()
        {
            OldGluttonDef = DefDatabase<TraitDef>.GetNamedSilentFail("QING_LT");
            Qing_PatchManager.Qing_EventSystem.OnHediffAdding += OnHediffAdding;
        }

        private static bool? OnHediffAdding(Pawn pawn, Hediff hediff, BodyPartRecord part, DamageInfo? dinfo)
        {
            // 最廉价的过滤放最前面：本次添加的不是酒精相关状态，一律不表态
            HediffDef def = hediff?.def;
            if (def == null || OldGluttonDef == null)
            {
                return null;
            }

            if (def != HediffDefOf.AlcoholHigh && def != HediffDefOf.Hangover)
            {
                return null;
            }

            try
            {
                if (pawn?.story?.traits == null)
                {
                    return null;
                }

                if (!pawn.story.traits.HasTrait(OldGluttonDef))
                {
                    return null;
                }

                // 阻止添加醉酒和宿醉状态
                return false;
            }
            catch (Exception ex)
            {
                // 能走到这里说明「本次添加的确实是酒精相关状态」，判定失败时按保守策略拦截：
                // 老饕本就该免疫，宁可错拦也不让免疫静默失效。
                LogUtil.Error($"老饕酒精免疫判定异常，已按保守策略拦截本次 {def.defName}: {ex}");
                return false;
            }
        }
    }

    [HarmonyPatch(typeof(Hediff_Alcohol), "HangoverSusceptible")]
    [QingPatchOwner("Trait")]
    internal static class Patch_Hediff_Alcohol_HangoverSusceptible
    {
        [HarmonyPostfix]
        public static void Postfix(Hediff_Alcohol __instance, ref bool __result)
        {
            if (__instance.pawn.story?.traits?.HasTrait(DefDatabase<TraitDef>.GetNamed("QING_LT", false)) == true)
            {
                __result = false;
            }
        }
    }
}
