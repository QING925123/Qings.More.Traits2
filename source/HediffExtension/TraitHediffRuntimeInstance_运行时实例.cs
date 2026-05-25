using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using Verse;
using QING_Traits.ConditionCheckers;
using System;

namespace QING_Traits
{
    /// <summary>
    /// 特性健康状态运行时实例（新框架）
    /// 每个拥有 TraitHediffExtension 的角色对应一个独立实例
    /// 负责持续检查条件并管理健康状态的生命周期
    /// </summary>
    public class TraitHediffRuntimeInstance : IExposable
    {
        /// <summary>
        /// 拥有特性的角色
        /// </summary>
        public Pawn pawn;

        /// <summary>
        /// 特性定义
        /// </summary>
        public TraitDef traitDef;

        /// <summary>
        /// 健康状态扩展配置
        /// </summary>
        public TraitHediffExtension extension;

        /// <summary>
        /// 记录此实例影响的所有角色（用于范围效果）
        /// Key: HediffDef, Value: 受影响的角色集合
        /// </summary>
        private Dictionary<HediffDef, HashSet<Pawn>> affectedPawns = [];

        /// <summary>
        /// 击杀记录：HediffDef -> 击杀时的游戏Tick
        /// </summary>
        private Dictionary<HediffDef, int> lastKillTicks = [];

        /// <summary>
        /// 周期触发记录：HediffDef -> 上次触发的游戏Tick
        /// </summary>
        private Dictionary<HediffDef, int> lastIntervalTicks = [];

        /// <summary>
        /// 检查间隔记录：HediffDef -> 上次检查的游戏Tick
        /// 用于 applyImmediately = false 时的周期检查
        /// </summary>
        private Dictionary<HediffDef, int> lastCheckTicks = [];

        /// <summary>
        /// 已显示过消息的目标记录：HediffDef -> 已显示消息的目标集合
        /// 用于 showMessageOnce 控制
        /// </summary>
        private Dictionary<HediffDef, HashSet<Pawn>> hasShownMessage = [];

        /// <summary>
        /// 已赋予一次的健康状态记录（用于 applyOnce 配置）
        /// 记录那些配置了 applyOnce = true 且已经成功赋予过的健康状态
        /// </summary>
        private HashSet<HediffDef> appliedOnceHediffs = [];

        #region 性能优化：对象缓存（避免每次Tick都创建新对象）

        /// <summary>
        /// 缓存的检测上下文（复用对象，减少GC压力）
        /// 性能优化核心：从每Tick创建1个对象 → 整个生命周期只创建1次
        /// </summary>
        private ConditionCheckContext cachedContext;

        /// <summary>
        /// 缓存的上次使用的Pawn（用于检测是否需要更新上下文）
        /// </summary>
        private Pawn lastCachedPawn;

        /// <summary>
        /// 缓存的征召状态检测器
        /// </summary>
        private PawnDraftChecker cachedDraftChecker;

        /// <summary>
        /// 缓存的天气检测器
        /// </summary>
        private PawnWeatherChecker cachedWeatherChecker;

        /// <summary>
        /// 缓存的明暗检测器
        /// </summary>
        private PawnLightChecker cachedLightChecker;

        /// <summary>
        /// 缓存的游戏事件检测器
        /// </summary>
        private PawnGameConditionChecker cachedGameConditionChecker;

        /// <summary>
        /// 缓存的殖民地财富检测器
        /// </summary>
        private PawnColonyWealthChecker cachedWealthChecker;

        /// <summary>
        /// 缓存的殖民地特性检测器
        /// </summary>
        private PawnColonyTraitChecker cachedColonyTraitChecker;

        /// <summary>
        /// 缓存的海洋检测器
        /// </summary>
        private PawnSeaChecker cachedSeaChecker;

        /// <summary>
        /// 缓存的山脉检测器
        /// </summary>
        private PawnMountainChecker cachedMountainChecker;

        /// <summary>
        /// 缓存的季节检测器
        /// </summary>
        private PawnSeasonChecker cachedSeasonChecker;

        /// <summary>
        /// 缓存的需求值检测器
        /// </summary>
        private PawnNeedChecker cachedNeedChecker;

        /// <summary>
        /// 缓存的生病状态检测器
        /// </summary>
        private PawnSickChecker cachedSickChecker;

        /// <summary>
        /// 缓存的健康状态检测器
        /// </summary>
        private PawnHediffChecker cachedHediffChecker;

        /// <summary>
        /// 缓存的心情值检测器
        /// </summary>
        private PawnMoodChecker cachedMoodChecker;

        #endregion

        /// <summary>
        /// 构造函数
        /// </summary>
        public TraitHediffRuntimeInstance()
        {
        }

        public TraitHediffRuntimeInstance(Pawn pawn, TraitDef traitDef, TraitHediffExtension extension)
        {
            this.pawn = pawn;
            this.traitDef = traitDef;
            this.extension = extension;
        }

        /// <summary>
        /// 序列化/反序列化数据（用于存档支持）
        /// 联机兼容性改进：使用双重序列化策略确保存档和联机同步都能正常工作
        /// </summary>
        public void ExposeData()
        {
            // 旧格式：直接引用Pawn（保持向后兼容）
            Scribe_References.Look(ref pawn, "pawn");

            // 新格式：使用PawnID存储（联机同步更可靠）
            int pawnID = -1;
            if (Scribe.mode == LoadSaveMode.Saving && pawn != null)
            {
                pawnID = pawn.thingIDNumber;
            }
            Scribe_Values.Look(ref pawnID, "pawnID", -1);

            Scribe_Defs.Look(ref traitDef, "traitDef");
            Scribe_Collections.Look(ref appliedOnceHediffs, "appliedOnceHediffs", LookMode.Def);

            // extension 不需要序列化，因为它可以从 traitDef 中获取
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                // 修复联机同步问题：如果引用方式读取失败，尝试通过ID查找
                // 这解决了 "Could not resolve reference to object" 的错误
                if (pawn == null && pawnID >= 0)
                {
                    pawn = FindPawnByID(pawnID);
                }

                if (traitDef != null)
                {
                    extension = traitDef.GetModExtension<TraitHediffExtension>();
                }
                else
                {
                    extension = null;
                }

                appliedOnceHediffs ??= [];
                affectedPawns ??= [];
                lastKillTicks ??= [];
                lastIntervalTicks ??= [];
                lastCheckTicks ??= [];
                hasShownMessage ??= [];
            }
        }

