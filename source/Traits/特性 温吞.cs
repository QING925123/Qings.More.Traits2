using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 温吞特性补丁 - 别人对温吞角色的看法不会为负
    /// 使用传统参数名写法
    /// </summary>
    [HarmonyPatch(typeof(Pawn_RelationsTracker))]
    [HarmonyPatch("OpinionOf")]
    public static class HarmonyPatch_QING_WT_Opinion
    {
        [HarmonyPostfix]
        public static void OpinionOf_Postfix(
            Pawn_RelationsTracker __instance,
            Pawn other, // 原方法的参数名就是"other"
            ref int __result)
        {
            try
            {
                if (other?.story?.traits == null) return;

                // 安全获取特性定义
                var wtTraitDef = DefDatabase<TraitDef>.GetNamed("QING_WT", false);
                if (wtTraitDef == null) return;

                if (other.story.traits.HasTrait(wtTraitDef))
                {
                    if (__result < 0) __result = 0;


                }
            }
            catch
            {
                // 静默失败
            }
        }
    }
}