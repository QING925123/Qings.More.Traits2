using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using QING_Traits.CacheSystem;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 部位血量乘数补丁（V2.0 优化版）
    ///
    /// 核心功能：
    /// 1. 拦截 BodyPartDef.GetMaxHealth，应用部位血量乘数
    /// 2. 同步修改 Pawn_HealthTracker.LethalDamageThreshold（致死伤害阈值）
    ///
    /// 缓存刷新策略：
    /// - 特性变化：使用 Invalidate() 标记失效（懒加载重算）
    /// - 健康状态变化：使用 Invalidate() 标记失效
    /// - 首次访问时自动计算，避免不必要的预计算开销
    ///
    /// 补丁覆盖范围：
    /// - TraitSet.GainTrait / RemoveTrait：特性变化监听
    /// - Pawn_HealthTracker.AddHediff：健康状态添加
    /// - Pawn_HealthTracker.RemoveHediff：健康状态移除
    ///
    /// CE兼容补丁已迁移至 Patch_角色编辑器.cs 统一管理
    /// </summary>
    [HarmonyPatch]
    public static class Patch_BodyPartHealthFactor
    {
        #region 核心补丁

        [HarmonyPatch(typeof(BodyPartDef), "GetMaxHealth")]
        [HarmonyPostfix]
        public static void BodyPartDef_GetMaxHealth_Postfix(Pawn pawn, ref float __result)
        {
            if (__result <= 0f) return;

            if (pawn == null) return;

            if (!BodyPartHealthFactorCache.HasAnyCachedFactors) return;

            if (BodyPartHealthFactorCache.TryGetFactor(pawn, out float factor))
            {
                if (factor != 1f)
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

            Pawn pawn = GetPawnFromHealthTracker(__instance);

            if (pawn == null) return;

            if (BodyPartHealthFactorCache.TryGetFactor(pawn, out float factor))
            {
                if (factor != 1f) __result *= factor;
            }
        }

        #endregion

        #region 特性变化监听

        /// <summary>补丁：特性添加时标记缓存失效</summary>
        [HarmonyPatch(typeof(TraitSet), "GainTrait")]
        [HarmonyPostfix]
        public static void TraitSet_GainTrait_Postfix(TraitSet __instance)
        {
            Pawn pawn = GetPawnFromTraitSet(__instance);

            if (pawn != null)
            {
                BodyPartHealthFactorCache.Invalidate(pawn);
            }
        }

        /// <summary>补丁：特性移除时标记缓存失效</summary>
        [HarmonyPatch(typeof(TraitSet), "RemoveTrait")]
        [HarmonyPostfix]
        public static void TraitSet_RemoveTrait_Postfix(TraitSet __instance)
        {
            Pawn pawn = GetPawnFromTraitSet(__instance);

            if (pawn != null)
            {
                BodyPartHealthFactorCache.Invalidate(pawn);
            }
        }

        #endregion

        #region 健康状态变化监听

        /// <summary>补丁：健康状态添加时标记缓存失效（V2.0新增）</summary>
        [HarmonyPatch(typeof(Pawn_HealthTracker), "AddHediff",
        [
            typeof(Hediff),
            typeof(BodyPartRecord),
            typeof(DamageInfo?),
            typeof(DamageWorker.DamageResult)
        ])]
        [HarmonyPostfix]
        public static void Pawn_HealthTracker_AddHediff_Postfix(Pawn_HealthTracker __instance)
        {
            Pawn pawn = GetPawnFromHealthTracker(__instance);

            if (pawn != null)
            {
                BodyPartHealthFactorCache.Invalidate(pawn);
            }
        }

        /// <summary>补丁：健康状态移除时标记缓存失效</summary>
        [HarmonyPatch(typeof(Pawn_HealthTracker), "RemoveHediff")]
        [HarmonyPostfix]
        public static void Pawn_HealthTracker_RemoveHediff_Postfix(Pawn_HealthTracker __instance)
        {
            Pawn pawn = GetPawnFromHealthTracker(__instance);

            if (pawn != null)
            {
                BodyPartHealthFactorCache.Invalidate(pawn);
            }
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 从 HealthTracker 实例中获取关联的 Pawn
        /// 使用缓存的 FieldInfo 避免重复反射查找
        /// </summary>
        private static Pawn GetPawnFromHealthTracker(Pawn_HealthTracker healthTracker)
        {
            try
            {
                if (cachedPawnField_HealthTracker == null)
                    cachedPawnField_HealthTracker = AccessTools.Field(typeof(Pawn_HealthTracker), "pawn");

                return cachedPawnField_HealthTracker?.GetValue(healthTracker) as Pawn;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 从 TraitSet 实例中获取关联的 Pawn
        /// 使用 Traverse 工具安全地访问私有字段
        /// </summary>
        private static Pawn GetPawnFromTraitSet(TraitSet traitSet)
        {
            try
            {
                return Traverse.Create(traitSet).Field("pawn").GetValue<Pawn>();
            }
            catch
            {
                return null;
            }
        }

        #endregion
    }
}
