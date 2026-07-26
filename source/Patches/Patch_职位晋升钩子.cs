using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits
{
    public static class Patch_职位晋升钩子
    {
        [HarmonyPatch(typeof(Pawn_RoyaltyTracker), "OnPostTitleChanged")]
        public static class Patch_OnPostTitleChanged_Postfix
        {
            private static void Postfix(Pawn_RoyaltyTracker __instance, 
                                        Faction faction, 
                                        RoyalTitleDef prevTitle, 
                                        RoyalTitleDef newTitle)
            {
                if (!ModsConfig.RoyaltyActive)
                    return;

                if (__instance == null || __instance.pawn == null)
                    return;

                try
                {
                    QING_TraitRewardExecutor.OnTitleChanged(
                        __instance.pawn, 
                        faction, 
                        prevTitle, 
                        newTitle
                    );
                }
                catch (System.Exception ex)
                {
                    LogUtil.Error($"[QING_Traits] 职位晋升钩子异常: {ex.Message}\n{ex.StackTrace}");
                }
            }
        }
    }
}