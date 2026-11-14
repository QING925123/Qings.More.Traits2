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

    [HarmonyPatch(typeof(Pawn_HealthTracker), "AddHediff",
    [
        typeof(Hediff),
        typeof(BodyPartRecord),
        typeof(DamageInfo?),
        typeof(DamageWorker.DamageResult)
    ])
    ]
    [QingPatchOwner("Trait")]
    public static class Patch_Pawn_HealthTracker_AddHediff
    {
        [HarmonyPrefix]
        private static bool Prefix(Pawn ___pawn, ref Hediff hediff)
        {
            // 检查是否是酒精相关的健康状态
            if ((hediff.def == HediffDefOf.AlcoholHigh || hediff.def == HediffDefOf.Hangover) &&
                ___pawn.story?.traits?.HasTrait(DefDatabase<TraitDef>.GetNamed("QING_LT", false)) == true)
            {
                // 阻止添加醉酒和宿醉状态
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(Hediff_Alcohol), "HangoverSusceptible")]
    [QingPatchOwner("Trait")]
    public static class Patch_Hediff_Alcohol_HangoverSusceptible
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