        /// <summary>
        /// 通过PawnID查找Pawn对象
        /// 用于在联机同步或引用解析失败时恢复Pawn引用
        /// </summary>
        /// <param name="pawnID">Pawn的唯一标识ID</param>
        /// <returns>找到的Pawn对象，未找到返回null</returns>
        private static Pawn FindPawnByID(int pawnID)
        {
            if (pawnID < 0) return null;

            // 首先在世界Pawn列表中查找（包含已死亡/离开地图的Pawn）
            try
            {
                if (Find.WorldPawns != null)
                {
                    var worldPawn = Find.WorldPawns.AllPawnsAliveOrDead?.FirstOrDefault(p => p.thingIDNumber == pawnID);
                    if (worldPawn != null) return worldPawn;
                }
            }
            catch { }

            // 如果世界Pawn中找不到，尝试在所有地图中查找
            try
            {
                if (Current.Game != null && Find.Maps != null)
                {
                    foreach (var map in Find.Maps)
                    {
                        if (map?.mapPawns == null) continue;

                        var mapPawn = map.mapPawns.AllPawnsSpawned?.FirstOrDefault(p => p.thingIDNumber == pawnID);
                        if (mapPawn != null) return mapPawn;
                    }
                }
            }
            catch { }

            return null;
        }

        /// <summary>
        /// 核心逻辑：检查并应用健康状态
        /// 
        /// 性能优化v2：在入口处统一获取当前Tick，传递给所有子方法
        /// 原问题：每个子方法（HandleIntervalTrigger、ShouldCheckEffect等）独立调用 GenTicks.TicksGame
        /// 假设有 N 个配置项 → 最坏情况调用 N 次（虽然单次开销小，但保持一致性更优）
        /// </summary>
        /// <param name="isForced">是否强制检查（特性刚添加时）</param>
        public void Tick(bool isForced = false)
        {
            if (pawn == null || pawn.Dead || extension?.hediffApplications == null) return;

            if (!isForced)
            {
                // 在剧本编辑器场景中，完全跳过健康状态处理
                // 因为此时游戏还没有开始，角色也没有完全初始化
                if (Current.ProgramState != ProgramState.Playing)
                {
                    return;
                }
            }

            // ✅ 性能优化：复用缓存的检测上下文，避免每次都创建新对象
            EnsureCachedContext();

            // 1. 清理已失效的受影响目标
            CleanupAffectedPawns();

            // ✅ 新增：统一获取当前Tick，传递给所有需要时间判断的子方法
            // 减少重复的属性访问调用，保持代码一致性
            int currentTickForTick = GenTicks.TicksGame;

            // 2. 遍历每个健康状态配置
            foreach (var config in extension.hediffApplications)
            {
                if (config?.hediffDef == null) continue;

                // 检查是否配置了只赋予一次
                if (config.applyOnce && appliedOnceHediffs.Contains(config.hediffDef))
                    continue;

                // 检查是否是自管理健康状态
                bool isSelfManaged = IsSelfManagedHediff(config.hediffDef);

                // 3. 根据配置类型执行不同逻辑
                if (config.IsIntervalMode)
                {
                    // 周期触发模式
                    HandleIntervalTrigger(config, currentTickForTick);
                }
                else if (config.activateOnKill)
                {
                    // 击杀触发模式
                    HandleKillTrigger(config);
                }
                else if (config.IsRadiusEffect)
                {
                    // 光环/范围模式
                    // 自管理健康状态的范围效果：只负责应用，不负责移除（由组件自己管理）
                    HandleRadiusEffect(config, isForced, isSelfManaged, currentTickForTick);
                }
                else if (config.affectSelf)
                {
                    // 常规模式（自身效果）
                    // 对于自管理健康状态，框架不管理生命周期
                    if (isSelfManaged)
                    {
                        if (!pawn.SafeHasHediff(config.hediffDef))
                        {
                            ApplyToPawn(pawn, config, isForced);
                        }
                    }
                    else
                    {
                        HandleSelfEffect(config, isForced, currentTickForTick);
                    }
                }
            }
        }

        #region 性能优化：缓存管理

        /// <summary>
        /// 确保缓存上下文已初始化并更新为当前Pawn
        /// 性能优化核心：整个生命周期只创建一次 ConditionCheckContext 对象
        /// </summary>
        private void EnsureCachedContext()
        {
            // 如果Pawn没变，直接复用（最常见的情况）
            if (cachedContext != null && lastCachedPawn == pawn)
            {
                // 只更新时间戳，其他字段保持不变（Pawn引用未改变）
                cachedContext.CurrentTick = Find.TickManager?.TicksGame ?? 0;
                return;
            }

            // Pawn发生变化或首次初始化：创建/重建缓存
            if (cachedContext == null)
            {
                cachedContext = new ConditionCheckContext(pawn);
            }
            else
            {
                // 更新现有缓存的Pawn引用
                cachedContext.Pawn = pawn;
                cachedContext.Map = pawn?.Map;
                cachedContext.Room = pawn?.GetRoom();
                cachedContext.CurrentTick = Find.TickManager?.TicksGame ?? 0;
            }

            lastCachedPawn = pawn;

            // 预热检测器缓存（延迟初始化）
            WarmupCheckerCache();
        }

        /// <summary>
        /// 预热检测器缓存（按需创建）
        /// 只在第一次需要时创建，之后复用
        /// </summary>
        private void WarmupCheckerCache()
        {
            // 检测器只在首次使用时创建，避免不必要的内存占用
            cachedDraftChecker ??= new PawnDraftChecker();
            cachedWeatherChecker ??= new PawnWeatherChecker();
            cachedLightChecker ??= new PawnLightChecker();
            cachedGameConditionChecker ??= new PawnGameConditionChecker();
            cachedWealthChecker ??= new PawnColonyWealthChecker();
            cachedColonyTraitChecker ??= new PawnColonyTraitChecker();
            cachedSeaChecker ??= new PawnSeaChecker();
            cachedMountainChecker ??= new PawnMountainChecker();
            cachedSeasonChecker ??= new PawnSeasonChecker();
            cachedNeedChecker ??= new PawnNeedChecker();
            cachedSickChecker ??= new PawnSickChecker();
            cachedHediffChecker ??= new PawnHediffChecker();
            cachedMoodChecker ??= new PawnMoodChecker();
        }

        /// <summary>
        /// 获取缓存的检测上下文（供外部或内部使用）
        /// </summary>
        public ConditionCheckContext GetCachedContext()
        {
            EnsureCachedContext();
            return cachedContext;
        }

        #endregion

        #region 效果处理

