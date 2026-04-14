using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using Verse.AI;

namespace QING_Traits.PatchSystem.Crafting
{
    /// <summary>
    /// 制作管理模块 - 统一处理所有与制作相关的补丁
    /// 包括：匠师同盟制作品质提升等
    /// </summary>
    public class PatchManager_Crafting_制作管理 : IPatchModule
    {
        public string ModuleName => "Crafting";
        public string ModuleDescription => "处理制作相关事件，包括匠师同盟制作品质提升等";

        public void Patch(Harmony harmony)
        {
            // 注册匠师同盟制作品质提升补丁
            CraftsmanAlliance_CraftingQualityPatch.RegisterPatch(harmony);
        }

        public void Unpatch(Harmony harmony)
        {
            // 移除匠师同盟制作品质提升补丁
            harmony.Unpatch(
                AccessTools.Method(typeof(ThingMaker), nameof(ThingMaker.MakeThing), new Type[] { typeof(ThingDef), typeof(ThingDef) }),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
        }

        /// <summary>
        /// 补丁：匠师同盟制作品质提升
        /// </summary>
        public static class CraftsmanAlliance_CraftingQualityPatch
        {
            public static void RegisterPatch(Harmony harmony)
            {
                harmony.Patch(
                    AccessTools.Method(typeof(ThingMaker), nameof(ThingMaker.MakeThing), new Type[] { typeof(ThingDef), typeof(ThingDef) }),
                    postfix: new HarmonyMethod(typeof(CraftsmanAlliance_CraftingQualityPatch), nameof(Postfix))
                );
            }

            public static void Postfix(ref Thing __result, ThingDef def, ThingDef stuff)
            {
                _ = stuff;
                if (__result == null)
                {
                    return;
                }

                // 检查物品是否有品质组件（可制作的物品通常有品质）
                CompQuality qualityComp = __result.TryGetComp<CompQuality>();
                if (qualityComp == null)
                {
                    return;
                }

                // 检查制作过程是否有制作者（通过当前工作）
                Pawn crafter = Find.CurrentMap?.mapPawns?.FreeColonistsSpawned?.FirstOrDefault(p => p.CurJob?.def == JobDefOf.DoBill);
                if (crafter != null && crafter.story != null && crafter.story.traits != null)
                {
                    // 检查是否有匠师同盟特性
                    bool hasCraftsmanTrait = false;
                    foreach (var trait in crafter.story.traits.allTraits)
                    {
                        if (trait.def.defName == "QING_CraftsmanAlliance")
                        {
                            hasCraftsmanTrait = true;
                            break;
                        }
                    }

                    if (hasCraftsmanTrait)
                    {
                        // 提升品质
                        // 提升品质等级，最高到传奇
                        QualityCategory currentQuality = qualityComp.Quality;
                        if (currentQuality < QualityCategory.Legendary)
                        {
                            QualityCategory newQuality = currentQuality + 1;
                            qualityComp.SetQuality(newQuality, ArtGenerationContext.Outsider);
                        }
                    }
                }
            }
        }
    }
}