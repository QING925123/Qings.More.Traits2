using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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

    /// <summary>
    /// 模块描述：返回类型名作为英文标识（原中文描述属于死数据，已清理）
    /// </summary>
    public string ModuleDescription => GetType().Name;

        public void Patch(Harmony harmony)
        {
            // 注册特性排序补丁
            QING_Traits.TraitSortingPatch.Initialize(harmony);
        }

        public void Unpatch(Harmony harmony)
        {
            // 移除特性排序补丁。
            // 补丁实际打在原版 CharacterCardUtility.DrawCharacterCard 上（实现见 Patches 补丁集\Patch_特性排序.cs），
            // 该类型来自原版程序集，用 TypeByName 取；取不到就静默跳过，不发无谓的警告。
            Type characterCardUtilityType = AccessTools.TypeByName("CharacterCardUtility");
            MethodInfo targetMethod = characterCardUtilityType == null
                ? null
                : AccessTools.Method(characterCardUtilityType, "DrawCharacterCard");

            if (targetMethod == null)
            {
                return;
            }

            harmony.Unpatch(targetMethod, HarmonyPatchType.Postfix, harmony.Id);

            // 移除特性稳定排序补丁（打在 TraitSet.TraitsSorted getter 上）
            MethodInfo traitsSortedGetter = AccessTools.PropertyGetter(typeof(TraitSet), "TraitsSorted");
            if (traitsSortedGetter != null)
            {
                harmony.Unpatch(traitsSortedGetter, HarmonyPatchType.Postfix, harmony.Id);
            }

            // 移除新特性物理补入补丁（打在 TraitSet.GainTrait 上）
            MethodInfo gainTraitMethod = AccessTools.Method(typeof(TraitSet), "GainTrait");
            if (gainTraitMethod != null)
            {
                // 同一 ID 还挂有特性事件处理，卸载排序时只移除自己的方法。
                harmony.Unpatch(gainTraitMethod, AccessTools.Method(typeof(QING_Traits.TraitSortingPatch),
                    nameof(QING_Traits.TraitSortingPatch.GainTraitPostfix)));
            }
        }
    }
}