using System;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// Harmony补丁：为嗜读者特性实现读书获得点数翻倍
    /// </summary>
    [HarmonyPatch(typeof(BookUtility), nameof(BookUtility.GetReadingBonus))]
    [QingPatchOwner("Trait")]
    internal static class 嗜读者读书奖励补丁
    {
        /// <summary>
        /// 后置补丁：修改读书获得的奖励点数
        /// </summary>
        [HarmonyPostfix]
        private static void GetReadingBonus_Postfix(Thing thing, ref float __result)
        {
            if (thing is Pawn pawn && pawn.story != null && pawn.story.traits != null)
            {
                bool hasSDZ = false;
                foreach (Trait trait in pawn.story.traits.allTraits)
                {
                    if (trait is { Suppressed: false } && trait.def == QING_TraitsDefOf.QING_SDZ)
                    {
                        hasSDZ = true;
                        break;
                    }
                }

                if (hasSDZ)
                {
                    __result *= 2f;
                }
            }
        }
    }
}
