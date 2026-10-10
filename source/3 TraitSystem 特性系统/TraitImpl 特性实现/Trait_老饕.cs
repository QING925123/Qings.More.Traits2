using System;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    [HarmonyPatch(typeof(Thing), "Ingested")]
    [QingPatchOwner("Trait")]
    public static class Patch_Thing_Ingested
    {
        [HarmonyPostfix]
        public static void Postfix(Thing __instance, Pawn ingester)
        {
            // 检查是否是老饕特性持有者
            if (ingester.story?.traits?.HasTrait(DefDatabase<TraitDef>.GetNamed("QING_LT", false)) == true)
            {
                // 检查是否是酒精饮料（通过检查defName）
                string defName = __instance.def.defName.ToLower();
                bool isAlcohol = defName.Contains("beer") || defName.Contains("wine") ||
                                 defName.Contains("alcohol") || defName.Contains("whiskey") ||
                                 defName.Contains("rum") || defName.Contains("vodka");

                if (isAlcohol)
                {
                    // 给予"品味美酒"心情效果
                    ThoughtDef thoughtDef = DefDatabase<ThoughtDef>.GetNamed("QING_LT_TastingWine", false);
                    if (thoughtDef != null)
                    {
                        ingester.needs.mood.thoughts.memories.TryGainMemory(thoughtDef, null, null);
                    }
                }
            }
        }
    }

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