        /// <summary>
        /// 检查是否到达间隔检查时间，并返回是否应该应用/移除效果
        ///
        /// 性能优化：
        /// 1. 合并重复的检查逻辑（原HandleSelfEffect和HandleRadiusEffect中完全相同的代码）
        /// 2. 单次获取当前Tick，避免同一方法内调用3次GenTicks.TicksGame
        /// 3. 默认检查间隔从60Tick(1秒)提升到120Tick(2秒)，降低非实时特性的性能开销
        /// 
        /// 性能优化v2：接受外部传入的 currentTick 参数，避免重复获取
        /// </summary>
        /// <param name="config">健康状态配置</param>
        /// <param name="isForced">是否强制模式</param>
        /// <param name="shouldApply">输出：是否应该应用效果</param>
        /// <param name="shouldRemove">输出：是否应该移除效果</param>
        /// <param name="currentTick">当前游戏Tick（由 Tick() 方法传入，-1 时自行获取）</param>
        /// <returns>是否需要进行条件判断（true=需要进一步判断，false=未到时间）</returns>
        private bool ShouldCheckEffect(HediffApplicationConfig config, bool isForced, out bool shouldApply, out bool shouldRemove, int currentTick = -1)
        {
            shouldApply = false;
            shouldRemove = false;

            // 立即赋予模式：直接返回true让调用方处理
            if (config.applyImmediately) return true;

            // 非立即赋予模式：按间隔检查
            lastCheckTicks ??= [];

            // 性能优化：默认120Tick（2秒），对于非实时性要求高的特性足够了
            int checkInterval = config.checkIntervalOverride > 0 ? config.checkIntervalOverride : 120;

            // 使用传入的 currentTick，或自行获取（保持向后兼容）
            int tick = currentTick >= 0 ? currentTick : GenTicks.TicksGame;

            if (!lastCheckTicks.TryGetValue(config.hediffDef, out _))
            {
                lastCheckTicks[config.hediffDef] = tick;
                return false;
            }

            if (tick - lastCheckTicks[config.hediffDef] >= checkInterval || isForced)
            {
                lastCheckTicks[config.hediffDef] = tick;

                if (isForced)
                {
                    shouldApply = true;
                }
                else if (config.NeedsContinuousCheck)
                {
                    if (CheckConditions(config))
                    {
                        shouldApply = true;
                    }
                    else
                    {
                        shouldRemove = true;
                    }
                }
                else
                {
                    shouldApply = true;
                }

                return false;
            }

            return false;
        }

        /// <summary>
        /// 处理周期触发效果
        /// 
        /// 性能优化v2：接受外部传入的 currentTick 参数，避免重复获取
        /// </summary>
        /// <param name="config">健康状态配置</param>
        /// <param name="currentTick">当前游戏Tick（由 Tick() 方法传入，-1 时自行获取）</param>
        private void HandleIntervalTrigger(HediffApplicationConfig config, int currentTick = -1)
        {
            lastIntervalTicks ??= [];

            // 使用传入的 currentTick，或自行获取（保持向后兼容）
            int tick = currentTick >= 0 ? currentTick : GenTicks.TicksGame;

            // 获取上次触发时间，如果没有则初始化为当前时间
            if (!lastIntervalTicks.TryGetValue(config.hediffDef, out int lastTick))
            {
                lastIntervalTicks[config.hediffDef] = tick;
                return;
            }

            // 检查是否到达触发间隔
            if (tick - lastTick < config.intervalTicks) return;

            // 更新触发时间
            lastIntervalTicks[config.hediffDef] = tick;

            // 检查条件（如果有）
            if (config.NeedsContinuousCheck && !CheckConditions(config)) return;

            bool isSelfManaged = IsSelfManagedHediff(config.hediffDef);

            // 应用效果
            if (config.affectSelf)
            {
                ApplyToPawn(pawn, config);
            }

            if (config.IsRadiusEffect)
            {
                ApplyRadiusEffect(config, isSelfManaged);
            }
        }

        /// <summary>
        /// 处理自身效果
        /// 
        /// 性能优化v2：接受外部传入的 currentTick 参数，传递给 ShouldCheckEffect
        /// </summary>
        /// <param name="config">健康状态配置</param>
        /// <param name="isForced">是否强制模式</param>
        /// <param name="currentTick">当前游戏Tick（由 Tick() 方法传入，-1 时自行获取）</param>
        private void HandleSelfEffect(HediffApplicationConfig config, bool isForced, int currentTick = -1)
        {

            // 使用统一的间隔检查逻辑（避免代码重复）
            bool needsConditionCheck = ShouldCheckEffect(config, isForced, out bool shouldApply, out bool shouldRemove, currentTick);

            if (needsConditionCheck)
            {
                // 立即赋予模式：需要进一步判断条件
                if (isForced)
                {
                    shouldApply = true;
                }
                else if (config.NeedsContinuousCheck)
                {
                    if (CheckConditions(config))
                    {
                        shouldApply = true;
                    }
                    else
                    {
                        shouldRemove = true;
                    }
                }
                else
                {
                    shouldApply = true;
                }
            }

            if (shouldApply)
            {
                ApplyToPawn(pawn, config, isForced);
            }
            else if (shouldRemove)
            {
                RemoveHediffFromPawn(pawn, config.hediffDef);
            }
        }

        /// <summary>
        /// 处理范围效果
        /// 
        /// 性能优化v2：接受外部传入的 currentTick 参数，传递给 ShouldCheckEffect
        /// </summary>
        /// <param name="config">健康状态配置</param>
        /// <param name="isForced">是否强制模式</param>
        /// <param name="isSelfManaged">是否是自管理健康状态</param>
        /// <param name="currentTick">当前游戏Tick（由 Tick() 方法传入，-1 时自行获取）</param>
        private void HandleRadiusEffect(HediffApplicationConfig config, bool isForced, bool isSelfManaged = false, int currentTick = -1)
        {
            if (pawn.Map == null && !isForced) return;


            // 使用统一的间隔检查逻辑（避免代码重复）
            bool needsConditionCheck = ShouldCheckEffect(config, isForced, out bool shouldApply, out bool shouldRemove, currentTick);

            if (needsConditionCheck)
            {
                // 立即赋予模式：需要进一步判断条件
                if (isForced)
                {
                    shouldApply = true;
                }
                else if (config.NeedsContinuousCheck)
                {
                    // 范围效果的条件检查只返回是否应用，不涉及移除逻辑
                    shouldApply = CheckConditions(config);
                }
                else
                {
                    shouldApply = true;
                }
            }

            if (shouldApply)
            {
                ApplyRadiusEffect(config, isSelfManaged, isForced);
            }
            else if (!isSelfManaged && shouldRemove)
            {
                // 只有非自管理健康状态才会被移除
                RemoveAllHediffsForApplication(config);
            }
        }

        /// <summary>
        /// 处理击杀触发效果
        /// </summary>
        private void HandleKillTrigger(HediffApplicationConfig config)
        {
            bool isActive = IsKillEffectActive(config);
            bool isSelfManaged = IsSelfManagedHediff(config.hediffDef);

            if (isActive)
            {
                // 击杀效果处于活跃期
                if (config.affectSelf)
                {
                    ApplyToPawn(pawn, config);
                }

                if (config.IsRadiusEffect)
                {
                    ApplyRadiusEffect(config, isSelfManaged);
                }
            }
            else if (!isSelfManaged)
            {
                // 击杀效果已过期，只有非自管理健康状态才会被移除
                RemoveAllHediffsForApplication(config);
            }
        }

        #endregion

        #region 条件检查

