using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.EventSystem;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    public static class Patch_职位晋升钩子
    {
        [HarmonyPatch(typeof(Pawn_RoyaltyTracker), "OnPostTitleChanged")]
        [QingPatchOwner("Event")]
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
                    // ---- 首次获得骑士爵位：触发特性获得事件（QING.Event.KnightTitle）----
                    // 判定：此前无爵位（或为更低爵位），新爵位恰好是骑士（Knight）。
                    // 事件的概率/冷却/每人一次/奖励/文案均由 XML 的 QING_EventDef 控制。
                    if (newTitle != null && newTitle.defName == "Knight" &&
                        (prevTitle == null || prevTitle.seniority < newTitle.seniority))
                    {
                        Qing_EventTriggerCenter.TryTrigger(__instance.pawn, "QING.Event.KnightTitle");
                    }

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