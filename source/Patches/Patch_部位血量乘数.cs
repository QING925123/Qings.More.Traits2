using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 部位血量乘数补丁（性能优化版）
    /// 通过修改 BodyPartDef.GetMaxHealth 的返回值来实现部位血量的动态调整
    /// 设计理念：将"耐打"从减伤机制迁移到部位血量倍率，避免减伤导致的伤口、流血与疼痛表现失真
    /// </summary>
    [HarmonyPatch]
    public static class Patch_部位血量乘数
    {
        /// <summary>
        /// 缓存的 StatDef 引用，避免每次调用都从数据库查询
        /// </summary>
        private static StatDef cachedBodyPartMaxHealthFactorStat;

        /// <summary>
        /// StatDef 的 defName 常量
        /// </summary>
        private const string StatDefName = "QING_BodyPartMaxHealthFactor";

        /// <summary>
        /// 全局静态缓存：Pawn ID -> (Factor, LastUpdateTick)
        /// 使用thingIDNumber作为键，避免Pawn对象被引用导致内存泄漏
        /// </summary>
        private static readonly Dictionary<int, (float Factor, int LastUpdateTick)> globalPawnCache = new();

        /// <summary>
        /// 缓存更新间隔（游戏刻）
        /// 用于控制缓存刷新频率，避免频繁计算
        /// </summary>
        private const int CacheUpdateInterval = 600;

        /// <summary>
        /// 最小乘数
        /// </summary>
        private const float MinFactor = 0.05f;

        /// <summary>
        /// 最大乘数
        /// </summary>
        private const float MaxFactor = 100f;

        /// <summary>
        /// 将乘数限制在合理范围内
        /// </summary>
        private static float ClampFactor(float factor)
        {
            if (factor <= 0f || float.IsNaN(factor) || float.IsInfinity(factor))
            {
                return 1f;
            }
            if (factor < MinFactor)
            {
                return MinFactor;
            }
            if (factor > MaxFactor)
            {
                return MaxFactor;
            }
            return factor;
        }

        /// <summary>
        /// 获取 Pawn 的部位血量乘数值（稳定优化版）
        /// </summary>
        internal static float GetBodyPartMaxHealthFactor(Pawn pawn)
        {
            // 快速路径：空值检查
            if (pawn == null)
            {
                return 1f;
            }

            int pawnId = pawn.thingIDNumber;
            int currentTick = GenTicks.TicksGame;

            // 检查缓存是否存在且有效
            if (globalPawnCache.TryGetValue(pawnId, out var cacheEntry))
            {
                if (currentTick - cacheEntry.LastUpdateTick < CacheUpdateInterval)
                {
                    return cacheEntry.Factor;
                }
            }

            // 快速路径：如果StatDef不存在，直接返回1f并缓存
            if (cachedBodyPartMaxHealthFactorStat == null)
            {
                cachedBodyPartMaxHealthFactorStat = DefDatabase<StatDef>.GetNamedSilentFail(StatDefName);
                if (cachedBodyPartMaxHealthFactorStat == null)
                {
                    // 缓存默认值1f
                    globalPawnCache[pawnId] = (1f, currentTick);
                    return 1f;
                }
            }

            // 获取乘数
            float factor = pawn.GetStatValue(cachedBodyPartMaxHealthFactorStat);

            // 限制乘数范围
            factor = ClampFactor(factor);

            // 更新缓存
            globalPawnCache[pawnId] = (factor, currentTick);

            return factor;
        }

        /// <summary>
        /// 清除指定Pawn的缓存
        /// </summary>
        public static void ClearCache(Pawn pawn)
        {
            if (pawn != null)
            {
                globalPawnCache.Remove(pawn.thingIDNumber);
            }
        }

        /// <summary>
        /// 补丁：修改身体部位的最大生命值
        /// </summary>
        [HarmonyPatch(typeof(BodyPartDef), nameof(BodyPartDef.GetMaxHealth))]
        [HarmonyPostfix]
        public static void BodyPartDef_GetMaxHealth_Postfix(Pawn pawn, ref float __result)
        {
            // 快速路径1：无效血量直接返回
            if (__result <= 0f || pawn == null)
            {
                return;
            }

            // 快速路径2：只对玩家殖民地的Pawn进行处理
            if (!pawn.IsColonist)
            {
                return;
            }

            // 获取部位血量乘数
            float factor = GetBodyPartMaxHealthFactor(pawn);

            // 如果乘数为1，无需修改
            if (factor == 1f)
            {
                return;
            }

            // 应用乘数
            __result *= factor;

            // 向下取整，确保血量为整数
            __result = (float)Math.Floor((double)__result);

            // 确保最小血量为1
            if (__result < 1f)
            {
                __result = 1f;
            }
        }

        /// <summary>
        /// 补丁：同步修改致死阈值
        /// </summary>
        [HarmonyPatch(typeof(Pawn_HealthTracker), "get_LethalDamageThreshold")]
        [HarmonyPostfix]
        public static void Pawn_HealthTracker_LethalDamageThreshold_Postfix(Pawn_HealthTracker __instance, ref float __result)
        {
            // 快速路径1：无效阈值直接返回
            if (__result <= 0f || __instance == null)
            {
                return;
            }

            // 快速路径2：直接访问 pawn 属性
            Pawn pawn = null;
            try
            {
                pawn = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            }
            catch
            {
                return;
            }

            if (pawn == null)
            {
                return;
            }

            // 快速路径3：只对玩家殖民地的Pawn进行处理
            if (!pawn.IsColonist)
            {
                return;
            }

            // 获取部位血量乘数
            float factor = GetBodyPartMaxHealthFactor(pawn);

            // 如果乘数为1，无需修改
            if (factor == 1f)
            {
                return;
            }

            // 应用乘数到致死阈值
            __result *= factor;
        }

        /// <summary>
        /// 补丁：当Pawn的特性发生变化时，清除缓存
        /// </summary>
        [HarmonyPatch(typeof(TraitSet), "GainTrait")]
        [HarmonyPostfix]
        public static void TraitSet_GainTrait_Postfix(TraitSet __instance, Trait trait)
        {
            // 获取Pawn
            Pawn pawn = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if (pawn != null)
            {
                // 清除缓存
                ClearCache(pawn);
            }
        }

        /// <summary>
        /// 补丁：当Pawn的特性被移除时，清除缓存
        /// </summary>
        [HarmonyPatch(typeof(TraitSet), "RemoveTrait")]
        [HarmonyPostfix]
        public static void TraitSet_RemoveTrait_Postfix(TraitSet __instance, Trait trait)
        {
            // 获取Pawn
            Pawn pawn = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if (pawn != null)
            {
                // 清除缓存
                ClearCache(pawn);
            }
        }
    }
}
