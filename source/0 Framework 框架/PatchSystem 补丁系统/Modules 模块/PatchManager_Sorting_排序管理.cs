using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits.PatchSystem.Sorting
{
    /// <summary>
    /// 排序管理模块 - 统一处理所有与排序相关的补丁
    /// 包括：特性排序等
    /// </summary>
    public class PatchManager_Sorting_排序管理 : IPatchModule
    {
        public string ModuleName => "Sorting";
        public string ModuleDescription => "处理排序相关事件，包括特性排序等";

        public void Patch(Harmony harmony)
        {
            // 注册特性排序补丁
            QING_Traits.TraitSortingPatch.Initialize(harmony);
        }

        public void Unpatch(Harmony harmony)
        {
            // 移除特性排序补丁
            harmony.Unpatch(
                AccessTools.Method(typeof(PawnGenerator), "GenerateTraits"),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
        }

        /// <summary>
        /// 补丁：特性排序
        /// </summary>
        public static class TraitSortingPatch
        {
            public static void Initialize(Harmony harmony)
            {
                harmony.Patch(
                    AccessTools.Method(typeof(PawnGenerator), "GenerateTraits"),
                    postfix: new HarmonyMethod(typeof(TraitSortingPatch), nameof(Postfix))
                );
            }

            public static void Postfix(Pawn pawn)
            {
                if (pawn == null || pawn.story == null || pawn.story.traits == null)
                {
                    return;
                }

                // 对特性进行排序
                List<global::RimWorld.Trait> traits = pawn.story.traits.allTraits;
                if (traits.Count > 1)
                {
                    // 按特性定义名称排序
                    traits.Sort((a, b) => 
                    {
                        if (a == null || b == null || a.def == null || b.def == null)
                        {
                            return 0;
                        }
                        return a.def.defName.CompareTo(b.def.defName);
                    });
                }
            }
        }
    }
}