using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// QING_Traits 通用缓存系统 - 统一的性能优化核心
    /// 
    /// 整合自：
    /// - TraitManager（硬编码特性检查）
    /// - CacheSystem.TraitCacheSystem（Pawn级特性缓存）
    /// - CacheSystem.EventManager（事件节流）
    /// 
    /// 设计目标：
    /// 1. 殖民地级特性/健康状态存在性检查（高频优化）
    /// 2. Pawn级特性检查（精确到个体）
    /// 3. 泛型值缓存（可复用的计算结果缓存）
    /// 4. 事件节流机制（防止短时间内重复触发）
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

        /// <summary>
        /// 殖民地级缓存更新间隔（游戏刻），600刻 = 10秒
        /// </summary>
        private const int COLONY_CACHE_INTERVAL = 600;

        /// <summary>
        /// Pawn级缓存更新间隔（游戏刻），120刻 = 2秒
        /// </summary>
        private const int PAWN_CACHE_INTERVAL = 120;

        /// <summary>
        /// 泛型值缓存更新间隔（游戏刻），60刻 = 1秒
        /// </summary>
        private const int VALUE_CACHE_INTERVAL = 60;

        #endregion

        #region 私有字段 - 殖民地级缓存

        /// <summary>
        /// 特性存在性缓存：traitDefName -> 是否存在
        /// </summary>
        private static readonly Dictionary<string, bool> traitExistenceCache = [];

        /// <summary>
        /// 健康状态存在性缓存：hediffDefName -> 是否存在
        /// </summary>
        private static readonly Dictionary<string, bool> hediffExistenceCache = [];

        /// <summary>
        /// 殖民地缓存上次更新时间（游戏刻）
        /// </summary>
        private static int lastColonyUpdateTick = -1;

        /// <summary>
        /// 标记殖民地缓存是否需要强制刷新
        /// </summary>
        private static bool needsForcedColonyUpdate = false;

        #endregion

        #region 私有字段 - Pawn级缓存

        /// <summary>
        /// Pawn级特性检查缓存：Pawn -> (特性字典, 最后更新时间)
        /// </summary>
        private static readonly Dictionary<Pawn, (Dictionary<string, bool> traits, int tick)> pawnTraitCache = [];

        #endregion

        #region 私有字段 - 泛型值缓存

        /// <summary>
        /// 泛型值缓存：键 -> (值对象, 最后更新时间)
        /// 用于缓存任意计算结果
        /// </summary>
        private static readonly Dictionary<string, (object value, int tick)> genericValueCache = [];

        #endregion

        #region 私有字段 - 事件节流

        /// <summary>
        /// 事件触发记录：事件类型 -> (Pawn, 最后触发时间)
        /// 用于避免短时间内重复触发相同事件
        /// </summary>
        private static readonly Dictionary<string, Dictionary<Pawn, int>> eventTriggerRecords = [];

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
        /// 检查殖民地中是否存在指定特性（带自动缓存）
        /// 
        /// 适用场景：
        /// - 补丁的前置条件判断（"殖民地有这个特性才执行"）
        /// - UI显示/隐藏控制
        /// - 全局状态检查
        /// 
        /// 性能说明：
        /// - 首次查询立即检查并缓存
        /// - 后续10秒内直接返回缓存值
        /// - 调用InvalidateCache()后强制刷新
        /// </summary>
        /// <param name="traitDefName">特性的defName（如"QING_JSRH"）</param>
        /// <returns>是否存在指定特性</returns>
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

        /// <summary>
        /// 批量检查多个特性是否存在（性能优化版本）
        /// 只需一次缓存更新即可获取所有结果
        /// </summary>
        /// <param name="traitDefNames">要检查的特性defName数组</param>
        /// <returns>字典：defName -> 是否存在</returns>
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

        /// <summary>
        /// 检查殖民地中是否存在指定健康状态（带自动缓存）
        /// </summary>
        /// <param name="hediffDefName">健康状态的defName</param>
        /// <returns>是否存在指定健康状态</returns>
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

        /// <summary>
        /// 检查指定Pawn是否拥有特定特性（带缓存）
        /// 
        /// 与HasTraitInColony的区别：
        /// - HasTraitInColony: "殖民地有没有人拥有X？"（全局，10秒更新）
        /// - HasTrait(Pawn): "这个人有没有X？"（个体，2秒更新）
        /// 
        /// 适用场景：
        /// - 针对特定角色的逻辑判断
        /// - 需要精确知道某个Pawn的状态
        /// </summary>
        /// <param name="pawn">要检查的Pawn</param>
        /// <param name="traitDefName">特性的defName</param>
        /// <returns>该Pawn是否拥有此特性</returns>
        public static bool HasTrait(Pawn pawn, string traitDefName)
        {
            if (pawn == null || string.IsNullOrEmpty(traitDefName))
                return false;

            if (pawn.story?.traits == null)
                return false;

            int currentTick = GenTicks.TicksGame;

            // 检查缓存是否有效
            if (pawnTraitCache.TryGetValue(pawn, out var cached) &&
                currentTick - cached.tick < PAWN_CACHE_INTERVAL)
            {
                if (cached.traits.TryGetValue(traitDefName, out bool result))
                    return result;
            }

            // 实际检查
            TraitDef def = DefDatabase<TraitDef>.GetNamedSilentFail(traitDefName);
            bool hasTrait = def != null && pawn.story.traits.HasTrait(def);

            // 更新缓存
            UpdatePawnTraitCache(pawn, traitDefName, hasTrait, currentTick);

            return hasTrait;
        }

        /// <summary>
        /// 使指定Pawn的特性缓存失效
        /// 当Pawn的特性发生变化时调用（如获得/失去特性）
        /// </summary>
        /// <param name="pawn">需要失效缓存的Pawn</param>
        public static void InvalidateForPawn(Pawn pawn)
        {
            if (pawn != null)
                pawnTraitCache.Remove(pawn);
        }

        #endregion

        // ================================================================
        // 第三部分：泛型值缓存接口（来自TraitCacheSystem.GetTraitEffect）
        // ================================================================

        #region 公共接口 - 泛型值缓存

        /// <summary>
        /// 获取或计算并缓存一个泛型值
        /// 
        /// 适用场景：
        /// - 缓存复杂的计算结果（如特性效果数值）
        /// - 避免重复计算相同的表达式
        /// - 任何需要短期缓存的值
        /// 
        /// 使用示例：
        /// float damage = QING_TraitCache.GetCachedValue(
        ///     "毒舌.伤害加成." + pawn ThingID,
        ///     () => CalculateDamageBonus(pawn)
        /// );
        /// </summary>
        /// <typeparam name="T">值的类型</typeparam>
        /// <param name="cacheKey">唯一标识符（建议包含Pawn ID以区分不同角色）</param>
        /// <param name="calculator">计算函数（仅在缓存过期时调用）</param>
        /// <param name="customInterval">自定义缓存间隔（刻），null则使用默认60刻</param>
        /// <returns>缓存或新计算的值</returns>
        public static T GetCachedValue<T>(string cacheKey, Func<T> calculator, int? customInterval = null)
        {
            if (string.IsNullOrEmpty(cacheKey) || calculator == null)
                return default;

            int interval = customInterval ?? VALUE_CACHE_INTERVAL;
            int currentTick = GenTicks.TicksGame;

            // 检查缓存
            if (genericValueCache.TryGetValue(cacheKey, out var cached) &&
                currentTick - cached.tick < interval)
            {
                return (T)cached.value;
            }

            // 计算新值
            T result = calculator();

            // 更新缓存
            genericValueCache[cacheKey] = (result, currentTick);

            return result;
        }

        /// <summary>
        /// 使指定的泛型值缓存失效
        /// </summary>
        /// <param name="cacheKey">要失效的缓存键</param>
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

        /// <summary>
        /// 检查事件是否可以触发（带频率限制）
        /// 
        /// 适用场景：
        /// - 防止特性效果在短时间内重复触发
        /// - 控制消息/音效的播放频率
        /// - 限制昂贵操作的执行频率
        /// 
        /// 使用示例：
        /// if (QING_TraitCache.CanTrigger("毒舌.嘲讽", pawn, 60))
        /// {
        ///     PlayMockerySound();
        ///     ShowMockeryMessage();
        /// }
        /// </summary>
        /// <param name="eventKey">事件唯一标识（如"特性名.效果名"）</param>
        /// <param name="pawn">关联的Pawn（可为null表示全局事件）</param>
        /// <param name="intervalTicks">最小触发间隔（刻），默认60（约1秒）</param>
        /// <returns>是否可以触发</returns>
        public static bool CanTrigger(string eventKey, Pawn pawn = null, int intervalTicks = 60)
        {
            if (string.IsNullOrEmpty(eventKey))
                return false;

            int currentTick = GenTicks.TicksGame;

            // 全局事件节流（pawn 为 null）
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

            // Pawn 级事件节流
            if (!eventTriggerRecords.TryGetValue(eventKey, out var pawnRecords))
            {
                pawnRecords = [];
                eventTriggerRecords[eventKey] = pawnRecords;
            }

            if (pawnRecords.TryGetValue(pawn, out int lastTick) &&
                currentTick - lastTick < intervalTicks)
            {
                return false;
            }

            pawnRecords[pawn] = currentTick;
            return true;
        }

        /// <summary>
        /// 清理所有事件触发记录中的无效Pawn
        /// 建议定期调用（如每帧或每秒）以释放内存
        /// </summary>
        public static void CleanupEventRecords()
        {
            foreach (var kvp in eventTriggerRecords.ToList())
            {
                var eventType = kvp.Key;
                var pawnRecords = kvp.Value;

                var invalidPawns = pawnRecords.Keys
                    .Where(p => p == null || p.Dead || !p.Spawned || p.Map == null)
                    .ToList();

                foreach (var invalidPawn in invalidPawns)
                {
                    pawnRecords.Remove(invalidPawn);
                }
            }
        }

        #endregion

        // ================================================================
        // 第五部分：缓存生命周期管理（来自GameComponent_TraitCacheManager）
        // ================================================================

        #region 公共接口 - 缓存生命周期控制

        /// <summary>
        /// 使所有殖民地级缓存失效，下次查询时强制刷新
        /// 
        /// 调用时机：
        /// - 特性被添加/移除时
        /// - 角色加入/离开殖民地时
        /// </summary>
        public static void InvalidateColonyCache()
        {
            needsForcedColonyUpdate = true;
        }

        /// <summary>
        /// 清空所有缓存数据（完全重置）
        /// 
        /// 调用时机：
        /// - 游戏初始化完成时
        /// - 存档加载完成时
        /// - 游戏重新开始时
        /// </summary>
        public static void ClearAllCaches()
        {
            // 清空殖民地级缓存
            traitExistenceCache.Clear();
            hediffExistenceCache.Clear();
            lastColonyUpdateTick = -1;
            needsForcedColonyUpdate = false;

            // 清空Pawn级缓存
            pawnTraitCache.Clear();

            // 清空泛型值缓存
            genericValueCache.Clear();

            // 清空事件记录
            eventTriggerRecords.Clear();
            globalEventThrottle.Clear();
        }

        /// <summary>
        /// 清理所有缓存中无效的数据（死亡/销毁的Pawn等）
        /// 建议定期调用以保持内存整洁
        /// </summary>
        public static void CleanupInvalidData()
        {
            // 清理无效的Pawn级缓存
            var invalidPawns = pawnTraitCache.Keys
                .Where(p => p == null || p.Dead || !p.Spawned || p.Map == null)
                .ToList();

            foreach (var pawn in invalidPawns)
            {
                pawnTraitCache.Remove(pawn);
            }

            // 清理事件记录
            CleanupEventRecords();
        }

        /// <summary>
        /// 预热缓存 - 提前加载指定的数据到缓存中
        /// 适用于已知即将大量查询的场景（如战斗开始前）
        /// </summary>
        /// <param name="traitDefNames">要预热的特性列表</param>
        /// <param name="hediffDefNames">要预热的健康状态列表</param>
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

        /// <summary>
        /// 获取当前缓存的统计信息（用于调试和性能分析）
        /// </summary>
        /// <returns>格式化的统计信息字符串</returns>
        public static string GetStatistics()
        {
            return $"[QING_TraitCache] " +
                   $"殖民地特性缓存: {traitExistenceCache.Count}项 | " +
                   $"殖民地健康状态缓存: {hediffExistenceCache.Count}项 | " +
                   $"Pawn级缓存: {pawnTraitCache.Count}个Pawn | " +
                   $"泛型值缓存: {genericValueCache.Count}项 | " +
                   $"事件记录组: {eventTriggerRecords.Count}个 | " +
                   $"上次殖民地更新: {lastColonyUpdateTick}tick";
        }

        #endregion

        // ================================================================
        // 私有实现方法
        // ================================================================

        #region 私有方法 - 殖民地级缓存更新

        /// <summary>
        /// 确保殖民地级缓存是最新的
        /// </summary>
        private static void EnsureColonyCacheUpdated()
        {
            int currentTick = GenTicks.TicksGame;

            bool shouldUpdate = needsForcedColonyUpdate ||
                               lastColonyUpdateTick == -1 ||
                               currentTick >= lastColonyUpdateTick + COLONY_CACHE_INTERVAL;

            if (shouldUpdate)
                ForceUpdateColonyCaches();
        }

        /// <summary>
        /// 强制更新所有殖民地级缓存条目
        /// </summary>
        private static void ForceUpdateColonyCaches()
        {
            // 更新特性缓存
            if (traitExistenceCache.Count > 0)
            {
                var keys = traitExistenceCache.Keys.ToList();
                foreach (var key in keys)
                    traitExistenceCache[key] = CheckTraitExistenceInColony(key);
            }

            // 更新健康状态缓存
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

        /// <summary>
        /// 更新指定Pawn的特性缓存
        /// </summary>
        private static void UpdatePawnTraitCache(Pawn pawn, string traitDefName, bool hasTrait, int tick)
        {
            if (!pawnTraitCache.TryGetValue(pawn, out var cached))
            {
                cached = (new Dictionary<string, bool>(), tick);
                pawnTraitCache[pawn] = cached;
            }

            cached.traits[traitDefName] = hasTrait;
            pawnTraitCache[pawn] = (cached.traits, tick);
        }

        #endregion

        #region 私有方法 - 实际检查逻辑

        /// <summary>
        /// 实际检查殖民地中是否存在指定特性
        /// </summary>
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

        /// <summary>
        /// 实际检查殖民地中是否存在指定健康状态
        /// </summary>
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
                        if (pawn?.health?.hediffSet != null &&
                            pawn.health.hediffSet.GetFirstHediffOfDef(def) != null)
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
