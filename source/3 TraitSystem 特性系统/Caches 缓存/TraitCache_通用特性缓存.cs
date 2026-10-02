using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Verse;
using QING_Traits.CacheSystem;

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
        #region ICacheManager 桥接实现

        /// <summary>
        /// ICacheManager 接口实现的嵌套类
        /// 桥接静态缓存类与统一缓存管理接口
        /// 通过 CacheRegistry 的反射自动发现（查找 Instance 静态属性）
        /// </summary>
        private class CacheManagerImpl : ICacheManager
        {
            /// <summary>
            /// ICacheManager 单例实例（必须在嵌套类自身，供 CacheRegistry 反射发现）
            /// </summary>
            public static ICacheManager Instance { get; } = new CacheManagerImpl();

            public string CacheName => "QING_TraitCache";

            public int ItemCount =>
                traitExistenceCache.Count +
                hediffExistenceCache.Count +
                genericValueCache.Count +
                eventTriggerRecords.Count;

            public long HitCount => _hitCount;

            public long MissCount => _missCount;

            public double HitRate
            {
                get
                {
                    long total = _hitCount + _missCount;
                    return total == 0 ? 0 : (double)_hitCount / total;
                }
            }

            public void Initialize()
            {
                // 懒加载，首次使用时自动初始化
                // 如需预热可调用 WarmupCache()
            }

            public void Clear()
            {
                ClearAllCaches();
            }

            public void Refresh()
            {
                ClearAllCaches();
                // 下次访问时自动重建
            }

            public void ResetStatistics()
            {
                _hitCount = 0;
                _missCount = 0;
            }
        }

        #endregion

        #region 统计字段

        /// <summary>
        /// 缓存命中总次数
        /// </summary>
        private static long _hitCount = 0;

        /// <summary>
        /// 缓存未命中总次数
        /// </summary>
        private static long _missCount = 0;

        #endregion

        #region 配置常量

        private const int COLONY_CACHE_INTERVAL = 600;

        private const int PAWN_CACHE_INTERVAL = 600;

        private const int VALUE_CACHE_INTERVAL = 60;

        #endregion

        #region 私有字段 - 殖民地级缓存

        /// <summary>
        /// 殖民地级缓存条目：结果 + 写入 tick
        /// 
        /// V2.2 优化：改为 per-key 时间戳惰性失效。
        /// 旧实现是"每 600 tick 就把所有已缓存 key 全部重扫一遍"（O(K×N)，K=key 数、N=殖民地人数），
        /// 而且很多 key 当前根本没有调用方；现在只在某个 key 真正被访问且已过期时才重算它自己。
        /// </summary>
        private struct ColonyCacheEntry
        {
            public bool exists;
            public int tick;
        }

        private static readonly Dictionary<string, ColonyCacheEntry> traitExistenceCache = [];

        private static readonly Dictionary<string, ColonyCacheEntry> hediffExistenceCache = [];

        /// <summary>
        /// DefName → TraitDef 引用解析缓存
        /// 只缓存解析成功的项（Defs 尚未加载时不会把 null 永久缓存进去）
        /// </summary>
        private static readonly Dictionary<string, TraitDef> traitDefRefCache = [];

        /// <summary>
        /// 事件节流清理用的临时键缓冲（静态复用，避免每次清理都分配 List）
        /// </summary>
        private static readonly List<string> staleEventKeyBuffer = [];

        /// <summary>
        /// 上次清理事件节流条目的 tick（-1 表示尚未清理过）
        /// 
        /// 修复说明：旧实现复用 lastColonyUpdateTick 作为清理门控，
        /// 但该字段每次 ForceUpdateColonyCaches 都会被推进到当前 tick，
        /// 而殖民地缓存每 600 tick 就会刷新一次，
        /// 导致 `currentTick &lt; lastColonyUpdateTick + 60000` 恒为真，清理逻辑实际上永远不会执行。
        /// 现在使用独立的门控字段。
        /// </summary>
        private static int lastCleanupTick = -1;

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

            /// <summary>
            /// 缓存版本号，用于全局清缓存
            /// 与全局 _pawnCacheVersion 不匹配时视为失效
            /// </summary>
            public int Version;
        }

        /// <summary>
        /// Pawn级缓存全局版本号
        /// Clear 时版本号 +1，所有已有 Pawn 缓存条目自动失效
        /// 解决 ConditionalWeakTable 无法 Clear 的问题
        /// </summary>
        private static int _pawnCacheVersion = 0;

        #endregion

        #region 私有字段 - 泛型值缓存

        private static readonly Dictionary<string, (object value, int tick)> genericValueCache = [];

        #endregion

        #region 私有字段 - 事件节流（V2.0优化：内层使用ConditionalWeakTable）

        /// <summary>
        /// 事件节流外层条目包装 - 记录最后访问时间以支持清理
        /// </summary>
        private sealed class EventTriggerEntry
        {
            public ConditionalWeakTable<Pawn, TickRecord> Records = new();
            public int LastAccessTick;
        }

        /// <summary>
        /// 事件触发记录：事件类型 -> (Pawn -> 最后触发时间 + 最后访问时间)
        /// 使用ConditionalWeakTable自动清理无效的Pawn引用
        /// EventTriggerEntry 包装了 CWT + 最后访问时间，支持 CleanupEventRecords 清理
        /// </summary>
        private static readonly Dictionary<string, EventTriggerEntry> eventTriggerRecords = [];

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

        /// <summary>
        /// 查询殖民地中是否存在拥有指定特性的角色
        /// 
        /// V2.2：per-key 惰性失效 —— 只有当前这个 key 过期时才重算它，
        /// 不再有任何"全量重扫"路径。
        /// </summary>
        public static bool HasTraitInColony(string traitDefName)
        {
            if (string.IsNullOrEmpty(traitDefName))
                return false;

            int currentTick = GenTicks.TicksGame;

            if (traitExistenceCache.TryGetValue(traitDefName, out ColonyCacheEntry entry) &&
                currentTick - entry.tick < COLONY_CACHE_INTERVAL)
            {
                _hitCount++;
                return entry.exists;
            }

            _missCount++;
            bool exists = CheckTraitExistenceInColony(traitDefName);
            traitExistenceCache[traitDefName] = new ColonyCacheEntry { exists = exists, tick = currentTick };
            return exists;
        }

        /// <summary>
        /// 批量查询（逐个走 HasTraitInColony 的惰性缓存）
        /// </summary>
        public static Dictionary<string, bool> HasTraitsInColony(params string[] traitDefNames)
        {
            var results = new Dictionary<string, bool>();

            if (traitDefNames == null)
                return results;

            foreach (var defName in traitDefNames)
            {
                if (!string.IsNullOrEmpty(defName))
                    results[defName] = HasTraitInColony(defName);
            }

            return results;
        }

        /// <summary>
        /// 检查殖民地中是否存在指定健康状态（Hediff）
        /// 与 HasTraitInColony 对称，供 YaOpt 等外部 Mod 通过反射调用
        /// </summary>
        public static bool HasHediffInColony(string hediffDefName)
        {
            if (string.IsNullOrEmpty(hediffDefName))
                return false;

            int currentTick = GenTicks.TicksGame;

            if (hediffExistenceCache.TryGetValue(hediffDefName, out ColonyCacheEntry entry) &&
                currentTick - entry.tick < COLONY_CACHE_INTERVAL)
            {
                _hitCount++;
                return entry.exists;
            }

            _missCount++;
            bool exists = CheckHediffExistenceInColony(hediffDefName);
            hediffExistenceCache[hediffDefName] = new ColonyCacheEntry { exists = exists, tick = currentTick };
            return exists;
        }

        #endregion

        // ================================================================
        // 第二部分：Pawn级查询接口（来自TraitCacheSystem）
        // ================================================================

        #region 公共接口 - Pawn级特性查询

        /// <summary>
        /// Pawn级特性查询
        /// 
        /// V2.2 优化：
        /// 原实现走 ConditionalWeakTable + 字符串字典 + 600 tick 过期，
        /// 最后依然要做一次 DefDatabase&lt;TraitDef&gt;.GetNamedSilentFail 字符串解析。
        /// 但原版 pawn.story.traits.HasTrait(TraitDef) 本身就是一次很短的列表引用比较，
        /// 角色只有几个特性时，它比整套缓存机制更快，
        /// 也不存在"缓存过期期间读到旧状态"的问题。
        /// 
        /// 因此现在只保留一层「DefName → TraitDef 引用」解析缓存（消除重复字符串查找），
        /// 特性判断直接交给原版 API。
        /// 需要跨 Pawn 的聚合查询时请用 HasTraitInColony —— 那才是缓存真正有价值的地方。
        /// </summary>
        public static bool HasTrait(Pawn pawn, string traitDefName)
        {
            if (pawn?.story?.traits == null || string.IsNullOrEmpty(traitDefName))
                return false;

            // 解析缓存命中：直接拿引用
            if (traitDefRefCache.TryGetValue(traitDefName, out TraitDef def))
            {
                _hitCount++;
            }
            else
            {
                _missCount++;
                def = DefDatabase<TraitDef>.GetNamedSilentFail(traitDefName);

                // 只缓存解析成功的项：若 Defs 还未加载完成，
                // 缓存 null 会导致该特性永久判定为不存在
                if (def != null)
                    traitDefRefCache[traitDefName] = def;
            }

            // 原版 API：一次列表引用比较，开销极低且永远即时准确
            return def != null && pawn.story.traits.HasTrait(def);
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
                _hitCount++;
                return (T)cached.value;
            }

            _missCount++;
            T result = calculator();

            genericValueCache[cacheKey] = (result, currentTick);

            return result;
        }

        #endregion

        // ================================================================
        // 第四部分：事件节流接口（来自EventManager）
        // ================================================================

        #region 公共接口 - 事件节流

        /// <summary>
        /// 事件节流外层条目最大空闲时间（25000 tick ≈ 7 in-game 分钟）
        /// </summary>
        private const int EVENT_TRIGGER_CLEANUP_THRESHOLD = 25000;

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

            if (!eventTriggerRecords.TryGetValue(eventKey, out var entry))
            {
                entry = new EventTriggerEntry();
                eventTriggerRecords[eventKey] = entry;
            }

            // 更新最后访问时间
            entry.LastAccessTick = currentTick;

            // 修复：区分"首次记录"和"已过期更新"
            // ConditionalWeakTable.Add 对已存在的 key 会抛 ArgumentException，
            // 因此已存在记录时必须直接更新 tick 字段，而不能再次 Add。
            if (entry.Records.TryGetValue(pawn, out var record))
            {
                // 仍在节流间隔内：拒绝触发
                if (currentTick - record.tick < intervalTicks)
                {
                    return false;
                }

                // 已过期：更新 tick，允许触发
                record.tick = currentTick;
                return true;
            }

            // 首次记录：Add 新条目
            entry.Records.Add(pawn, new TickRecord { tick = currentTick });
            return true;
        }

        #endregion

        // ================================================================
        // 第五部分：缓存生命周期管理（来自GameComponent_TraitCacheManager）
        // ================================================================

        #region 公共接口 - 缓存生命周期控制

        public static void InvalidateColonyCache()
        {
            // V2.2：直接清空两个殖民地级字典（O(K)），下次访问对应 key 时按需重算；
            // 比旧的"打标记后全量重扫所有 key"（O(K×N)）便宜得多
            traitExistenceCache.Clear();
            hediffExistenceCache.Clear();
        }

        public static void ClearAllCaches()
        {
            traitExistenceCache.Clear();
            hediffExistenceCache.Clear();
            lastCleanupTick = -1;

            genericValueCache.Clear();

            eventTriggerRecords.Clear();
            globalEventThrottle.Clear();

            // V2.1 优化：Pawn 级缓存使用版本号机制实现逻辑清空
            // ConditionalWeakTable 没有 Clear 方法，
            // 通过版本号 +1 让所有已有条目下次访问时自动重建
            _pawnCacheVersion++;
        }

        /// <summary>
        /// [向后兼容存根] 使指定 Pawn 的缓存条目失效
        /// 供 Yet another Optimizer (YaOpt) 等外部 Mod 通过反射调用
        ///
        /// V2.0 缓存重构后不再需要手动管理单个 Pawn 的缓存，
        /// 此处将该 Pawn 的缓存条目标记为版本号不匹配，下次访问时自动重建。
        /// </summary>
        /// <param name="pawn">目标角色</param>
        public static void InvalidateForPawn(Pawn pawn)
        {
            if (pawn == null)
                return;

            // 通过 ConditionalWeakTable 获取缓存条目（不存在则创建空条目）
            var cache = pawnTraitCache.GetOrCreateValue(pawn);
            // 将版本号设为与全局版本号不匹配，使其下次访问时自动失效并重建
            cache.Version = _pawnCacheVersion - 1;
            cache.Initialized = false;
        }

        /// <summary>
        /// [向后兼容存根] 清理事件触发记录
        /// 供 Yet another Optimizer (YaOpt) 等外部 Mod 通过反射调用
        ///
        /// V2.0 重构后统一由 CleanupInvalidData 负责清理工作，
        /// 此处直接转发调用以保持 API 兼容性。
        /// </summary>
        public static void CleanupEventRecords()
        {
            CleanupInvalidData();
        }

        /// <summary>
        /// 清理所有缓存中无效的数据
        /// ConditionalWeakTable 内层由 GC 自动管理，
        /// 此处仅需定期清理长时间未访问的事件节流外层条目
        /// </summary>
        public static void CleanupInvalidData()
        {
            const int CLEANUP_INTERVAL = 60000;  // 约1游戏天
            const int EVENT_CLEANUP_THRESHOLD = 25000;

            int currentTick = GenTicks.TicksGame;

            // 使用独立的 lastCleanupTick 做门控
            // 修复：旧实现用 lastColonyUpdateTick 门控，而该字段每次殖民地缓存刷新都会被推进到当前 tick，
            // 门控条件恒为真，导致事件节流条目实际上永远不会被清理
            if (lastCleanupTick != -1 &&
                currentTick - lastCleanupTick < CLEANUP_INTERVAL)
                return;

            lastCleanupTick = currentTick;

            // 复用静态缓冲，避免每次清理都分配一个 List
            staleEventKeyBuffer.Clear();
            foreach (var kvp in eventTriggerRecords)
            {
                if (currentTick - kvp.Value.LastAccessTick >= EVENT_CLEANUP_THRESHOLD)
                    staleEventKeyBuffer.Add(kvp.Key);
            }
            for (int i = 0; i < staleEventKeyBuffer.Count; i++)
                eventTriggerRecords.Remove(staleEventKeyBuffer[i]);
        }

        #endregion

        // ================================================================
        // 私有实现方法
        // ================================================================

        #region 私有方法 - 殖民地级缓存更新（V2.2 已改为惰性失效）

        // 说明：原 EnsureColonyCacheUpdated / ForceUpdateColonyCaches 已被移除。
        //
        // 旧逻辑会在每次到期时对所有"已缓存 key"重新执行一次殖民地扫描
        // （CheckTraitExistenceInColony / CheckHediffExistenceInColony 内部
        //   会遍历所有 IsPlayerHome 地图的 FreeColonistsSpawned），
        // 复杂度 O(K×N)，而且与"这个 key 当前是否真的有人在查询"完全无关，
        // 未被查询的 key 也会被反复重扫。
        //
        // 现在改为 per-key 时间戳惰性失效：哪个 key 被访问且过期了，才重算哪一个
        // （见 HasTraitInColony / HasHediffInColony）。
        // 需要整体立即失效时调用 InvalidateColonyCache()，只做一次 O(K) 清空。

        #endregion

        #region 私有方法 - Pawn级缓存更新

        /// <summary>
        /// [保留方法] 写入 Pawn 级特性缓存
        /// 
        /// V2.2 起 HasTrait 已改为直接调用原版 pawn.story.traits.HasTrait(TraitDef)，
        /// 不再经过 CWT 缓存层，因此本方法目前没有内部调用方。
        /// 保留它是为了兼容可能通过反射访问本类型的第三方 Mod（例如 YaOpt）；
        /// 若确认无人使用，可在后续版本中删除。
        /// </summary>
        private static void UpdatePawnTraitCache(Pawn pawn, string traitDefName, bool hasTrait, int tick)
        {
            var cache = pawnTraitCache.GetOrCreateValue(pawn);

            // 版本号不匹配时，清空旧的 traits 字典，避免残留旧版本数据
            if (cache.Version != _pawnCacheVersion)
            {
                cache.traits.Clear();
                cache.Version = _pawnCacheVersion;
            }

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
                // 使用安全查找方式，避免DLC未安装时崩溃
                TraitDef def = DefDatabase<TraitDef>.GetNamedSilentFail(traitDefName);
                if (def == null)
                {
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
                LogUtil.Error($"[QING_TraitCache] 检查特性存在性出错 ({traitDefName}): {ex.Message}");
                return false;
            }
        }

        private static bool CheckHediffExistenceInColony(string hediffDefName)
        {
            try
            {
                // 使用安全查找方式，避免DLC未安装时崩溃
                HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(hediffDefName);
                if (def == null)
                {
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
                LogUtil.Error($"[QING_TraitCache] 检查健康状态存在性出错 ({hediffDefName}): {ex.Message}");
                return false;
            }
        }

        #endregion
    }
}
