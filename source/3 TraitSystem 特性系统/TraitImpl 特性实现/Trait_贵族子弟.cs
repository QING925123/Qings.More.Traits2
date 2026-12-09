using System;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    [HarmonyPatch(typeof(Pawn_RoyaltyTracker), "GainFavor")]
    [QingPatchOwner("Trait")]
    internal static class Patch_Pawn_RoyaltyTracker_GainFavor
    {
        [HarmonyPrefix]
        public static void Prefix(Pawn_RoyaltyTracker __instance, ref int amount)
        {
            // 检查是否是贵族子弟特性持有者
            if (__instance.pawn.story?.traits?.HasTrait(DefDatabase<TraitDef>.GetNamed("QING_GZZD", false)) == true)
            {
                // 声望加成+2
                amount += 2;
            }
        }
    }
}
