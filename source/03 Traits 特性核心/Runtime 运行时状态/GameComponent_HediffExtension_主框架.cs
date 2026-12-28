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

        // ========== 事件驱动架构：事件桶索引 ==========

        /// <summary>
        /// 事件桶索引：按条件类别分组实例引用
        /// Key: 条件类别, Value: 包含该类别配置的实例集合
        /// 用于事件触发时快速定位需要检查的实例，避免全量遍历
        /// </summary>
        private Dictionary<ConditionCategory, HashSet<TraitHediffRuntimeInstance>> eventBuckets;
        private readonly HashSet<TraitHediffRuntimeInstance> polledInstances = [];
        /// <summary>
        /// 兜底轮询间隔（Tick）
        /// 用于处理 Continuous / Radius / GameCondition 桶的常规检查
        /// 
        /// 注意：每个实例内部还有 ShouldCheckEffect 的 60/180 tick 节流，
        /// 因此缩短此间隔只会降低"最坏情况延迟"，不会显著增加性能开销
        /// 原值 600 tick（10秒）导致体感上像"卡 bug"，现调整为 60 tick（1秒）
        /// </summary>
        private const int FallbackPollInterval = 60;

        /// <summary>
        /// 所有ConditionCategory值（缓存数组，避免Enum.GetValues每调用分配）
        /// </summary>
        private static readonly ConditionCategory[] AllConditionCategories =
            (ConditionCategory[])Enum.GetValues(typeof(ConditionCategory));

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
        private readonly Dictionary<Map, bool> mapSpaceStatusCache = new();

        /// <summary>
        /// Map天气状态缓存
        /// Key: Map实例, Value: 当前天气Def
        /// </summary>
        private readonly Dictionary<Map, WeatherDef> mapWeatherCache = new();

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
            if (map == null) return false;
            return Instance != null && Instance.mapSpaceStatusCache.TryGetValue(map, out bool isSpace)
                ? isSpace : IsSpaceMap(map);
        }

        /// <summary>
        /// 获取Map当前天气（从缓存读取）
        /// </summary>
        public static WeatherDef GetMapWeather(Map map)
        {
            if (map == null) return null;
            return Instance != null && Instance.mapWeatherCache.TryGetValue(map, out var weather)
                ? weather : map.weatherManager?.curWeather;
        }

        /// <summary>
        /// 上次天气记录（用于检测天气变化事件）
        /// </summary>
        private WeatherDef lastWeatherDef;

        /// <summary>
        /// 序列化/反序列化数据（用于存档支持）
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();

            // 保存时仅过滤序列化快照，保留运行索引，死亡事件仍须释放共享范围来源。
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                var saved = runtimeInstances;
                if (saved.Exists(static instance => instance?.pawn is not { Dead: false, Destroyed: false }))
                    saved = saved.FindAll(static instance => instance?.pawn is { Dead: false, Destroyed: false });
                Scribe_Collections.Look(ref saved, "RuntimeInstances", LookMode.Deep);
                return;
            }
            Scribe_Collections.Look(ref runtimeInstances, "RuntimeInstances", LookMode.Deep);

            runtimeInstances ??= [];
        }

        #region 统一调度器入口

        /// <summary>
        /// 由 UnifiedTickScheduler 每60tick调用
        /// 替代原来的 GameComponentTick
        /// </summary>
        public static void DoTick()
        {
            Current.Game?.GetComponent<GameComponent_HediffExtension>()?.DoTickInternal();
        }

        #endregion

        /// <summary>
        /// 内部Tick逻辑（从 GameComponentTick 抽取）
        /// </summary>
        private void DoTickInternal()
        {
            // 作用域覆盖整次调度，包括提前返回和异常退出。
            using var sample = QING_Traits.PerfMonitor.Measure(QING_Traits.PerfModule.Hediff);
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
            if (checkQueue.Count != 0 && fullCheckBatchDepth == 0)
                FlushTraitChanges();
                ConditionCheckerBase.CleanupResultCache();
            }

            // 事件脏集合：只处理发生了特性变化的 Pawn。
            ProcessDirtyPawnAbilities();

            // 定期全图兜底（覆盖绕过事件直接改特性的情况），600t 内分 10 批轮转。
            ProcessAbilityFallbackRotation(currentTick);

            if (RuntimeInstances == null)
            {
                runtimeInstances = [];
                return;
            }

            // 清理无效实例
            CleanupInvalidInstances(currentTick);

            // 天气变化检测 → 触发 Weather 桶
            DetectWeatherChange();

            // 兜底轮询：处理 Continuous + Radius + GameCondition 桶
            // 注：原 ScanUnregisteredWorldPawns 世界Pawn兜底扫描已移除——
            //     全局离图冻结闸门生效后，离图角色一律不挂载，回图由 SpawnSetup 事件负责
            if (currentTick - lastFallbackPollTick >= FallbackPollInterval)
            {
                lastFallbackPollTick = currentTick;
                // 同时属于多个轮询桶的实例每轮仅执行一次，事件触发仍独立响应。
                foreach (var instance in polledInstances)
                {
                    try { instance.TickPolled(); }
                    catch (Exception ex) { LogUtil.Error($"Hediff poll error for {instance.pawn?.LabelShort}: {ex}"); }
                }
            }
        }

        #region 事件桶管理

        /// <summary>
        /// 初始化事件桶索引（在FinalizeInit/LoadedGame后调用）
        /// </summary>
        public void RebuildEventBuckets()
        {
            eventBuckets = [];
            for (int i = 0; i < AllConditionCategories.Length; i++)
            {
                eventBuckets[AllConditionCategories[i]] = [];
            }

            colonyDependents.Clear();
            unknownDependencies.Clear();
            polledInstances.Clear();
            foreach (var instance in runtimeInstances)
                IndexInstance(instance);
        }

        public void RegisterToEventBuckets(TraitHediffRuntimeInstance instance)
        {
            if (IndexInstance(instance))
            {
                try { instance.Tick(true, ConditionCategory.Static); }
                catch (Exception ex) { LogUtil.Error($"Static tick error: {ex}"); }
            }
        }

        private bool IndexInstance(TraitHediffRuntimeInstance instance)
        {
            if (instance?.extension?.hediffApplications == null || eventBuckets == null) return false;
            bool hasStatic = false;

            foreach (var config in instance.extension.hediffApplications)
            {
                if (config?.hediffDef == null) continue;
                IndexDependencies(instance, config);
                var categories = config.GetAllConditionCategories();
                foreach (var category in categories)
                {
                    if (eventBuckets.TryGetValue(category, out var bucket))
                        bucket.Add(instance);
                }
                if (TraitHediffRuntimeInstance.NeedsPolling(categories))
                    polledInstances.Add(instance);
                hasStatic |= categories.Contains(ConditionCategory.Static);
            }
            return hasStatic;
        }

        /// <summary>
        /// 从所有事件桶中移除指定实例
        /// </summary>
        public void UnregisterFromEventBuckets(TraitHediffRuntimeInstance instance)
        {
            if (eventBuckets == null || instance == null) return;
            polledInstances.Remove(instance);
            unknownDependencies.Remove(instance);
            foreach (var dependents in colonyDependents.Values)
                dependents.Remove(instance);
            foreach (var bucket in eventBuckets.Values)
                bucket.Remove(instance);
        }

        /// <summary>
        /// 处理指定事件桶中的所有实例
        /// </summary>
        /// <param name="category">条件类别</param>
        /// <param name="isForced">是否强制检查（跳过检查间隔）</param>
        public void ProcessEventBucket(ConditionCategory category, bool isForced = false)
        {
            if (eventBuckets == null || !eventBuckets.TryGetValue(category, out var bucket) || bucket.Count == 0)
                return;

            foreach (var instance in bucket)
            {
                if (instance == null || instance.pawn == null || instance.pawn.Dead || instance.pawn.Destroyed) continue;

                // ✅ 全局离图冻结：不在任何地图上的角色直接跳过（不挂载/不刷新/不移除）
                if (!instance.pawn.IsMountActive()) continue;

                try
                {
                    instance.Tick(isForced, category);
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"EventBucket({category}) error for {instance.pawn.LabelShort}: {ex}");
                }
            }
        }

        // ========== 显式批量刷新合并（性能优化） ==========

        /// <summary>
        /// 批量作用域嵌套深度。大于 0 时，TriggerFullHediffCheck 只登记待刷新，
        /// 避免批量增删特性时每个特性都触发一次 O(实例数) 的全量扫描。
        /// </summary>
        private static int fullCheckBatchDepth;

        /// <summary>
        /// 批量作用域内是否已有待执行的全量刷新
        /// </summary>
        private static bool fullCheckPending;

        /// <summary>
        /// 嵌套批量操作结束时统一处理去重后的依赖。注册、注销和本地清理仍立即执行。
        /// </summary>
        public struct FullHediffCheckBatchScope : IDisposable
        {
            private bool active;

            internal FullHediffCheckBatchScope(bool active)
            {
                this.active = active;
            }

            public void Dispose()
            {
                if (!active) return;
                active = false;
                EndFullCheckBatch();
            }
        }

        /// <summary>
        /// 进入批量刷新作用域。请配合 using 使用，确保异常时也能退出并补做刷新。
        /// </summary>
        public static FullHediffCheckBatchScope BeginFullCheckBatch()
        {
            fullCheckBatchDepth++;
            return new FullHediffCheckBatchScope(active: true);
        }

        private static void EndFullCheckBatch()
        {
            if (fullCheckBatchDepth <= 0) return;

            fullCheckBatchDepth--;
            if (fullCheckBatchDepth != 0) return;
            using var batchSample = PerfMonitor.Measure(PerfModule.BatchFlush);
            if (fullCheckPending)
            {
                fullCheckPending = false;
                TriggerFullHediffCheck();
            }
            else
                GetManager()?.FlushTraitChanges();
        }

        /// <summary>
        /// 触发全量健康状态检查（公共静态接口）
        /// 用于生命周期清理、未初始化索引或无法解析的外部检测器。
        /// </summary>
        public static void TriggerFullHediffCheck()
        {
            // 所有触发方统一在这里失效一次。即使刚移除了最后一个实例，
            // 也不能因为下方早退让其他殖民地查询继续使用旧值。
            QING_TraitCache.InvalidateColonyCache();

            // 批量作用域内先记账，等最外层作用域退出时统一扫描一次。
            if (fullCheckBatchDepth > 0)
            {
                fullCheckPending = true;
                return;
            }

            var mgr = GetManager();
            if (mgr?.RuntimeInstances == null || mgr.RuntimeInstances.Count == 0) return;

            // 仅统计实际发起的全量扫描，不包含空实例集合的缓存失效。
            using var sample = QING_Traits.PerfMonitor.Measure(QING_Traits.PerfModule.FullCheck);
            QING_Traits.PerfMonitor.Add(QING_Traits.PerfCounter.FullChecks);

            foreach (var instance in mgr.RuntimeInstances)
                mgr.QueueCheck(instance);
            mgr.FlushTraitChanges();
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
                    // 修复：使用强制模式，确保征召状态变化时立即响应
                    // 非强制模式受检查间隔限制（60/180 tick），会导致快速征召/取消征召时状态残留
                    try { inst.Tick(true, ConditionCategory.Draft); }
                    catch (Exception ex) { LogUtil.Error($"Draft event error: {ex}"); }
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
                    catch (Exception ex) { LogUtil.Error($"Radius map-change error: {ex}"); }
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
            mapSpaceStatusCache.Clear();
            mapWeatherCache.Clear();
            if (Find.Maps == null) return;
            foreach (var map in Find.Maps)
            {
                if (map == null) continue;
                mapSpaceStatusCache[map] = IsSpaceMap(map);
                if (map.weatherManager != null)
                    mapWeatherCache[map] = map.weatherManager.curWeather;
            }
        }

        private static class Sos2SpaceBiome
        {
            internal static readonly BiomeDef? Value = ModsConfig.IsActive("kentington.saveourship2")
                ? DefDatabase<BiomeDef>.GetNamedSilentFail("OuterSpaceBiome")
                : null;
        }

        private static bool IsSpaceMap(Map map)
        {
            var biome = map.Biome;
            return ModsConfig.OdysseyActive && biome != null &&
                (biome.inVacuum || biome.defName is "Space" or "Orbit" || biome == Sos2SpaceBiome.Value);
        }

        #endregion

        #region 内部辅助

        /// <summary>
        /// 清理无效实例
        /// 修复：当角色死亡/销毁时，触发全量检查通知其他依赖殖民地特性的角色重新评估条件
        /// </summary>
        private void CleanupInvalidInstances(int currentTick)
        {
            bool anyRemoved = false;

            for (int i = RuntimeInstances.Count - 1; i >= 0; i--)
            {
                var instance = RuntimeInstances[i];

                if (instance == null || instance?.pawn == null || instance.pawn.Dead || instance.pawn.Destroyed)
                {
                    if (instance?.pawn != null)
                        instance.OnPawnDeath();
                    RuntimeInstances.RemoveAt(i);
                    UnregisterFromEventBuckets(instance);

                    if (instance?.pawn != null && runtimeInstancesIndex.TryGetValue(instance.pawn, out var instances))
                    {
                        instances.Remove(instance);
                        if (instances.Count == 0)
                            runtimeInstancesIndex.Remove(instance.pawn);
                    }
                    anyRemoved = true;
                    continue;
                }
            }

            // 当有实例因角色死亡/销毁被移除时，通知所有其他角色重新检查殖民地级条件
            // 例如：亢进代谢角色死亡后，休眠代谢角色应立即失去 Hypermetabolism 状态
            if (anyRemoved)
            {
                TriggerFullHediffCheck();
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
                // 修复：使用强制模式，确保天气变化时立即响应
                // 非强制模式受检查间隔限制，会导致天气变化后状态不能立即更新
                ProcessEventBucket(ConditionCategory.Weather, isForced: true);
            }
        }

        #endregion
    }
}
