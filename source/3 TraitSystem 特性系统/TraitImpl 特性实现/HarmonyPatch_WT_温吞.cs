using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// 温吞特性补丁 - 别人对温吞角色的看法不会为负
    /// 增强null安全检查以兼容RomanceOnTheRim等mod
    /// </summary>
    [HarmonyPatch(typeof(Pawn_RelationsTracker))]
    [HarmonyPatch("OpinionOf")]
    [QingPatchOwner("Trait")]
    internal static class HarmonyPatch_QING_WT_Opinion
    {
        [HarmonyPrefix]
        public static bool OpinionOf_Prefix(
            Pawn_RelationsTracker __instance,
            Pawn other)
        {
            if (__instance == null || other == null) return false;
            return true;
        }

        [HarmonyPostfix]
        public static void OpinionOf_Postfix(
            Pawn other,
            ref int __result)
        {
            try
            {
                if (other?.story?.traits == null) return;

                var wtTraitDef = DefDatabase<TraitDef>.GetNamed("QING_WT", false);
                if (wtTraitDef == null) return;

                if (other.story.traits.HasTrait(wtTraitDef))
                {
                    if (__result < 0) __result = 0;
                }
            }
            catch (System.Exception ex)
            {
                LogUtil.ErrorOnce(ex);
            }
        }
    }
}