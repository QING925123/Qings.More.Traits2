using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    [HarmonyPatch(typeof(GenRecipe), nameof(GenRecipe.MakeRecipeProducts))]
    [QingPatchOwner("Trait")]
    internal static class Patch_GenRecipe_MakeRecipeProducts
    {
        [HarmonyPostfix]
        public static void Postfix(
            IEnumerable<Thing> __result,
            RecipeDef recipeDef,
            Pawn worker,
            List<Thing> ingredients,
            Thing dominantIngredient,
            IBillGiver billGiver,
            Precept_ThingStyle precept,
            ThingStyleDef style,
            int? overrideGraphicIndex)
        {
            // 抑制未使用参数警告 —— Harmony补丁需匹配原方法完整签名
            _ = __result;
            _ = ingredients;
            _ = dominantIngredient;
            _ = precept;
            _ = style;
            _ = overrideGraphicIndex;

            try
            {
                if (worker?.Spawned != true)
                    return;

                if (recipeDef?.IsSurgery != true)
                    return;

                // 使用模式匹配转换 IBillGiver 为 Pawn
                if (billGiver is not Pawn patient)
                    return;

                TraitDef surgeryFearTrait = DefDatabase<TraitDef>.GetNamed("QING_SSKJ", false);
                if (surgeryFearTrait == null)
                    return;

                foreach (Pawn pawn in PawnsFinder.AllMaps_SpawnedPawnsInFaction(Faction.OfPlayer))
                {
                    if (pawn.story?.traits?.HasTrait(surgeryFearTrait) == true)
                    {
                        if (pawn == patient)
                        {
                            Thought_Memory memory = ThoughtMaker.MakeThought(ThoughtDef.Named("QING_SSKJ_SurgerySelf")) as Thought_Memory;
                            pawn.needs?.mood?.thoughts?.memories?.TryGainMemory(memory);
                        }
                        else if (pawn != worker && pawn.Map == patient.Map)
                        {
                            Thought_Memory memory = ThoughtMaker.MakeThought(ThoughtDef.Named("QING_SSKJ_SurgeryOther")) as Thought_Memory;
                            pawn.needs?.mood?.thoughts?.memories?.TryGainMemory(memory);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"手术恐惧特性错误: {ex}");
            }
        }
    }
}
