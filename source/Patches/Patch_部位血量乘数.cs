using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 部位血量乘数补丁
    /// 仿照 Elite Raid Plus 的 BodyPartMaxHealthPatch 架构
    /// 通过 BodyPartHealthFactorCache 管理缓存，数据来源为 QING_BodyPartMaxHealthFactor StatDef
    /// 支持通过特性(statOffsets)或健康状态(HediffStage.statOffsets)修改该stat值
    /// CE兼容补丁已迁移至 Patch_角色编辑器.cs 统一管理
    /// </summary>
    [HarmonyPatch]
    public static class Patch_部位血量乘数
    {
        static Patch_部位血量乘数()
        {
            Log.Message("[QING] ★★★ Patch_部位血量乘数 类已加载! ★★★");
        }

        [HarmonyPatch(typeof(BodyPartDef), "GetMaxHealth")]
        [HarmonyPostfix]
        public static void BodyPartDef_GetMaxHealth_Postfix(Pawn pawn, ref float __result)
        {
            if (__result <= 0f) return;

            // 只在当前地图生效
            if (pawn != null && pawn.Map != Find.CurrentMap) return;

            if (BodyPartHealthFactorCache.TryGetFactor(pawn, out float factor))
            {
                if (!Mathf.Approximately(factor, 1f))
                {
                    __result *= factor;
                    __result = (float)Math.Floor((double)__result);
                    if (__result < 1f) __result = 1f;
                }
            }
        }

        private static FieldInfo cachedPawnField_HealthTracker;

        [HarmonyPatch(typeof(Pawn_HealthTracker), "get_LethalDamageThreshold")]
        [HarmonyPostfix]
        public static void Pawn_HealthTracker_LethalDamageThreshold_Postfix(Pawn_HealthTracker __instance, ref float __result)
        {
            if (__result <= 0f || __instance == null) return;

            Pawn pawn;
            try
            {
                if (cachedPawnField_HealthTracker == null)
                    cachedPawnField_HealthTracker = AccessTools.Field(typeof(Pawn_HealthTracker), "pawn");
                pawn = cachedPawnField_HealthTracker?.GetValue(__instance) as Pawn;
            }
            catch { return; }

            if (pawn == null) return;
            if (pawn.Map != Find.CurrentMap) return;

            if (BodyPartHealthFactorCache.TryGetFactor(pawn, out float factor))
            {
                if (!Mathf.Approximately(factor, 1f)) __result *= factor;
            }
        }

        /// <summary>补丁：特性添加时刷新缓存</summary>
        [HarmonyPatch(typeof(TraitSet), "GainTrait")]
        [HarmonyPostfix]
        public static void TraitSet_GainTrait_Postfix(TraitSet __instance)
        {
            Pawn pawn = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if (pawn != null)
            {
                Log.Message("[QING] GainTrait 触发 | Pawn=" + (pawn.LabelShortCap ?? "null"));
                BodyPartHealthFactorCache.SetFactor(pawn);
            }
        }

        /// <summary>补丁：特性移除时清除缓存（Postfix执行时trait尚未从列表移除，故只Clear不重算）</summary>
        [HarmonyPatch(typeof(TraitSet), "RemoveTrait")]
        [HarmonyPostfix]
        public static void TraitSet_RemoveTrait_Postfix(TraitSet __instance)
        {
            Pawn pawn = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if (pawn != null)
            {
                Log.Message("[QING] RemoveTrait | 清除缓存 | Pawn=" + (pawn.LabelShortCap ?? "null"));
                BodyPartHealthFactorCache.Clear(pawn);
            }
        }

        /// <summary>补丁：健康状态移除时清除缓存（同理只Clear不重算）</summary>
        [HarmonyPatch(typeof(Pawn_HealthTracker), "RemoveHediff")]
        [HarmonyPostfix]
        public static void Pawn_HealthTracker_RemoveHediff_Postfix(Pawn_HealthTracker __instance)
        {
            Pawn pawn = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if (pawn != null)
            {
                BodyPartHealthFactorCache.Clear(pawn);
            }
        }
    }
}
