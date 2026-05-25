using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// QING_Traits 通用缓存系统 - 统一的性能优化核心（V2.0 优化版）
    ///
    /// 核心改进：
    /// 1. Pawn级缓存使用 ConditionalWeakTable 实现自动内存管理
    /// 2. 事件节流使用 ConditionalWeakTable 自动清理无效Pawn引用
    /// 3. 移除手动CleanupInvalidData的O(n)遍历开销
    ///
    /// 设计目标：
    /// 1. 殖民地级特性/健康状态存在性检查（高频优化）
    /// 2. Pawn级特性检查（精确到个体，自动GC管理）
    /// 3. 泛型值缓存（可复用的计算结果缓存）
    /// 4. 事件节流机制（防止短时间内重复触发，自动清理）
    ///
    /// 使用示例：
    /// // 殖民地级检查（用于补丁前置条件判断）
    /// if (QING_TraitCache.HasTraitInColony("QING_JSRH")) { ... }
    ///
    /// // Pawn级检查（用于单个角色逻辑）
    /// if (QING_TraitCache.HasTrait(pawn, "QING_JSRH")) { ... }
    ///
    /// // 事件节流（避免1秒内重复触发）
    /// if (QING_TraitCache.CanTrigger("毒舌.嘲讽", pawn)) { DoMockery(); }
    /// </summary>
    public static class QING_TraitCache
    {
        #region 配置常量

        private const int COLONY_CACHE_INTERVAL = 600;

        private const int PAWN_CACHE_INTERVAL = 120;

        private const int VALUE_CACHE_INTERVAL = 60;

        #endregion

        #region 私有字段 - 殖民地级缓存

        private static readonly Dictionary<string, bool> traitExistenceCache = [];

        private static readonly Dictionary<string, bool> hediffExistenceCache = [];

        private static int lastColonyUpdateTick = -1;

        private static bool needsForcedColonyUpdate = false;

        #endregion

        #region 私有字段 - Pawn级缓存（V2.0优化：ConditionalWeakTable）

        /// <summary>
        /// Pawn级特性检查缓存 - 使用ConditionalWeakTable实现自动内存管理
        /// 当Pawn被GC回收时，对应的缓存条目会自动移除
        /// </summary>
        private static readonly ConditionalWeakTable<Pawn, CachedPawnTraitData> pawnTraitCache = new();

        /// <summary>
        /// Pawn级特性缓存内部数据结构
        /// </summary>
        private sealed class CachedPawnTraitData
        {
            public Dictionary<string, bool> traits = [];

            public int tick;

            public bool Initialized;
        }

        #endregion

        #region 私有字段 - 泛型值缓存

        private static readonly Dictionary<string, (object value, int tick)> genericValueCache = [];

        #endregion

        #region 私有字段 - 事件节流（V2.0优化：内层使用ConditionalWeakTable）

        /// <summary>
        /// 事件触发记录：事件类型 -> (Pawn -> 最后触发时间)
        /// 使用ConditionalWeakTable自动清理无效的Pawn引用
        /// </summary>
        private static readonly Dictionary<string, ConditionalWeakTable<Pawn, TickRecord>> eventTriggerRecords = [];

        /// <summary>
        /// 时间戳记录包装类（用于ConditionalWeakTable的值类型要求）
        /// </summary>
        private sealed class TickRecord
        {
            public int tick;
        }

        /// <summary>
        /// 全局事件节流记录：事件类型 -> 最后触发时间
        /// 用于 pawn 为 null 的全局事件节流
        /// </summary>
        private static readonly Dictionary<string, int> globalEventThrottle = [];

        #endregion

        // ================================================================
        // 第一部分：殖民地级查询接口（原TraitManager替代）
        // ================================================================

        #region 公共接口 - 殖民地级特性查询

        public static bool HasTraitInColony(string traitDefName)
        {
            if (string.IsNullOrEmpty(traitDefName))
                return false;

            EnsureColonyCacheUpdated();

            if (traitExistenceCache.TryGetValue(traitDefName, out bool cached))
                return cached;

            bool exists = CheckTraitExistenceInColony(traitDefName);
            traitExistenceCache[traitDefName] = exists;
            return exists;
        }

        public static Dictionary<string, bool> HasTraitsInColony(params string[] traitDefNames)
        {
            var results = new Dictionary<string, bool>();
            EnsureColonyCacheUpdated();

            foreach (var defName in traitDefNames)
            {
                if (!string.IsNullOrEmpty(defName))
                    results[defName] = HasTraitInColony(defName);
            }

            return results;
        }

        #endregion

        #region 公共接口 - 殖民地级健康状态查询

        public static bool HasHediffInColony(string hediffDefName)
        {
            if (string.IsNullOrEmpty(hediffDefName))
                return false;

            EnsureColonyCacheUpdated();

            if (hediffExistenceCache.TryGetValue(hediffDefName, out bool cached))
                return cached;

            bool exists = CheckHediffExistenceInColony(hediffDefName);
            hediffExistenceCache[hediffDefName] = exists;
            return exists;
        }

        #endregion

        // ================================================================
        // 第二部分：Pawn级查询接口（来自TraitCacheSystem）
        // ================================================================

        #region 公共接口 - Pawn级特性查询

        public static bool HasTrait(Pawn pawn, string traitDefName)
        {
            if (pawn == null || string.IsNullOrEmpty(traitDefName))
                return false;

            if (pawn.story?.traits == null)
                return false;

            int currentTick = GenTicks.TicksGame;

            var cache = pawnTraitCache.GetOrCreateValue(pawn);

            if (cache.Initialized && currentTick - cache.tick < PAWN_CACHE_INTERVAL)
            {
                if (cache.traits.TryGetValue(traitDefName, out bool result))
                    return result;
            }

            TraitDef def = DefDatabase<TraitDef>.GetNamedSilentFail(traitDefName);
            bool hasTrait = def != null && pawn.story.traits.HasTrait(def);

            UpdatePawnTraitCache(pawn, traitDefName, hasTrait, currentTick);

            return hasTrait;
        }

        public static void InvalidateForPawn(Pawn pawn)
        {
            if (pawn == null) return;

            if (pawnTraitCache.TryGetValue(pawn, out var cache))
            {
                cache.Initialized = false;
            }
        }

        #endregion

        // ================================================================
        // 第三部分：泛型值缓存接口（来自TraitCacheSystem.GetTraitEffect）
        // ================================================================

        #region 公共接口 - 泛型值缓存

        public static T GetCachedValue<T>(string cacheKey, Func<T> calculator, int? customInterval = null)
        {
            if (string.IsNullOrEmpty(cacheKey) || calculator == null)
                return default;

            int interval = customInterval ?? VALUE_CACHE_INTERVAL;
            int currentTick = GenTicks.TicksGame;

            if (genericValueCache.TryGetValue(cacheKey, out var cached) &&
                currentTick - cached.tick < interval)
            {
                return (T)cached.value;
            }

            T result = calculator();

            genericValueCache[cacheKey] = (result, currentTick);

            return result;
        }

        public static void InvalidateCachedValue(string cacheKey)
        {
            if (!string.IsNullOrEmpty(cacheKey))
                genericValueCache.Remove(cacheKey);
        }

        #endregion

        // ================================================================
        // 第四部分：事件节流接口（来自EventManager）
        // ================================================================

        #region 公共接口 - 事件节流

        public static bool CanTrigger(string eventKey, Pawn pawn = null, int intervalTicks = 60)
        {
            if (string.IsNullOrEmpty(eventKey))
                return false;

            int currentTick = GenTicks.TicksGame;

            if (pawn == null)
            {
                if (globalEventThrottle.TryGetValue(eventKey, out int lastGlobalTick) &&
                    currentTick - lastGlobalTick < intervalTicks)
                {
                    return false;
                }
                globalEventThrottle[eventKey] = currentTick;
                return true;
            }

            if (!eventTriggerRecords.TryGetValue(eventKey, out var pawnRecords))
            {
                pawnRecords = new ConditionalWeakTable<Pawn, TickRecord>();
                eventTriggerRecords[eventKey] = pawnRecords;
            }

            if (pawnRecords.TryGetValue(pawn, out var record) &&
                currentTick - record.tick < intervalTicks)
            {
                return false;
            }

            pawnRecords.Add(pawn, new TickRecord { tick = currentTick });
            return true;
        }

        /// <summary>
        /// 清理空的事件记录条目（V2.0简化版）
        /// 由于使用了ConditionalWeakTable，无需手动清理无效Pawn
        /// 只需清理已经没有任何记录的外层key
        /// </summary>
        public static void CleanupEventRecords()
        {

        }

        #endregion

        // ================================================================
        // 第五部分：缓存生命周期管理（来自GameComponent_TraitCacheManager）
        // ================================================================

        #region 公共接口 - 缓存生命周期控制

        public static void InvalidateColonyCache()
        {
            needsForcedColonyUpdate = true;
        }

        public static void ClearAllCaches()
        {
            traitExistenceCache.Clear();
            hediffExistenceCache.Clear();
            lastColonyUpdateTick = -1;
            needsForcedColonyUpdate = false;

            genericValueCache.Clear();

            eventTriggerRecords.Clear();
            globalEventThrottle.Clear();
        }

        /// <summary>
        /// 清理所有缓存中无效的数据（V2.0简化版）
        /// 由于使用了ConditionalWeakTable，大部分数据会自动管理
        /// 此方法仅作为安全网保留
        /// </summary>
        public static void CleanupInvalidData()
        {

        }

        public static void WarmupCache(
            IEnumerable<string> traitDefNames = null,
            IEnumerable<string> hediffDefNames = null)
        {
            needsForcedColonyUpdate = true;
            ForceUpdateColonyCaches();

            if (traitDefNames != null)
            {
                foreach (var defName in traitDefNames.Where(d => !string.IsNullOrEmpty(d)))
                {
                    if (!traitExistenceCache.ContainsKey(defName))
                        traitExistenceCache[defName] = CheckTraitExistenceInColony(defName);
                }
            }

            if (hediffDefNames != null)
            {
                foreach (var defName in hediffDefNames.Where(d => !string.IsNullOrEmpty(d)))
                {
                    if (!hediffExistenceCache.ContainsKey(defName))
                        hediffExistenceCache[defName] = CheckHediffExistenceInColony(defName);
                }
            }
        }

        #endregion

        // ================================================================
        // 第六部分：调试与统计
        // ================================================================

        #region 公共接口 - 调试工具

        public static string GetStatistics()
        {
            return $"[QING_TraitCache V2.0] " +
                   $"殖民地特性缓存: {traitExistenceCache.Count}项 | " +
                   $"殖民地健康状态缓存: {hediffExistenceCache.Count}项 | " +
                   $"泛型值缓存: {genericValueCache.Count}项 | " +
                   $"事件记录组: {eventTriggerRecords.Count}个 | " +
                   $"上次殖民地更新: {lastColonyUpdateTick}tick";
        }

        #endregion

        // ================================================================
        // 私有实现方法
        // ================================================================

        #region 私有方法 - 殖民地级缓存更新

        private static void EnsureColonyCacheUpdated()
        {
            int currentTick = GenTicks.TicksGame;

            bool shouldUpdate = needsForcedColonyUpdate ||
                               lastColonyUpdateTick == -1 ||
                               currentTick >= lastColonyUpdateTick + COLONY_CACHE_INTERVAL;

            if (shouldUpdate)
                ForceUpdateColonyCaches();
        }

        private static void ForceUpdateColonyCaches()
        {
            if (traitExistenceCache.Count > 0)
            {
                var keys = traitExistenceCache.Keys.ToList();
                foreach (var key in keys)
                    traitExistenceCache[key] = CheckTraitExistenceInColony(key);
            }

            if (hediffExistenceCache.Count > 0)
            {
                var keys = hediffExistenceCache.Keys.ToList();
                foreach (var key in keys)
                    hediffExistenceCache[key] = CheckHediffExistenceInColony(key);
            }

            lastColonyUpdateTick = GenTicks.TicksGame;
            needsForcedColonyUpdate = false;
        }

        #endregion

        #region 私有方法 - Pawn级缓存更新

        private static void UpdatePawnTraitCache(Pawn pawn, string traitDefName, bool hasTrait, int tick)
        {
            var cache = pawnTraitCache.GetOrCreateValue(pawn);

            cache.traits[traitDefName] = hasTrait;
            cache.tick = tick;
            cache.Initialized = true;
        }

        #endregion

        #region 私有方法 - 实际检查逻辑

        private static bool CheckTraitExistenceInColony(string traitDefName)
        {
            try
            {
                TraitDef def = TraitDef.Named(traitDefName);
                if (def == null)
                {
                    Log.WarningOnce($"[QING_TraitCache] 未找到特性定义: {traitDefName}", traitDefName.GetHashCode());
                    return false;
                }

                foreach (Map map in Find.Maps)
                {
                    if (map == null || !map.IsPlayerHome)
                        continue;

                    foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned)
                    {
                        if (pawn?.story?.traits != null && pawn.story.traits.HasTrait(def))
                            return true;
                    }
                }

                return false;
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_TraitCache] 检查特性存在性出错 ({traitDefName}): {ex.Message}");
                return false;
            }
        }

        private static bool CheckHediffExistenceInColony(string hediffDefName)
        {
            try
            {
                HediffDef def = HediffDef.Named(hediffDefName);
                if (def == null)
                {
                    Log.WarningOnce($"[QING_TraitCache] 未找到健康状态定义: {hediffDefName}", hediffDefName.GetHashCode());
                    return false;
                }

                foreach (Map map in Find.Maps)
                {
                    if (map == null || !map.IsPlayerHome)
                        continue;

                    foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned)
                    {
                        if (pawn?.health?.hediffSet?.GetFirstHediffOfDef(def) != null)
                            return true;
                    }
                }

                return false;
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_TraitCache] 检查健康状态存在性出错 ({hediffDefName}): {ex.Message}");
                return false;
            }
        }

        #endregion
    }
}
