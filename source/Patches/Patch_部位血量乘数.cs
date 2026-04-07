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
        /// 快速跳过集合：记录已确认factor=1f（无耐打特性）的Pawn ID
        /// 对于大多数普通殖民者，可直接O(1)跳过缓存查找和Stat计算
        /// </summary>
        private static readonly HashSet<int> confirmedNeutralPawns = new();

        /// <summary>
        /// 缓存清理访问计数器，每达到CleanupInterval时触发一次抽样清理
        /// </summary>
        private static int accessCounter = 0;

        /// <summary>
        /// 缓存清理触发间隔（访问次数）
        /// </summary>
        private const int CleanupInterval = 1000;

        /// <summary>
        /// 缓存条目最大存活时间（游戏刻），超过此时间未更新的条目将被视为废弃并清理
        /// 约60000 tick ≈ 1个游戏天（假设60tick/秒）
        /// </summary>
        private const int CacheEntryMaxAge = 60000;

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

            // 🚀 超快速路径：已知此Pawn无耐打特性（factor=1f），直接跳过所有计算
            if (confirmedNeutralPawns.Contains(pawnId))
            {
                return 1f;
            }

            int currentTick = GenTicks.TicksGame;

            // 🧹 抽样清理：每CleanupInterval次访问触发一次缓存清理，防止长期游戏内存膨胀
            accessCounter++;
            if (accessCounter >= CleanupInterval)
            {
                accessCounter = 0;
                CleanupInvalidEntries(currentTick);
            }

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
                    // 缓存默认值1f并标记为中性
                    globalPawnCache[pawnId] = (1f, currentTick);
                    confirmedNeutralPawns.Add(pawnId);
                    return 1f;
                }
            }

            // 获取乘数
            float factor = pawn.GetStatValue(cachedBodyPartMaxHealthFactorStat);

            // 限制乘数范围
            factor = ClampFactor(factor);

            // 更新缓存
            globalPawnCache[pawnId] = (factor, currentTick);

            // 根据factor值维护快速跳过集合
            if (Mathf.Approximately(factor, 1f))
            {
                // factor=1f，标记为中性，下次直接跳过
                confirmedNeutralPawns.Add(pawnId);
            }
            else
            {
                // factor≠1f，从中性集合中移除（如果之前曾被标记）
                confirmedNeutralPawns.Remove(pawnId);
            }

            return factor;
        }

        /// <summary>
        /// 清除指定Pawn的缓存（同时清除快速跳过标记）
        /// </summary>
        public static void ClearCache(Pawn pawn)
        {
            if (pawn != null)
            {
                int id = pawn.thingIDNumber;
                globalPawnCache.Remove(id);
                confirmedNeutralPawns.Remove(id);
            }
        }

        /// <summary>
        /// 清理缓存中超过最大存活时间的废弃条目
        /// 用于防止长期游戏后字典无限膨胀导致内存泄漏
        /// </summary>
        /// <param name="currentTick">当前游戏刻</param>
        private static void CleanupInvalidEntries(int currentTick)
        {
            // 计算过期阈值：早于此时间的条目视为废弃
            int expiryThreshold = currentTick - CacheEntryMaxAge;

            // 收集所有过期的键（避免遍历时修改字典）
            var toRemove = new List<int>();
            foreach (var kvp in globalPawnCache)
            {
                if (kvp.Value.LastUpdateTick < expiryThreshold)
                {
                    toRemove.Add(kvp.Key);
                }
            }

            // 批量移除过期条目
            for (int i = 0; i < toRemove.Count; i++)
            {
                int key = toRemove[i];
                globalPawnCache.Remove(key);
                confirmedNeutralPawns.Remove(key);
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

            // 向下取整，确保血量为整数（使用Unity原生Mathf避免double装箱）
            __result = Mathf.Floor(__result);

            // 确保最小血量为1
            if (__result < 1f)
            {
                __result = 1f;
            }
        }

        /// <summary>
        /// 缓存的 Pawn_HealthTracker.pawn 字段信息，避免每次都通过Traverse反射
        /// </summary>
        private static FieldInfo cachedPawnField_HealthTracker;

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

            // 快速路径2：使用缓存的FieldInfo直接访问pawn字段（比Traverse更轻量）
            Pawn pawn = null;
            try
            {
                if (cachedPawnField_HealthTracker == null)
                {
                    cachedPawnField_HealthTracker = AccessTools.Field(typeof(Pawn_HealthTracker), "pawn");
                }
                pawn = cachedPawnField_HealthTracker?.GetValue(__instance) as Pawn;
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
