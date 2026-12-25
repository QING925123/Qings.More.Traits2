using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// 技能列表空引用防护补丁
    ///
    /// 修复问题：Pawn_AbilityTracker.abilities 列表中出现 null 元素时，
    /// 原版所有遍历方法（ExposeData / AllAbilitiesForReading / GetAbility / AbilitiesTick / GetGizmos / CharacterCardUtility）
    /// 均无 null 防御，连锁抛出 NullReferenceException，导致：
    /// - 小人突然停止行动（AbilitiesTick 每 tick 崩溃）
    /// - 角色页面空白（CharacterCardUtility 崩溃）
    /// - 无法操控（GetGizmos 崩溃）
    ///
    /// 修复策略（运行期自愈）：
    /// 1. get_AllAbilitiesForReading 前缀：清理主列表 abilities 中的 null（覆盖所有经过 getter 的读取路径）
    /// 2. get_AllAbilitiesForReading 后缀：清理合并缓存中的 null（防御 hediff/装备/服装等来源）
    /// 3. GetAbility 前缀：GetAbility(includeTemporary=false) 直接遍历 abilities 而不经过 getter，需单独清理
    /// 4. ExposeData 终结器：吞掉存档加载（PostLoadInit）阶段原版 RemoveAll 因 null 元素抛出的异常并顺手清理
    /// </summary>
    public static class Patch_技能列表空引用防护
    {
        /// <summary>
        /// 清理列表中空元素（仅当确实存在 null 时才执行 RemoveAll，避免每 tick 无谓遍历）
        /// </summary>
        private static void CleanNullElements(List<Ability> list)
        {
            if (list == null || list.Count == 0) return;

            // 快速扫描：大多数情况下列表健康，先判断再清理，避免频繁全量遍历
            bool hasNull = false;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == null)
                {
                    hasNull = true;
                    break;
                }
            }
            if (hasNull)
            {
                list.RemoveAll(a => a == null);
            }
        }

        /// <summary>
        /// 前缀：读取所有技能前清理主技能列表中的 null
        /// 覆盖：AllAbilitiesForReading 缓存合并、AbilitiesTick、GetGizmos、角色卡片等所有经过 getter 的路径
        /// </summary>
        [HarmonyPatch(typeof(Pawn_AbilityTracker), "get_AllAbilitiesForReading")]
        [QingPatchOwner("Core")]
        private static class AllAbilitiesForReading_Prefix_Patch
        {
            [HarmonyPrefix]
            private static void Prefix(Pawn_AbilityTracker __instance)
            {
                if (__instance == null) return;
                CleanNullElements(__instance.abilities);
            }
        }

        /// <summary>
        /// 后缀：清理合并缓存中的 null（防御 hediff/装备/服装/变异/爵位/思想体系等来源混入的 null）
        /// </summary>
        [HarmonyPatch(typeof(Pawn_AbilityTracker), "get_AllAbilitiesForReading")]
        [QingPatchOwner("Core")]
        private static class AllAbilitiesForReading_Postfix_Patch
        {
            [HarmonyPostfix]
            private static void Postfix(Pawn_AbilityTracker __instance, ref List<Ability> __result)
            {
                if (__instance == null) return;
                CleanNullElements(__result);
            }
        }

        /// <summary>
        /// 前缀：GetAbility(includeTemporary=false) 会直接遍历 abilities 列表而不经过 getter，需单独清理
        /// </summary>
        [HarmonyPatch(typeof(Pawn_AbilityTracker), "GetAbility")]
        [QingPatchOwner("Core")]
        private static class GetAbility_Prefix_Patch
        {
            [HarmonyPrefix]
            private static void Prefix(Pawn_AbilityTracker __instance)
            {
                if (__instance == null) return;
                CleanNullElements(__instance.abilities);
            }
        }

        /// <summary>
        /// 终结器：吞掉 ExposeData 在存档加载（PostLoadInit）阶段因 null 元素抛出的异常
        ///
        /// 原版代码：abilities.RemoveAll(a => a.def == null || a.def == AbilityDefOf.Speech);
        /// 该谓词没有 a == null 检查，列表中存在 null 元素时直接 NRE，导致存档初始化失败。
        /// 这里吞掉该异常并清理 null，保证存档加载正常完成，运行期由其余补丁持续自愈。
        /// </summary>
        [HarmonyPatch(typeof(Pawn_AbilityTracker), "ExposeData")]
        [QingPatchOwner("Core")]
        private static class ExposeData_Finalizer_Patch
        {
            [HarmonyFinalizer]
            private static Exception Finalizer(Exception __exception, Pawn_AbilityTracker __instance)
            {
                if (__exception == null) return null;

                // 仅处理空引用异常，其余异常正常抛出
                if (__exception is NullReferenceException && __instance != null)
                {
                    CleanNullElements(__instance.abilities);
                    return null; // 返回 null 表示吞掉异常，让存档初始化继续
                }
                return __exception;
            }
        }
    }
}