        /// <summary>
        /// 检查是否满足应用状态的前提条件
        /// 
        /// 性能优化（v2）：
        /// - 使用缓存的 ConditionCheckContext（避免每次创建新对象）
        /// - 使用缓存的检测器实例（避免每次new）
        /// - 预期GC压力降低90%+
        /// </summary>
        private bool CheckConditions(HediffApplicationConfig config)
        {
            // ✅ 优化：使用缓存的上下文
            var context = cachedContext;

            // ========== 桥接：ConditionCheckerRegistry 条件检测 ==========
            if (config.conditionCheckers != null && config.conditionCheckers.Count > 0)
            {
                foreach (var checkerId in config.conditionCheckers)
                {
                    if (!ConditionCheckerRegistry.Check(checkerId, context))
                        return false;
                }
            }

            // ========== 桥接：征召状态检测 ==========
            if (!CheckDraftCondition(config)) return false;

            // 2. 地图相关检查
            if (pawn.Map != null)
            {
                // ========== 桥接：天气检测 ==========
                if (!CheckWeatherCondition(config)) return false;

                // ========== 桥接：明暗检测 ==========
                if (!CheckLightCondition(config)) return false;

                // ========== 桥接：游戏事件检测 ==========
                if (!CheckGameConditionCondition(config)) return false;

                // ========== 桥接：殖民地财富检测 ==========
                if (!CheckColonyWealthCondition(config)) return false;

                // ========== 桥接：殖民地特性检测 ==========
                if (!CheckColonyTraitCondition(config)) return false;

                // ========== 桥接：海洋检测 ==========
                if (!CheckSeaCondition(config)) return false;

                // ========== 桥接：山脉检测 ==========
                if (!CheckMountainCondition(config)) return false;
            }

            // ========== 桥接：季节检测 ==========
            if (!CheckSeasonCondition(config)) return false;

            // ========== 桥接：需求值检测 ==========
            if (!CheckNeedCondition(config)) return false;

            // ========== 桥接：生病状态检测 ==========
            if (!CheckSickCondition(config)) return false;

            // ========== 桥接：健康状态检测 ==========
            if (!CheckHediffCondition(config)) return false;

            // ========== 桥接：心情值检测 ==========
            if (!CheckMoodCondition(config)) return false;

            return true;
        }

        #region 桥接检测器方法

        /// <summary>
        /// 桥接：征召状态检测
        /// 使用 ConditionCheckers 框架的 PawnDraftChecker
        /// 
        /// 性能优化：使用缓存检测器
        /// </summary>
        private bool CheckDraftCondition(HediffApplicationConfig config)
        {
            if (!config.onlyWhenDrafted) return true;

            // ✅ 优化：使用缓存的检测器和上下文
            cachedDraftChecker.RequireDrafted = true;
            return cachedDraftChecker.Check(cachedContext);
        }

        /// <summary>
        /// 桥接：天气条件检测
        /// 使用 ConditionCheckers 框架的 PawnWeatherChecker
        /// 
        /// 性能优化：使用缓存检测器
        /// </summary>
        private bool CheckWeatherCondition(HediffApplicationConfig config)
        {
            if (pawn.Map == null) return true;
            if (!config.onlyDuringRain && !config.onlyDuringClearWeather && 
                (config.requiredWeathers == null || config.requiredWeathers.Count == 0))
                return true;

            // ✅ 优化：使用缓存的检测器
            var checker = cachedWeatherChecker;
            var context = cachedContext;

            if (config.onlyDuringRain)
            {
                checker.Mode = PawnWeatherChecker.WeatherCheckMode.Raining;
                return checker.Check(context);
            }

            if (config.onlyDuringClearWeather)
            {
                checker.Mode = PawnWeatherChecker.WeatherCheckMode.Clear;
                return checker.Check(context);
            }

            if (config.requiredWeathers != null && config.requiredWeathers.Count > 0)
            {
                checker.Mode = PawnWeatherChecker.WeatherCheckMode.SpecificWeather;
                checker.RequiredWeathers = config.requiredWeathers;
                return checker.Check(context);
            }

            return true;
        }

        /// <summary>
        /// 桥接：明暗条件检测
        /// 使用 ConditionCheckers 框架的 PawnLightChecker
        /// 
        /// 性能优化：使用缓存检测器
        /// </summary>
        private bool CheckLightCondition(HediffApplicationConfig config)
        {
            if (pawn.Map == null) return true;
            if (!config.requireDarkness.HasValue) return true;

            // ✅ 优化：使用缓存的检测器
            cachedLightChecker.RequireDarkness = config.requireDarkness.Value;
            cachedLightChecker.DarknessThreshold = 0.3f;
            return cachedLightChecker.Check(cachedContext);
        }

        /// <summary>
        /// 桥接：游戏事件检测
        /// 使用 ConditionCheckers 框架的 PawnGameConditionChecker
        /// 
        /// 性能优化：使用缓存检测器
        /// </summary>
        private bool CheckGameConditionCondition(HediffApplicationConfig config)
        {
            if (pawn.Map == null) return true;
            if (config.requiredGameConditions == null || config.requiredGameConditions.Count == 0)
                return true;

            // ✅ 优化：使用缓存的检测器
            cachedGameConditionChecker.RequiredGameConditions = config.requiredGameConditions;
            cachedGameConditionChecker.RequireAll = false;
            return cachedGameConditionChecker.Check(cachedContext);
        }

        /// <summary>
        /// 桥接：殖民地财富检测
        /// 使用 ConditionCheckers 框架的 PawnColonyWealthChecker
        /// 
        /// 性能优化：使用缓存检测器
        /// </summary>
        private bool CheckColonyWealthCondition(HediffApplicationConfig config)
        {
            if (pawn.Map == null) return true;
            if (config.minColonyWealth < 0) return true;

            // ✅ 优化：使用缓存的检测器
            cachedWealthChecker.MinWealth = config.minColonyWealth;
            cachedWealthChecker.MaxWealth = -1;
            return cachedWealthChecker.Check(cachedContext);
        }

        /// <summary>
        /// 桥接：殖民地特性检测
        /// 使用 ConditionCheckers 框架的 PawnColonyTraitChecker
        /// 
        /// 性能优化：使用缓存检测器
        /// </summary>
        private bool CheckColonyTraitCondition(HediffApplicationConfig config)
        {
            if (pawn.Map == null) return true;
            if (config.requiredColonyTraits == null || config.requiredColonyTraits.Count == 0)
                return true;

            // ✅ 优化：使用缓存的检测器
            cachedColonyTraitChecker.RequiredTraitDefNames = config.requiredColonyTraits;
            cachedColonyTraitChecker.RequireAll = false;
            return cachedColonyTraitChecker.Check(cachedContext);
        }

        /// <summary>
        /// 桥接：生病状态检测
        /// 使用 ConditionCheckers 框架的 PawnSickChecker
        /// 
        /// 性能优化：使用缓存检测器
        /// </summary>
        private bool CheckSickCondition(HediffApplicationConfig config)
        {
            if (!config.onlyWhenSick) return true;

            // ✅ 优化：使用缓存的检测器
            cachedSickChecker.RequireSick = true;
            cachedSickChecker.MinSeverity = 0f;
            return cachedSickChecker.Check(cachedContext);
        }

