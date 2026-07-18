using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{
    /// <summary>
    /// 特性健康状态扩展管理器（新框架 v3.0 — 事件驱动架构）
    /// 完全独立于旧框架，通过 GameComponent 实现事件驱动的条件检查
    /// 
    /// 架构说明：
    /// - Static/Draft/Weather/GameCondition/Kill 类别：由对应事件触发时检查，无需轮询
    /// - Radius 类别：由Pawn进出地图事件 + 定期刷新触发
    /// - Continuous 类别：使用低频兜底轮询（600Tick = 10秒）
    /// </summary>
    public partial class GameComponent_HediffExtension : GameComponent
    {
        public GameComponent_HediffExtension()
        {
        }

        public GameComponent_HediffExtension(Game _)
        {
        }
        /// <summary>
        /// 全局单例访问
        /// </summary>
        public static GameComponent_HediffExtension Instance { get; private set; }

        /// <summary>
        /// 所有活跃的运行时实例
        /// </summary>
        private List<TraitHediffRuntimeInstance> runtimeInstances = [];

        /// <summary>
        /// 运行时实例快速索引：Pawn → 该Pawn的所有实例集合
        /// 使用ConditionalWeakTable实现自动内存管理
        /// </summary>
        private ConditionalWeakTable<Pawn, HashSet<TraitHediffRuntimeInstance>> runtimeInstancesIndex = new();

        /// <summary>
        /// 公开访问所有活跃的运行时实例（只读）
        /// </summary>
        public List<TraitHediffRuntimeInstance> RuntimeInstances => runtimeInstances;

        /// <summary>
        /// 待注册的角色队列（用于游戏初始化阶段的延迟注册）
        /// </summary>
        private HashSet<Pawn> pendingPawns = [];

        // ========== 事件驱动架构：事件桶索引 ==========

        /// <summary>
        /// 事件桶索引：按条件类别分组实例引用
        /// Key: 条件类别, Value: 包含该类别配置的实例集合
        /// 用于事件触发时快速定位需要检查的实例，避免全量遍历
        /// </summary>
        private Dictionary<ConditionCategory, HashSet<TraitHediffRuntimeInstance>> eventBuckets;

        /// <summary>
        /// 兜底轮询间隔（Tick）— 仅用于Continuous和Radius类别的低频检查
        /// 600Tick = 10秒，平衡响应速度与性能
        /// </summary>
        private const int FallbackPollInterval = 600;

        /// <summary>
        /// 上次兜底轮询时间
        /// </summary>
        private int lastFallbackPollTick = 0;

        // ========== Map级别环境缓存（性能优化v3） ==========
        // 核心思想：太空环境、天气等是Map级别的状态，同一Map上的所有Pawn检测结果相同
        // 缓存Map级状态，从O(Pawn数)降为O(Map数)，大幅降低大场景检测开销

        /// <summary>
        /// Map太空环境状态缓存
        /// Key: Map实例, Value: 是否为太空/真空环境
        /// </summary>
        private Dictionary<Map, bool> mapSpaceStatusCache = new();

        /// <summary>
        /// Map天气状态缓存
        /// Key: Map实例, Value: 当前天气Def
        /// </summary>
        private Dictionary<Map, WeatherDef> mapWeatherCache = new();

        /// <summary>
        /// 环境缓存更新间隔（Tick）
        /// 60Tick = 1秒，平衡响应速度与性能
        /// </summary>
        private const int EnvironmentCacheUpdateInterval = 60;

        /// <summary>
        /// 上次环境缓存更新时间
        /// </summary>
        private int lastEnvironmentCacheUpdateTick = 0;

        /// <summary>
        /// 获取Map太空环境状态（从缓存读取）
        /// 所有Pawn共享Map级缓存，避免重复计算
        /// </summary>
        public static bool GetMapSpaceStatus(Map map)
        {
            if (map == null || Instance == null) return false;
            return Instance.mapSpaceStatusCache.TryGetValue(map, out bool isSpace) && isSpace;
        }

        /// <summary>
        /// 获取Map当前天气（从缓存读取）
        /// </summary>
        public static WeatherDef GetMapWeather(Map map)
        {
            if (map == null || Instance == null) return null;
            Instance.mapWeatherCache.TryGetValue(map, out WeatherDef weather);
            return weather;
        }

        /// <summary>
        /// 上次天气记录（用于检测天气变化事件）
        /// </summary>
        private WeatherDef lastWeatherDef;

        /// <summary>
        /// 能力赋予全面扫描间隔（Tick）
        /// </summary>
        private const int AbilityScanInterval = 600;

        /// <summary>
        /// 上次能力扫描时间
        /// </summary>
        private int lastAbilityScanTick = 0;

        /// <summary>
        /// 序列化/反序列化数据（用于存档支持）
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();

            Scribe_Collections.Look(ref runtimeInstances, "RuntimeInstances", LookMode.Deep);

            runtimeInstances ??= [];
            pendingPawns ??= [];
        }

        /// <summary>
        /// 每帧更新（v3.0 事件驱动版）
        /// 
        /// 执行策略：
        /// 1. 每60Tick: 检测新Spawn的Pawn + 缓存清理
        /// 2. 每600Tick: 兜底轮询(Continuous+Radius) + 能力扫描 + 天气变化检测
        /// 3. 其他类别(Draft/Weather/GameCond/Kill): 由外部事件钩子触发
        /// </summary>
        public override void GameComponentTick()
        {
            base.GameComponentTick();

            if (!GenTicks.IsTickInterval(60)) return;

            QING_TraitCache.CleanupInvalidData();

            // v3.0优化：新Pawn注册已改为事件驱动（SpawnSetup Postfix → RegisterSinglePawn）
            // 此处不再需要每60Tick全量扫描地图Pawn
            // 仅保留缓存清理和天气检测

            int currentTick = Find.TickManager.TicksGame;

            // 更新Map级别环境缓存（太空/天气）
            // 每60Tick更新一次，所有Pawn共享缓存，从O(Pawn数)降为O(Map数)
            if (currentTick - lastEnvironmentCacheUpdateTick >= EnvironmentCacheUpdateInterval)
            {
                lastEnvironmentCacheUpdateTick = currentTick;
                UpdateEnvironmentCache();

                // ✅ v3优化：同时清理检测器结果缓存
                // 避免长时间运行后缓存膨胀
                ConditionCheckerBase.CleanupResultCache();
            }

            // 定期能力扫描
            if (currentTick - lastAbilityScanTick >= AbilityScanInterval)
            {
                lastAbilityScanTick = currentTick;
                EnsureAllPawnAbilities();
            }

            if (RuntimeInstances == null)
            {
                runtimeInstances = [];
                return;
            }

            // 清理无效实例
            CleanupInvalidInstances(currentTick);

            // 天气变化检测 → 触发 Weather 桶
            DetectWeatherChange();

            // 兜底轮询：处理 Continuous + Radius + GameCondition 桶 + 世界Pawn扫描
            if (currentTick - lastFallbackPollTick >= FallbackPollInterval)
            {
                lastFallbackPollTick = currentTick;
                ProcessEventBucket(ConditionCategory.Continuous);
                ProcessEventBucket(ConditionCategory.Radius);
                ProcessEventBucket(ConditionCategory.GameCondition);
                // 世界Pawn（caravan角色）不经过SpawnSetup，需要定期兜底扫描
                ScanUnregisteredWorldPawns();
            }
        }

        #region 事件桶管理

        /// <summary>
        /// 初始化事件桶索引（在FinalizeInit/LoadedGame后调用）
        /// </summary>
        public void RebuildEventBuckets()
        {
            eventBuckets = [];
            foreach (var cat in Enum.GetValues(typeof(ConditionCategory)).Cast<ConditionCategory>())
            {
                eventBuckets[cat] = [];
            }

            if (runtimeInstances == null) return;

            foreach (var instance in runtimeInstances)
            {
                if (instance?.extension?.hediffApplications == null) continue;
                foreach (var config in instance.extension.hediffApplications)
                {
                    if (config?.hediffDef == null) continue;
                    var category = config.GetConditionCategory();
                    if (eventBuckets.TryGetValue(category, out var bucket))
                        bucket.Add(instance);
                }
            }
        }

        /// <summary>
        /// 将单个实例添加到事件桶中（CachePawn时调用）
        /// 同时对Static类配置立即执行一次Tick
        /// </summary>
        public void RegisterToEventBuckets(TraitHediffRuntimeInstance instance)
        {
            if (instance?.extension?.hediffApplications == null || eventBuckets == null) return;

            foreach (var config in instance.extension.hediffApplications)
            {
                if (config?.hediffDef == null) continue;
                var category = config.GetConditionCategory();
                if (eventBuckets.TryGetValue(category, out var bucket))
                    bucket.Add(instance);

                // Static类：注册时立即执行一次
                if (category == ConditionCategory.Static)
                {
                    try { instance.Tick(true, ConditionCategory.Static); }
                    catch (Exception ex) { Log.Error($"[QING_Traits] Static tick error: {ex.Message}"); }
                }
            }
        }

        /// <summary>
        /// 从所有事件桶中移除指定实例
        /// </summary>
        public void UnregisterFromEventBuckets(TraitHediffRuntimeInstance instance)
        {
            if (eventBuckets == null || instance == null) return;

            foreach (var bucket in eventBuckets.Values)
                bucket.Remove(instance);
        }

        /// <summary>
        /// 处理指定事件桶中的所有实例
        /// </summary>
        public void ProcessEventBucket(ConditionCategory category)
        {
            if (eventBuckets == null || !eventBuckets.TryGetValue(category, out var bucket) || bucket.Count == 0)
                return;

            foreach (var instance in bucket)
            {
                if (instance == null || instance.pawn == null || instance.pawn.Dead || instance.pawn.Destroyed) continue;

                try
                {
                    instance.Tick(false, category);
                }
                catch (Exception ex)
                {
                    Log.Error($"[QING_Traits] EventBucket({category}) error for {instance.pawn.LabelShort}: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// 外部调用入口：通知征召状态变化
        /// 由 Patch_事件监听器 的 Harmony Postfix 调用
        /// </summary>
        public static void OnDraftStateChanged(Pawn pawn)
        {
            var mgr = GetManager();
            if (mgr?.eventBuckets == null) return;

            // 只处理该Pawn在 Draft 桶中的实例
            if (mgr.eventBuckets.TryGetValue(ConditionCategory.Draft, out var bucket))
            {
                foreach (var inst in bucket)
                {
                    if (inst?.pawn != pawn) continue;
                    try { inst.Tick(false, ConditionCategory.Draft); }
                    catch (Exception ex) { Log.Error($"[QING_Traits] Draft event error: {ex.Message}"); }
                }
            }
        }

        /// <summary>
        /// 外部调用入口：通知击杀事件（已有NotifyKill的兼容封装）
        /// </summary>
        public static void OnKillEvent(Pawn killer, Pawn victim)
        {
            NotifyKill(killer, victim);
        }

        /// <summary>
        /// 外部调用入口：通知Pawn进入/离开地图（范围效果刷新）
        /// </summary>
        public static void OnPawnMapChanged(Pawn pawn)
        {
            var mgr = GetManager();
            if (mgr?.eventBuckets == null) return;

            if (mgr.eventBuckets.TryGetValue(ConditionCategory.Radius, out var bucket))
            {
                foreach (var inst in bucket)
                {
                    if (inst?.pawn != pawn) continue;
                    try { inst.Tick(true, ConditionCategory.Radius); }
                    catch (Exception ex) { Log.Error($"[QING_Traits] Radius map-change error: {ex.Message}"); }
                }
            }
        }

        #endregion

        #region Map级别环境缓存（性能优化v3）

        /// <summary>
        /// 更新所有Map的环境缓存（太空环境、天气等）
        /// 每60Tick调用一次，从O(Pawn数)降为O(Map数)
        /// 直接重建缓存，自动处理Map销毁/新增的情况
        /// </summary>
        private void UpdateEnvironmentCache()
        {
            if (Find.Maps == null) return;

            // 直接重建缓存（Map数量通常很少，重建开销可忽略）
            // 这样无需处理Map销毁的清理逻辑，更简洁可靠
            var newSpaceCache = new Dictionary<Map, bool>();
            var newWeatherCache = new Dictionary<Map, WeatherDef>();

            foreach (var map in Find.Maps)
            {
                if (map == null) continue;

                // 太空环境缓存（Odyssey DLC）
                if (ModsConfig.OdysseyActive && map.Biome != null)
                {
                    bool isSpace = map.Biome.inVacuum ||
                                   map.Biome.defName == "Space" ||
                                   map.Biome.defName == "Orbit";
                    newSpaceCache[map] = isSpace;
                }
                else
                {
                    newSpaceCache[map] = false;
                }

                // 天气缓存
                if (map.weatherManager != null)
                {
                    newWeatherCache[map] = map.weatherManager.curWeather;
                }
            }

            // 原子替换缓存
            mapSpaceStatusCache = newSpaceCache;
            mapWeatherCache = newWeatherCache;
        }

        #endregion

        #region 内部辅助

        /// <summary>
        /// 清理无效实例
        /// </summary>
        private void CleanupInvalidInstances(int currentTick)
        {
            for (int i = RuntimeInstances.Count - 1; i >= 0; i--)
            {
                var instance = RuntimeInstances[i];

                if (instance == null || instance?.pawn == null || instance.pawn.Dead || instance.pawn.Destroyed)
                {
                    RuntimeInstances.RemoveAt(i);
                    UnregisterFromEventBuckets(instance);

                    if (instance?.pawn != null && runtimeInstancesIndex.TryGetValue(instance.pawn, out var instances))
                    {
                        instances.Remove(instance);
                        if (instances.Count == 0)
                            runtimeInstancesIndex.Remove(instance.pawn);
                    }
                    continue;
                }
            }
        }

        /// <summary>
        /// 检测天气变化并触发 Weather 桶
        /// </summary>
        private void DetectWeatherChange()
        {
            if (eventBuckets == null) return;
            if (!eventBuckets.TryGetValue(ConditionCategory.Weather, out var bucket) || bucket.Count == 0) return;

            var currentMap = Find.CurrentMap;
            if (currentMap == null) return;

            var currentWeather = currentMap.weatherManager.curWeather;
            if (currentWeather != lastWeatherDef)
            {
                lastWeatherDef = currentWeather;
                ProcessEventBucket(ConditionCategory.Weather);
            }
        }

        #endregion
    }
}