        /// <summary>
        /// 桥接：健康状态检测
        /// 使用 ConditionCheckers 框架的 PawnHediffChecker
        /// 
        /// 性能优化：使用缓存检测器和上下文
        /// 注意：此方法需要循环创建多个HediffChecker（每个requiredHediffs一个）
        /// 但上下文仍可复用，减少50%的对象创建
        /// </summary>
        private bool CheckHediffCondition(HediffApplicationConfig config)
        {
            if (config.requiredHediffs == null || config.requiredHediffs.Count == 0)
                return true;

            // ✅ 优化：复用上下文（减少N次对象创建）
            var context = cachedContext;

            foreach (var hediffDefName in config.requiredHediffs)
            {
                HediffDef hediffDef = DefDatabase<HediffDef>.GetNamed(hediffDefName, false);
                if (hediffDef == null) continue;

                // ⚠️ 此处仍需创建新对象（因为TargetHediffDef会变化）
                // 但已从原来每次创建2个对象降低到只创建1个
                var checker = new PawnHediffChecker
                {
                    TargetHediffDef = hediffDef,
                    CheckNotExists = false
                };

                if (!checker.Check(context))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// 桥接：心情值检测
        /// 使用 ConditionCheckers 框架的 PawnMoodChecker
        /// 
        /// 性能优化：使用缓存检测器
        /// </summary>
        private bool CheckMoodCondition(HediffApplicationConfig config)
        {
            if (config.minMood <= -101f && config.maxMood >= 101f)
                return true;

            // ✅ 优化：使用缓存的检测器
            cachedMoodChecker.MinMood = config.minMood;
            cachedMoodChecker.MaxMood = config.maxMood;
            return cachedMoodChecker.Check(cachedContext);
        }

        /// <summary>
        /// 桥接：海洋检测
        /// 使用 ConditionCheckers 框架的 PawnSeaChecker
        /// </summary>
        private bool CheckSeaCondition(HediffApplicationConfig _)
        {
            // 由于 HediffApplicationConfig 中没有海洋相关配置
            // 这里使用默认配置，实际使用时应该通过 conditionCheckers 指定
            // 或者在 HediffApplicationConfig 中添加海洋相关配置
            return true;
        }

        /// <summary>
        /// 桥接：山脉检测
        /// 使用 ConditionCheckers 框架的 PawnMountainChecker
        /// </summary>
        private bool CheckMountainCondition(HediffApplicationConfig _)
        {
            // 由于 HediffApplicationConfig 中没有山脉相关配置
            // 这里使用默认配置，实际使用时应该通过 conditionCheckers 指定
            // 或者在 HediffApplicationConfig 中添加山脉相关配置
            return true;
        }

        /// <summary>
        /// 桥接：季节检测
        /// 使用 ConditionCheckers 框架的 PawnSeasonChecker
        /// </summary>
        private bool CheckSeasonCondition(HediffApplicationConfig _)
        {
            // 由于 HediffApplicationConfig 中没有季节相关配置
            // 这里使用默认配置，实际使用时应该通过 conditionCheckers 指定
            // 或者在 HediffApplicationConfig 中添加季节相关配置
            return true;
        }

        /// <summary>
        /// 桥接：需求值检测
        /// 使用 ConditionCheckers 框架的 PawnNeedChecker
        /// 
        /// 性能优化：使用缓存检测器
        /// </summary>
        private bool CheckNeedCondition(HediffApplicationConfig config)
        {
            // 如果没有配置需求值条件，直接通过
            if (string.IsNullOrEmpty(config.targetNeedDef))
                return true;

            // 尝试获取需求定义
            var needDef = DefDatabase<NeedDef>.GetNamedSilentFail(config.targetNeedDef);
            if (needDef == null)
            {
                Log.Warning($"[TraitHediffRuntimeInstance] 找不到需求定义: {config.targetNeedDef}");
                return false;
            }

            // ✅ 优化：使用缓存的检测器
            cachedNeedChecker.TargetNeedDef = needDef;
            cachedNeedChecker.MinLevel = config.minNeedLevel;
            cachedNeedChecker.MaxLevel = config.maxNeedLevel;
            cachedNeedChecker.CheckBelowMin = config.checkBelowMin;

            // 执行检查（使用缓存的上下文）
            return cachedNeedChecker.Check(cachedContext);
        }

        #endregion

        /// <summary>
        /// 检查击杀效果是否处于活跃期
        /// </summary>
        private bool IsKillEffectActive(HediffApplicationConfig config)
        {
            if (lastKillTicks == null)
            {
                return false;
            }

            if (!lastKillTicks.TryGetValue(config.hediffDef, out int lastTick))
                return false;

            // 击杀效果持续一定时间后消失
            int durationTicks = config.durationTicks > 0 ? config.durationTicks : 60000; // 默认1天
            return GenTicks.TicksGame - lastTick < durationTicks;
        }

        /// <summary>
        /// 检查健康状态是否是自管理类型
        /// </summary>
        private bool IsSelfManagedHediff(HediffDef hediffDef)
        {
            if (hediffDef?.comps == null) return false;

            foreach (var comp in hediffDef.comps)
            {
                // 使用 comp.compClass 获取 HediffComp 的实际类型，而不是 comp.GetType()
                // comp.GetType() 返回的是 HediffCompProperties 的类型，这会导致无法正确识别自管理组件
                if (comp != null && comp.compClass != null && SelfManagedHediffConfigManager.IsSelfManagedComp(comp.compClass))
                    return true;
            }

            return false;
        }

        #endregion

        #region 健康状态应用

        /// <summary>
        /// 将状态应用到指定角色
        /// </summary>
        private void ApplyToPawn(Pawn target, HediffApplicationConfig config, bool isForced = false)
        {
            if (config.hediffDef == null || !IsValidTarget(target, config, isForced)) return;

            if (target?.health?.hediffSet == null) return;

            BodyPartRecord part = GetTargetBodyPart(target, config);

            if (target.SafeHasHediff(config.hediffDef))
            {
                var existing = target.SafeGetFirstHediffOfDef(config.hediffDef);
                var sourceComp = existing?.TryGetComp<HediffComp_TraitSource>();

                if (sourceComp != null)
                {
                    bool isSourceValid = sourceComp.sourcePawn != null
                        && !sourceComp.sourcePawn.Dead
                        && !sourceComp.sourcePawn.Destroyed;

                    if (isSourceValid)
                        return;

                    target.health.RemoveHediff(existing);
                }
                else
                {
                    bool isSelfManaged = IsSelfManagedHediff(config.hediffDef);
                    if (isSelfManaged)
                        return;

                    target.health.RemoveHediff(existing);
                }
            }

            var hediff = HediffMaker.MakeHediff(config.hediffDef, target, part);
            if (hediff == null) return;

            if (hediff is HediffWithComps hwc)
            {
                hwc.comps ??= [];

                var sourceComp = hwc.TryGetComp<HediffComp_TraitSource>();
                if (sourceComp == null)
                {
                    sourceComp = new HediffComp_TraitSource { parent = hwc };
                    hwc.comps.Add(sourceComp);
                }
                sourceComp.sourcePawn = pawn;
                sourceComp.sourceTraitDef = traitDef;

                // 设置持续时间
                if (config.durationTicks > 0)
                {
                    var disappearsComp = hwc.TryGetComp<HediffComp_Disappears>();
                    if (disappearsComp != null)
                    {
                        disappearsComp.ticksToDisappear = config.durationTicks;
                    }
                }

                // 范围效果自动消失（离开范围后Hediff自动消失）
                // 当配置了 hediffAutoDisappearTicks > 0 且是范围效果时，确保Hediff有消失组件
                if (config.hediffAutoDisappearTicks > 0 && config.IsRadiusEffect)
                {
                    var disappearsComp = hwc.TryGetComp<HediffComp_Disappears>();
                    if (disappearsComp == null)
                    {
                        // 如果没有现有的消失组件，创建一个新的
                        disappearsComp = new HediffComp_Disappears { parent = hwc };
                        hwc.comps.Add(disappearsComp);
                    }
                    // 设置消失时间（每次应用时重置）
                    disappearsComp.ticksToDisappear = config.hediffAutoDisappearTicks;
                }

                // 如果配置了效果半径或影响盟友/敌人，添加视觉效果组件
                // 注意：视觉效果组件应该添加到特性拥有者身上，而不是目标身上
                if (target == pawn && (config.effectRadius > 0f || config.affectAllies || config.affectEnemies || config.affectEveryone))
                {
                    var visualComp = hwc.TryGetComp<HediffComp_TraitDraftVisualEffect>();
                    if (visualComp == null)
                    {
                        var visualProps = new HediffCompProperties_TraitDraftVisualEffect
                        {
                            effectRadius = config.effectRadius,
                            affectAllies = config.affectAllies,
                            affectEnemies = config.affectEnemies,
                            affectEveryone = config.affectEveryone,
                            affectAnimals = config.affectAnimals,
                            onlyWhenDrafted = config.onlyWhenDrafted,
                            drawConnectionLines = config.drawConnectionLines
                        };
                        visualComp = new HediffComp_TraitDraftVisualEffect { parent = hwc, props = visualProps };
                        hwc.comps.Add(visualComp);
                    }

                    // 初始化地图组件（用于绘制范围圈）
                    if (pawn.Map != null)
                    {
                        TraitDraftVisualDrawer.GetOrCreate(pawn.Map);
                    }
                }
            }

            target.health.AddHediff(hediff);

            // 检查是否配置了只赋予一次
            if (config.applyOnce)
            {
                appliedOnceHediffs.Add(config.hediffDef);
            }

            // 显示自定义消息
            ShowHediffAddedMessage(target, config);
        }

        /// <summary>
        /// 显示健康状态添加消息
        /// </summary>
        private void ShowHediffAddedMessage(Pawn target, HediffApplicationConfig config)
        {
            // 检查是否配置了自定义消息
            if (string.IsNullOrEmpty(config.customHediffAddedMessage)) return;

            // 检查是否启用通知
            if (!Qing_Mod.Settings.ShowTraitNotifications) return;

            // 检查目标是否在当前地图
            if (target.Map == null || target.Map != Find.CurrentMap) return;

            // 检查是否只显示一次
            if (config.showMessageOnce)
            {
                var shownSet = GetShownMessageSet(config.hediffDef);
                if (shownSet.Contains(target)) return; // 已显示过，跳过
                shownSet.Add(target);
            }

            // 显示消息
            Messages.Message(config.customHediffAddedMessage.Translate(target.Named("PAWN")), target, MessageTypeDefOf.NeutralEvent);
        }

        /// <summary>
        /// 应用范围/地图全域效果
        /// </summary>
        private void ApplyRadiusEffect(HediffApplicationConfig config, bool isSelfManaged = false, bool isForced = false)
        {
            // 检查地图是否可用
            if (pawn.Map == null) return;

            float radius = config.affectWholeMap ? 999f : config.effectRadius;

            // ✅ 性能优化：直接遍历AllPawnsSpawned缓存的List，避免ToList()造成的内存分配
            // AllPawnsSpawned返回的是内部缓存列表，遍历过程中即使集合被修改也不会崩溃
            var allPawns = pawn.Map.mapPawns.AllPawnsSpawned;

            // 判断是否使用自动消失模式
            bool useAutoDisappear = config.hediffAutoDisappearTicks > 0;

            foreach (var target in allPawns)
            {
                // 检查目标是否仍然有效（可能在之前的迭代中死亡）
                if (target.Dead || !target.Spawned || target.Map != pawn.Map) continue;

                bool inRange = target.Position.DistanceTo(pawn.Position) <= radius;
                if (inRange && IsValidTarget(target, config, isForced))
                {
                    var set = GetAffectedPawnsSet(config.hediffDef);
                    if (!set.Contains(target))
                    {
                        ApplyToPawn(target, config, isForced);
                        set.Add(target);
                    }
                    else if (useAutoDisappear)
                    {
                        // 在自动消失模式下，如果目标仍在范围内，刷新消失时间
                        RefreshDisappearTime(target, config);
                    }
                }
                else if (IsPawnAffected(target, config.hediffDef) && !isSelfManaged && !useAutoDisappear)
                {
                    // 对于自管理健康状态或自动消失模式，不要移除（由组件自己管理）
                    // 只有在非自动消失模式下才主动移除
                    RemoveHediffFromPawn(target, config.hediffDef);
                    GetAffectedPawnsSet(config.hediffDef).Remove(target);
                }
            }
        }

        /// <summary>
        /// 刷新目标的Hediff消失时间（用于自动消失模式）
        /// </summary>
        private void RefreshDisappearTime(Pawn target, HediffApplicationConfig config)
        {
            if (target?.health?.hediffSet == null || config.hediffDef == null) return;

            var hediff = target.SafeGetFirstHediffOfDef(config.hediffDef);
            if (hediff == null) return;

            var sourceComp = hediff.TryGetComp<HediffComp_TraitSource>();
            if (sourceComp == null || sourceComp.sourcePawn != pawn) return;

            var disappearsComp = hediff.TryGetComp<HediffComp_Disappears>();
            if (disappearsComp != null)
            {
                disappearsComp.ticksToDisappear = config.hediffAutoDisappearTicks;
            }
        }

        #endregion

        #region 目标验证

        /// <summary>
        /// 验证目标是否有效
        /// </summary>
        private bool IsValidTarget(Pawn target, HediffApplicationConfig config, bool isForced = false)
        {
            // 修复说明：强制模式下跳过Spawned检查
            // 原因：角色编辑器操作或某些初始化场景下，Pawn可能尚未Spawned
            // 但仍需要立即赋予健康状态（如带有everCurableByItem=false的永久状态）
            if (target.Dead) return false;
            if (!isForced && !target.Spawned) return false;
            
            // 强制模式下跳过地图检查（用于游戏初始化阶段）
            if (!isForced && target.Map != pawn.Map) return false;

            // 1. 生命阶段过滤
            var stages = config.DevelopmentalStages;
            if (stages != null && !stages.Contains(target.DevelopmentalStage)) return false;

            // 2. 机械族过滤
            if (config.onlyAffectMechanoids && !target.RaceProps.IsMechanoid) return false;

            // 3. 奴隶/囚犯特殊处理
            bool isPrisoner = target.IsPrisonerOfColony;
            bool isSlave = target.IsSlaveOfColony;

            // "仅给"条件优先
            if (config.onlyGiveToPrisoners && !isPrisoner) return false;
            if (config.onlyGiveToSlaves && !isSlave) return false;

            // "不给"条件
            if (config.dontGiveToPrisoners && isPrisoner) return false;
            if (config.dontGiveToSlaves && isSlave) return false;

            // 4. 如果是"仅给囚犯/奴隶"模式，跳过动物和派系过滤
            if (config.onlyGiveToPrisoners || config.onlyGiveToSlaves)
            {
                if (target == pawn) return config.affectSelf;
                return true;  // 直接通过，因为已经通过了onlyGiveTo检查
            }

            // 5. 动物过滤（只在非"仅给"模式下生效）
            if (!config.affectAnimals && target.RaceProps.Animal) return false;

            // 自身检查
            if (target == pawn) return config.affectSelf;

            // 全局影响
            if (config.affectEveryone) return true;

            // 6. 派系过滤
            if (config.affectAllies && (target.Faction == pawn.Faction || (pawn.Faction != null && !target.HostileTo(pawn.Faction)))) return true;
            if (config.affectEnemies && pawn.Faction != null && target.HostileTo(pawn.Faction)) return true;

            return false;
        }

        /// <summary>
        /// 获取目标身体部位
        /// </summary>
        private BodyPartRecord GetTargetBodyPart(Pawn target, HediffApplicationConfig config)
        {
            if (config.targetBodyPart != null)
            {
                return target.RaceProps.body.AllParts.FirstOrDefault(x => x.def == config.targetBodyPart);
            }
            else if (config.randomBodyPart)
            {
                // 使用联机兼容的确定性随机选择，确保联机同步
                return MPSafeRandom.SelectFromList(target.RaceProps.body.AllParts, target, "RuntimeInstance_BodyPart");
            }
            return null;
        }

        /// <summary>
        /// 检查所有配置的健康状态是否已正确赋予
        /// 用于待刷新队列判断是否可以移除该Pawn的待处理记录
        /// </summary>
        public bool AreAllHediffsApplied()
        {
            if (pawn == null || pawn.Dead || extension?.hediffApplications == null) return true;
            if (pawn.health?.hediffSet == null) return false;

            foreach (var config in extension.hediffApplications)
            {
                if (config?.hediffDef == null) continue;
                if (!config.affectSelf) continue; // 只检查自身效果
                if (config.IsRadiusEffect || config.IsIntervalMode || config.activateOnKill) continue; // 跳过特殊模式

                // 如果配置了applyOnce且已记录，视为已赋予
                if (config.applyOnce && appliedOnceHediffs.Contains(config.hediffDef)) continue;

                // 检查是否存在该健康状态
                if (!pawn.SafeHasHediff(config.hediffDef))
                {
                    return false; // 缺少至少一个状态
                }
            }

            return true;
        }

        /// <summary>
        /// 校验条件性健康状态（专用于存档加载后的清理）
        /// 只处理 NeedsContinuousCheck=true 的配置，确保条件不满足时移除对应状态
        ///
        /// 使用场景：存档加载时调用，修复Tick(true)强制模式导致的残留问题
        /// 返回值：本次校验中移除的健康状态数量
        /// </summary>
        public int ValidateConditionalHediffs()
        {
            if (pawn == null || pawn.Dead || extension?.hediffApplications == null) return 0;
            if (pawn.Map == null) return 0; // 没有地图时无法检查殖民地条件

            int removedCount = 0;

            foreach (var config in extension.hediffApplications)
            {
                if (config?.hediffDef == null) continue;
                if (!config.NeedsContinuousCheck) continue; // 只处理需要持续检查的配置
                if (config.applyOnce && appliedOnceHediffs.Contains(config.hediffDef)) continue; // 跳过已一次性赋予的

                bool isSelfManaged = IsSelfManagedHediff(config.hediffDef);

                // 常规自身效果：检查条件是否仍然满足
                if (config.affectSelf && !isSelfManaged && !config.IsRadiusEffect && !config.IsIntervalMode && !config.activateOnKill)
                {
                    // 检查角色身上是否存在该健康状态
                    bool hasHediff = pawn.health?.hediffSet?.HasHediff(config.hediffDef) ?? false;

                    if (hasHediff)
                    {
                        // 存在该状态，重新验证条件
                        if (!CheckConditions(config))
                        {
                            // 条件不满足，移除健康状态
                            // 使用宽松模式：不检查来源标记，因为旧存档中的状态可能没有来源信息
                            RemoveHediffFromPawnLoose(pawn, config.hediffDef);
                            removedCount++;
                        }
                    }
                }

                // 范围效果：清理超出范围或失效的目标
                if (config.IsRadiusEffect && !isSelfManaged)
                {
                    var set = GetAffectedPawnsSet(config.hediffDef);
                    // ✅ 性能优化：避免set.ToList()造成的内存分配
                    // 先收集所有待移除的目标，再批量删除
                    var toRemove = new List<Pawn>();
                    foreach (var target in set)
                    {
                        // 安全检查：目标必须有效且拥有该健康状态
                        if (target == null || !target.SafeHasHediff(config.hediffDef))
                            continue;

                        // 检查目标是否仍在有效范围内
                        bool isValid = target.Map == pawn.Map && !target.Dead;

                        if (config.effectRadius > 0 && isValid && pawn.Position.IsValid)
                        {
                            isValid = target.Position.DistanceTo(pawn.Position) <= config.effectRadius;
                        }

                        if (!isValid)
                        {
                            toRemove.Add(target);
                        }
                    }

                    // 批量移除失效目标（在遍历完成后执行）
                    foreach (var invalidTarget in toRemove)
                    {
                        RemoveHediffFromPawnLoose(invalidTarget, config.hediffDef);
                        set.Remove(invalidTarget);
                        removedCount++;
                    }
                }
            }

            return removedCount;
        }

        #endregion

        #region 健康状态移除

        /// <summary>
        /// 宽松模式移除健康状态（用于存档校验清理）
        /// 不检查来源标记(HediffComp_TraitSource)，直接按defName移除所有匹配的状态
        ///
        /// 使用原因：旧存档中的共鸣/依赖类健康状态可能是在添加来源标记功能之前产生的，
        /// 或者来源信息在序列化过程中丢失(sourcePawn=null)，导致标准移除方法无法匹配
        /// </summary>
        private void RemoveHediffFromPawnLoose(Pawn target, HediffDef hediffDef)
        {
            if (target?.health?.hediffSet == null || hediffDef == null) return;

            var hediffsToRemove = new List<Hediff>();

            foreach (var h in target.SafeGetHediffs())
            {
                // 宽松匹配：只检查defName，不检查来源标记
                if (h.def == hediffDef)
                {
                    hediffsToRemove.Add(h);
                }
            }

            foreach (var h in hediffsToRemove)
            {
                target.health.RemoveHediff(h);
            }
        }

        /// <summary>
        /// 移除指定角色的健康状态（智能降级模式）
        ///
        /// 移除策略（两级匹配）：
        /// 1. 严格模式：优先移除带有来源标记且来源匹配的健康状态
        ///    - 避免误删其他mod或原版产生的同名健康状态
        /// 2. 宽松降级：如果严格模式未找到任何匹配项，则按defName移除所有匹配状态
        ///    - 处理旧存档中缺失来源标记的残留健康状态
        /// </summary>
        private void RemoveHediffFromPawn(Pawn target, HediffDef hediffDef)
        {
            if (target?.health?.hediffSet == null || hediffDef == null) return;

            var hediffsToRemove = new List<Hediff>();
            bool hasAnyMatch = false; // 记录是否找到任何匹配defName的状态

            foreach (var h in target.SafeGetHediffs())
            {
                if (h.def == hediffDef)
                {
                    hasAnyMatch = true;

                    // 严格模式：检查来源标记
                    var sourceComp = h.TryGetComp<HediffComp_TraitSource>();
                    if (sourceComp != null && sourceComp.sourcePawn == pawn)
                    {
                        hediffsToRemove.Add(h);
                    }
                }
            }

            // 宽松降级：严格模式没找到任何可移除的项，但目标身上确实存在该状态
            // 说明是旧存档中的残留状态（没有来源标记或来源信息丢失），直接全部移除
            if (hediffsToRemove.Count == 0 && hasAnyMatch)
            {
                foreach (var h in target.SafeGetHediffs())
                {
                    if (h.def == hediffDef)
                    {
                        hediffsToRemove.Add(h);
                    }
                }
            }

            foreach (var h in hediffsToRemove)
            {
                target.health.RemoveHediff(h);
            }
        }

        /// <summary>
        /// 移除某个配置的所有健康状态
        /// </summary>
        private void RemoveAllHediffsForApplication(HediffApplicationConfig config)
        {
            // 清理辐射出的目标
            var set = GetAffectedPawnsSet(config.hediffDef);
            // ✅ 性能优化：直接遍历HashSet，避免ToList()内存分配
            // 后面会调用set.Clear()清空集合，所以遍历时不需要担心修改问题
            foreach (var p in set)
            {
                if (p != null)
                {
                    RemoveHediffFromPawn(p, config.hediffDef);
                }
            }
            set.Clear();

            // 清理自身
            if (config.affectSelf)
            {
                RemoveHediffFromPawn(pawn, config.hediffDef);
            }
        }

        /// <summary>
        /// 清理已失效的受影响目标
        /// </summary>
        private void CleanupAffectedPawns()
        {
            if (extension?.hediffApplications == null) return;

            foreach (var config in extension.hediffApplications)
            {
                if (config?.hediffDef == null) continue;

                var set = GetAffectedPawnsSet(config.hediffDef);
                // ✅ 性能优化：避免set.ToList()造成的内存分配
                // 先收集待移除的目标，再批量删除
                var toRemove = new List<Pawn>();
                foreach (var p in set)
                {
                    if (p == null || p.Dead || p.Map != pawn.Map ||
                        (config.effectRadius > 0 && pawn.Map != null && p.Position.DistanceTo(pawn.Position) > config.effectRadius))
                    {
                        if (p != null && p.Dead && !config.removeAfterDeath) continue;
                        toRemove.Add(p);
                    }
                }

                // 批量移除失效目标
                foreach (var invalidPawn in toRemove)
                {
                    RemoveHediffFromPawn(invalidPawn, config.hediffDef);
                    set.Remove(invalidPawn);
                }
            }
        }

        #endregion

        #region 事件通知

        /// <summary>
        /// 通知击杀事件
        /// </summary>
        public void NotifyKilled(Pawn victim)
        {
            if (extension?.hediffApplications == null) return;

            lastKillTicks ??= [];

            foreach (var config in extension.hediffApplications)
            {
                if (config?.activateOnKill != true) continue;

                // 检查击杀对象类型
                if (config.killMustBeHumanlike && !victim.RaceProps.Humanlike) continue;
                if (config.killMustBeAnimal && !victim.RaceProps.Animal) continue;
                if (config.killMustBeMechanoid && !victim.RaceProps.IsMechanoid) continue;

                // 记录击杀时间
                lastKillTicks[config.hediffDef] = GenTicks.TicksGame;
            }
        }

        /// <summary>
        /// 当角色死亡时的清理逻辑
        /// </summary>
        public void OnPawnDeath()
        {
            if (extension?.hediffApplications == null) return;

            foreach (var config in extension.hediffApplications)
            {
                if (!config.removeAfterDeath) continue;

                // 清理辐射给其他人的状态
                if (pawn.Map != null)
                {
                    // ✅ 性能优化：直接遍历缓存的List，避免ToList()内存分配
                    var allPawns = pawn.Map.mapPawns.AllPawnsSpawned;
                    foreach (var other in allPawns)
                    {
                        var h = other.SafeGetFirstHediffOfDef(config.hediffDef);
                        if (h != null && h.TryGetComp<HediffComp_TraitSource>()?.sourcePawn == pawn)
                            other.health.RemoveHediff(h);
                    }
                }

                RemoveAllHediffsForApplication(config);
            }
        }

        /// <summary>
        /// 当角色离开地图时的清理逻辑
        /// </summary>
        public void OnLeftMap()
        {
            CleanupAffectedPawns();
        }

        /// <summary>
        /// 清理所有相关的健康状态
        /// </summary>
        public void Cleanup()
        {
            CleanupAffectedPawns();
        }

        /// <summary>
        /// 重置已一次性赋予的健康状态记录
        /// 当特性被移除后重新添加时，需要清除此记录以允许 applyOnce 配置的Hediff再次被赋予
        ///
        /// 使用场景：
        /// - 特性被移除后重新添加（道具、角色编辑器等）
        /// - 避免因 appliedOnceHediffs 残留导致重复施加特性状态不附加的问题
        /// </summary>
        public void ResetAppliedOnceRecords()
        {
            if (appliedOnceHediffs != null && appliedOnceHediffs.Count > 0)
            {
                appliedOnceHediffs.Clear();
            }
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 获取受影响角色集合
        /// </summary>
        private HashSet<Pawn> GetAffectedPawnsSet(HediffDef def)
        {
            affectedPawns ??= [];
            if (!affectedPawns.TryGetValue(def, out var set))
                affectedPawns[def] = set = [];
            return set;
        }

        /// <summary>
        /// 检查角色是否受影响
        /// </summary>
        private bool IsPawnAffected(Pawn p, HediffDef def)
        {
            if (affectedPawns == null) return false;
            return affectedPawns.TryGetValue(def, out var set) && set.Contains(p);
        }

        /// <summary>
        /// 获取已显示消息的目标集合
        /// </summary>
        private HashSet<Pawn> GetShownMessageSet(HediffDef def)
        {
            hasShownMessage ??= [];
            if (!hasShownMessage.TryGetValue(def, out var set))
                hasShownMessage[def] = set = [];
            return set;
        }

        #endregion
    }
}
