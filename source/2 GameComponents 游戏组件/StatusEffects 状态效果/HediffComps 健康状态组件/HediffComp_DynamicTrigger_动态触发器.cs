using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{
    /// <summary>
    /// 动态触发器组件 - 纯粹的动态属性处理器
    ///
    /// 核心职责：
    /// 1. 定期检测触发条件（内置快速检测或桥接ConditionCheckerRegistry）
    /// 2. 管理时间窗口缓冲机制
    /// 3. 计算当前应该返回的Stage索引（供包装器Hediff使用）
    ///
    /// 工作原理：
    /// 本组件不直接重写CurStageIndex（HediffComp无法做到），
    /// 而是通过 QING_HediffWithDynamicTrigger 包装器Hediff类来拦截CurStageIndex调用，
    /// 包装器会调用本组件的 CalculatedStageIndex 属性获取计算结果。
    ///
    /// 时间窗口机制：
    /// - 当条件满足时，设置 effectEndTime = 当前tick + effectDurationTicks
    /// - 在时间窗口内（当前tick < effectEndTime），CalculatedStageIndex 返回 1
    /// - 当时间窗口过期后，CalculatedStageIndex 返回 0
    /// - 这提供了自然的"惯性"效果，避免状态频繁跳变
    ///
    /// 设计原则：
    /// - 纯属性处理器：只负责根据条件动态切换Stage效果
    /// - Hediff的赋予/移除由外部框架统一管理，两者完全解耦
    /// - 无UI显示：作为健康状态存在，不需要Gizmo按钮
    /// - 无自我清理：生命周期由外部框架控制
    ///
    /// 性能设计：
    /// - CalculatedStageIndex 内部只有 O(1) 的整数比较（高频调用安全）
    /// - 条件检测在 CompPostTick 中执行（每60tick一次）
    /// - 无GC分配（高频路径上不创建任何对象）
    /// </summary>
    public class QING_HediffComp_DynamicTrigger : HediffComp
    {
        private QING_HediffCompProperties_DynamicTrigger Props =>
            (QING_HediffCompProperties_DynamicTrigger)props;

        // ═══════════════════════════════════════════════════════════
        // 核心状态字段
        // ═══════════════════════════════════════════════════════════

        private int effectEndTime = FAR_PAST_TICK;
        private int lastTriggerTick = FAR_PAST_TICK;
        private bool isOnCooldown = false;
        private bool isActive = true;

        private const int FAR_PAST_TICK = -1000000;
        private const int CHECK_INTERVAL = 60;

        // ═══════════════════════════════════════════════════════════
        // 性能优化：检测器实例缓存
        // 在初始化时一次性创建并配置好检测器，避免每60tick重复new和参数配置
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 缓存的单检测器实例（仅 conditionCheckerId 模式使用）
        /// </summary>
        private IConditionChecker cachedSingleChecker;

        /// <summary>
        /// 缓存的多检测器实例数组（仅 conditionCheckerIds 模式使用）
        /// </summary>
        private IConditionChecker[] cachedMultiCheckers;

        /// <summary>
        /// 检测器是否已初始化
        /// </summary>
        private bool checkersInitialized;
        private bool usesRegistryChecker;
        [ThreadStatic] private static ConditionCheckContext spareContext;

        // ═══════════════════════════════════════════════════════════
        // 多阶段模式状态字段
        // 仅在 multiStageMode=true 时使用
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 多阶段模式下当前检测到的阶段索引
        /// 范围：0 ~ (stageCount-1)
        /// </summary>
        private int currentMultiStageIndex = 0;

        /// <summary>
        /// 多阶段模式下每个阶段的过期时间
        /// 用于时间窗口缓冲，避免频繁跳变
        /// </summary>
        private Dictionary<int, int> stageEndTimes;

        // ═══════════════════════════════════════════════════════════
        // 公开属性
        // ═══════════════════════════════════════════════════════════

        public bool IsActive => isActive && parent?.pawn != null && !parent.pawn.Dead;

        public int CalculatedStageIndex
        {
            get
            {
                if (!isActive) return 0;
                if (isOnCooldown) return 0;

                // 多阶段模式：直接返回当前检测到的阶段索引（带时间窗口缓冲）
                if (Props.multiStageMode)
                {
                    return GetMultiStageIndex();
                }

                // 二阶段模式：原有逻辑
                int currentTick = Find.TickManager.TicksGame;
                bool inTimeWindow = currentTick < effectEndTime;
                bool result = Props.invertCondition ? !inTimeWindow : inTimeWindow;

                return result ? 1 : 0;
            }
        }

        /// <summary>
        /// 获取多阶段模式下的当前阶段索引
        /// 检查当前阶段的时间窗口是否有效，无效则回退到默认阶段(0)
        /// </summary>
        private int GetMultiStageIndex()
        {
            int currentTick = Find.TickManager.TicksGame;

            // 如果当前阶段的时间窗口还有效，返回该阶段
            if (stageEndTimes != null && stageEndTimes.TryGetValue(currentMultiStageIndex, out int endTime) && currentTick < endTime)
            {
                return currentMultiStageIndex;
            }

            // 时间窗口已过期，回退到默认阶段
            return 0;
        }

        // ═══════════════════════════════════════════════════════════
        // 生命周期方法
        // ═══════════════════════════════════════════════════════════

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            using var sample = PerfMonitor.MeasureMountComponent(parent, PerfModule.MountDynamic);
            base.CompPostPostAdd(dinfo);
            try
            {
                ValidateConfiguration();
                PerformInitialCheck();
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING DynamicTrigger] 初始化异常 ({GetDebugLabel()}): {ex}");
            }
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            if (!isActive) return;

            Pawn pawn = parent?.pawn;
            if (pawn == null || pawn.Dead || pawn.Destroyed) return;

            if (!pawn.IsHashIntervalTick(CHECK_INTERVAL)) return;

            try
            {
                if (!CheckFilterConditions(pawn)) return;

                // 多阶段模式：检测器返回int索引
                if (Props.multiStageMode)
                {
                    stageEndTimes ??= [];
                    int stageIndex = EvaluateConditionAsInt(pawn);

                    // 限制在有效范围内
                    stageIndex = Math.Max(0, Math.Min(stageIndex, Props.stageCount - 1));

                    // 如果阶段发生变化或需要更新时间窗口
                    if (stageIndex != currentMultiStageIndex)
                    {
                        currentMultiStageIndex = stageIndex;
                        int currentTick = Find.TickManager.TicksGame;
                        stageEndTimes[stageIndex] = currentTick + Props.effectDurationTicks;
                    }
                    else
                    {
                        // 同一阶段：延长该阶段的时间窗口
                        int currentTick = Find.TickManager.TicksGame;
                        int newEndTime = currentTick + Props.effectDurationTicks;
                        int existingEndTime = stageEndTimes.TryGetValue(currentMultiStageIndex, out int val) ? val : 0;
                        if (newEndTime > existingEndTime)
                        {
                            stageEndTimes[currentMultiStageIndex] = newEndTime;
                        }
                    }

                    return;
                }

                // 二阶段模式：原有逻辑
                bool conditionMet = EvaluateCondition(pawn);

                if (conditionMet && !isOnCooldown)
                {
                    int currentTick = Find.TickManager.TicksGame;
                    int newEndTime = currentTick + Props.effectDurationTicks;
                    if (newEndTime > effectEndTime)
                    {
                        effectEndTime = newEndTime;
                        lastTriggerTick = currentTick;
                    }
                }

                if (isOnCooldown)
                {
                    int currentTick2 = Find.TickManager.TicksGame;
                    if (currentTick2 >= lastTriggerTick + Props.cooldownTicks)
                    {
                        isOnCooldown = false;
                    }
                }

                if (!conditionMet && effectEndTime < FAR_PAST_TICK + 1 && Props.cooldownTicks > 0)
                {
                    if (!isOnCooldown && Find.TickManager.TicksGame >= effectEndTime)
                    {
                        isOnCooldown = true;
                        lastTriggerTick = Find.TickManager.TicksGame;
                    }
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING DynamicTrigger] Tick异常 ({GetDebugLabel()}): {ex}");
            }
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            try
            {
                Scribe_Values.Look(ref effectEndTime, "dt_effectEndTime", FAR_PAST_TICK, false);
                Scribe_Values.Look(ref lastTriggerTick, "dt_lastTriggerTick", FAR_PAST_TICK, false);
                Scribe_Values.Look(ref isOnCooldown, "dt_isOnCooldown", false, false);
                Scribe_Values.Look(ref isActive, "dt_isActive", true, false);

                // 多阶段模式状态
                if (Props.multiStageMode)
                {
                    Scribe_Values.Look(ref currentMultiStageIndex, "dt_currentMultiStageIndex", 0, false);
                    // 新实例首次保存时仍写入空表，保留原存档格式。二阶段模式无需阶段表。
                    if (Scribe.mode == LoadSaveMode.Saving) stageEndTimes ??= [];
                    Scribe_Collections.Look(ref stageEndTimes, "dt_stageEndTimes", LookMode.Value, LookMode.Value);
                    // 旧档缺字段时，原版读取会将引用置空。
                    stageEndTimes ??= [];
                }

                if (Scribe.mode == LoadSaveMode.PostLoadInit)
                {
                    PerformInitialCheck();
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING DynamicTrigger] 序列化异常 ({GetDebugLabel()}): {ex}");
            }
        }

        // ═══════════════════════════════════════════════════════════
        // 核心条件检测引擎
        // ═══════════════════════════════════════════════════════════

        private bool EvaluateCondition(Pawn pawn)
        {
            switch (Props.triggerType)
            {
                case QING_DynamicTriggerType.None:
                    return false;

                case QING_DynamicTriggerType.ConditionChecker:
                    return EvaluateConditionChecker(pawn);

                default:
                    LogUtil.Warning($"[QING DynamicTrigger] 未知的触发类型: {Props.triggerType}");
                    return false;
            }
        }

        /// <summary>
        /// 多阶段模式下的条件评估
        /// 返回int类型的阶段索引（0 ~ stageCount-1）
        /// 用于需要多于2个状态的检测场景（如四季、心情等级等）
        /// </summary>
        private int EvaluateConditionAsInt(Pawn pawn)
        {
            switch (Props.triggerType)
            {
                case QING_DynamicTriggerType.ConditionChecker:
                    return EvaluateConditionCheckerAsInt(pawn);

                default:
                    // 非ConditionChecker类型不支持多阶段，回退到二阶段
                    bool result = EvaluateCondition(pawn);
                    return result ? 1 : 0;
            }
        }

        /// <summary>
        /// 多阶段模式下评估ConditionChecker
        /// 根据检测器返回具体的阶段索引值
        /// </summary>
        private int EvaluateConditionCheckerAsInt(Pawn pawn)
        {
            string checkerId = Props.conditionCheckerId;

            if (string.IsNullOrEmpty(checkerId))
            {
                if (Props.conditionCheckerIds != null && Props.conditionCheckerIds.Count > 0)
                    checkerId = Props.conditionCheckerIds[0];
            }

            if (string.IsNullOrEmpty(checkerId))
                return 0;

            // 季节检测器：返回0=春, 1=夏, 2=秋, 3=冬
            if (checkerId == "PawnSeason")
            {
                return EvaluateSeasonAsInt(pawn);
            }

            // 殖民地精神崩溃计数：返回0~5的阶段索引
            // 用于"幸灾乐祸"等需要根据殖民地崩溃人数切换阶段的特性
            if (checkerId == "PawnColonyMentalStateCount")
            {
                return EvaluateColonyMentalStateCount(pawn);
            }

            // 其他检测器暂不支持多阶段，回退到bool
            bool result = EvaluateSingleChecker(pawn, checkerId);
            return result ? 1 : 0;
        }

        private bool EvaluateConditionChecker(Pawn pawn)
        {
            if (Props.conditionCheckerIds != null && Props.conditionCheckerIds.Count > 0)
            {
                return EvaluateMultipleCheckers(pawn);
            }

            if (!string.IsNullOrEmpty(Props.conditionCheckerId))
            {
                return EvaluateSingleChecker(pawn, Props.conditionCheckerId);
            }

            LogUtil.Warning($"[QING DynamicTrigger] triggerType=ConditionChecker 但未指定检测器ID ({GetDebugLabel()})");
            return false;
        }

        /// <summary>
        /// 确保检测器实例已初始化并缓存
        /// 性能优化：在首次调用时创建并配置检测器，后续直接复用
        /// </summary>
        private void EnsureCheckersInitialized()
        {
            if (checkersInitialized) return;

            // 单检测器模式
            if (!string.IsNullOrEmpty(Props.conditionCheckerId))
            {
                cachedSingleChecker = CreateConfiguredChecker(Props.conditionCheckerId);
            }
            // 多检测器模式
            else if (Props.conditionCheckerIds != null && Props.conditionCheckerIds.Count > 0)
            {
                cachedMultiCheckers = new IConditionChecker[Props.conditionCheckerIds.Count];
                for (int i = 0; i < Props.conditionCheckerIds.Count; i++)
                {
                    cachedMultiCheckers[i] = CreateConfiguredChecker(Props.conditionCheckerIds[i]);
                }
            }

            checkersInitialized = true;
        }

        /// <summary>
        /// 根据checkerId创建并配置检测器实例
        /// 对于支持从Props.checkerParameters配置的内建检测器，直接配置属性
        /// 对于注册中心中的检测器，创建默认实例
        /// </summary>
        private IConditionChecker CreateConfiguredChecker(string checkerId)
        {
            if (string.IsNullOrEmpty(checkerId)) return null;

            // 以下为内建检测器，直接创建并从Props配置参数
            switch (checkerId)
            {
                case "PawnTimeOfDay":
                    return CreateTimeOfDayChecker();
                case "PawnLight":
                    return CreateLightChecker();
                case "PawnLocation":
                    return CreateLocationChecker();
                case "PawnDraft":
                    return CreateDraftChecker();
                case "PawnJob":
                    return CreateJobChecker();
                case "PawnSeason":
                    return CreateSeasonChecker();
                case "PawnWeather":
                    return CreateWeatherChecker();
                case "PawnApparel":
                case string s when s.StartsWith("PawnApparel_"):
                    return CreateApparelChecker();
                case "PawnMood":
                    return CreateMoodChecker();
                case "PawnSpaceHabitat":
                    return CreateSpaceHabitatChecker();
                case "PawnNearbyMechanoidChecker":
                case "PawnNearbyLivingThingChecker":
                    return CreateNearbyLivingThingChecker();
                case "PawnDiet":
                case string s when s.StartsWith("PawnDiet_"):
                    return CreateDietChecker(checkerId);
                default:
                    // 注册检测器可能保留上下文或替换字典，整组继续使用独立实例。
                    usesRegistryChecker = true;
                    // 注册中心中的检测器，创建默认实例（参数通过Context传递）
                    if (ConditionCheckerRegistry.HasChecker(checkerId))
                    {
                        return ConditionCheckerRegistry.GetChecker(checkerId);
                    }
                    return null;
            }
        }

        /// <summary>
        /// 创建并配置明暗检测器
        /// </summary>
        private PawnLightChecker CreateLightChecker()
        {
            var checker = new PawnLightChecker();
            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key)) continue;
                    switch (param.key)
                    {
                        case "requireDarkness":
                            if (bool.TryParse(param.value, out bool requireDark))
                                checker.RequireDarkness = requireDark;
                            break;
                        case "darknessThreshold":
                            if (float.TryParse(param.value, out float threshold))
                                checker.DarknessThreshold = threshold;
                            break;
                    }
                }
            }
            return checker;
        }

        /// <summary>
        /// 创建并配置时段检测器
        /// </summary>
        private PawnTimeOfDayChecker CreateTimeOfDayChecker()
        {
            var checker = new PawnTimeOfDayChecker();
            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key)) continue;
                    switch (param.key)
                    {
                        case "mode":
                            if (param.value == "night")
                                checker.Mode = PawnTimeOfDayChecker.TimeOfDayMode.Nighttime;
                            else if (param.value == "day")
                                checker.Mode = PawnTimeOfDayChecker.TimeOfDayMode.Daytime;
                            break;
                        case "startHour":
                            if (int.TryParse(param.value, out int startH))
                            {
                                checker.DaytimeStartPercent = startH / 24f;
                                checker.UseCustomHours = true;
                            }
                            break;
                        case "endHour":
                            if (int.TryParse(param.value, out int endH))
                            {
                                checker.DaytimeEndPercent = endH / 24f;
                                checker.UseCustomHours = true;
                            }
                            break;
                    }
                }
            }
            return checker;
        }

        /// <summary>
        /// 创建并配置位置检测器
        /// </summary>
        private PawnLocationChecker CreateLocationChecker()
        {
            var checker = new PawnLocationChecker();
            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key)) continue;
                    switch (param.key)
                    {
                        case "requireIndoors":
                            if (bool.TryParse(param.value, out bool requireIndoors))
                                checker.Mode = requireIndoors
                                    ? PawnLocationChecker.LocationCheckMode.Indoor
                                    : PawnLocationChecker.LocationCheckMode.Outdoor;
                            break;
                    }
                }
            }
            return checker;
        }

        /// <summary>
        /// 创建并配置征召状态检测器
        /// </summary>
        private PawnDraftChecker CreateDraftChecker()
        {
            var checker = new PawnDraftChecker();
            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key)) continue;
                    switch (param.key)
                    {
                        case "requireDrafted":
                            if (bool.TryParse(param.value, out bool requireDrafted))
                                checker.RequireDrafted = requireDrafted;
                            break;
                    }
                }
            }
            return checker;
        }

        /// <summary>
        /// 创建并配置工作状态检测器
        /// </summary>
        private PawnJobChecker CreateJobChecker()
        {
            var checker = new PawnJobChecker();
            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key)) continue;
                    switch (param.key)
                    {
                        case "requireJob":
                            if (bool.TryParse(param.value, out bool requireJob))
                                checker.RequireJob = requireJob;
                            break;
                        case "requirePlayerForced":
                            if (bool.TryParse(param.value, out bool requirePlayerForced))
                                checker.RequirePlayerForced = requirePlayerForced;
                            break;
                    }
                }
            }
            return checker;
        }

        /// <summary>
        /// 创建并配置季节检测器
        /// </summary>
        private PawnSeasonChecker CreateSeasonChecker()
        {
            var checker = new PawnSeasonChecker();
            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key)) continue;
                    switch (param.key)
                    {
                        case "requiredSeason":
                            checker.RequiredSeason = param.value switch
                            {
                                "spring" => Season.Spring,
                                "summer" => Season.Summer,
                                "fall" => Season.Fall,
                                "winter" => Season.Winter,
                                _ => Season.Spring
                            };
                            break;
                        case "checkWarmSeason":
                            if (bool.TryParse(param.value, out bool warm))
                                checker.CheckWarmSeason = warm;
                            break;
                        case "checkColdSeason":
                            if (bool.TryParse(param.value, out bool cold))
                                checker.CheckColdSeason = cold;
                            break;
                    }
                }
            }
            return checker;
        }

        /// <summary>
        /// 创建并配置天气检测器
        /// </summary>
        private PawnWeatherChecker CreateWeatherChecker()
        {
            var checker = new PawnWeatherChecker();
            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key)) continue;
                    switch (param.key)
                    {
                        case "mode":
                            checker.Mode = param.value switch
                            {
                                "rain" or "raining" => PawnWeatherChecker.WeatherCheckMode.Raining,
                                "clear" => PawnWeatherChecker.WeatherCheckMode.Clear,
                                "specific" => PawnWeatherChecker.WeatherCheckMode.SpecificWeather,
                                _ => PawnWeatherChecker.WeatherCheckMode.Raining
                            };
                            break;
                    }
                }
            }
            return checker;
        }

        /// <summary>
        /// 创建并配置服装/裸体检测器
        /// </summary>
        private PawnApparelChecker CreateApparelChecker()
        {
            var checker = new PawnApparelChecker();
            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key)) continue;
                    switch (param.key)
                    {
                        case "mode":
                            checker.Mode = param.value switch
                            {
                                "naked" => ApparelCheckMode.Naked,
                                "poorApparel" => ApparelCheckMode.PoorApparel,
                                "missingApparel" => ApparelCheckMode.MissingApparelOnBodyPart,
                                "specificApparel" => ApparelCheckMode.WearingSpecificApparel,
                                "qualityBelow" => ApparelCheckMode.ApparelQualityBelowThreshold,
                                "coverageBelow" => ApparelCheckMode.ApparelCoverageBelowThreshold,
                                _ => ApparelCheckMode.Naked
                            };
                            break;
                        case "coverageThreshold":
                            if (float.TryParse(param.value, out float coverage))
                                checker.CoverageThreshold = coverage;
                            break;
                    }
                }
            }
            return checker;
        }

        /// <summary>
        /// 创建并配置心情值检测器
        /// </summary>
        private PawnMoodChecker CreateMoodChecker()
        {
            var checker = new PawnMoodChecker();
            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key)) continue;
                    switch (param.key)
                    {
                        case "minMood":
                            if (float.TryParse(param.value, out float min))
                                checker.MinMood = min;
                            break;
                        case "maxMood":
                            if (float.TryParse(param.value, out float max))
                                checker.MaxMood = max;
                            break;
                    }
                }
            }
            return checker;
        }

        /// <summary>
        /// 创建并配置太空环境检测器
        /// </summary>
        private PawnSpaceHabitatChecker CreateSpaceHabitatChecker()
        {
            var checker = new PawnSpaceHabitatChecker();
            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key)) continue;
                    switch (param.key)
                    {
                        case "mode":
                            checker.Mode = param.value?.ToLowerInvariant() switch
                            {
                                "inspace" or "space" => PawnSpaceHabitatChecker.SpaceCheckMode.InSpace,
                                "onsurface" or "surface" or "ground" => PawnSpaceHabitatChecker.SpaceCheckMode.OnSurface,
                                _ => PawnSpaceHabitatChecker.SpaceCheckMode.InSpace
                            };
                            break;
                        case "specificBiome":
                            checker.SpecificBiomeDefName = param.value;
                            break;
                    }
                }
            }
            return checker;
        }

        /// <summary>
        /// 创建并配置饮食状态检测器
        /// 支持从 checkerId 中解析模式（如 PawnDiet_Starving），也支持从 checkerParameters 配置
        /// </summary>
        private PawnDietChecker CreateDietChecker(string checkerId)
        {
            var checker = new PawnDietChecker();

            // 先尝试从 checkerId 后缀解析模式（格式：PawnDiet_ModeName）
            if (!string.IsNullOrEmpty(checkerId) && checkerId.StartsWith("PawnDiet_"))
            {
                string modeStr = checkerId.Substring("PawnDiet_".Length);
                if (System.Enum.TryParse<DietCheckMode>(modeStr, true, out var parsedMode))
                {
                    checker.Mode = parsedMode;
                }
            }

            // 再从 checkerParameters 配置（参数优先级高于ID解析）
            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key)) continue;
                    switch (param.key)
                    {
                        case "mode":
                            checker.Mode = param.value?.ToLowerInvariant() switch
                            {
                                "aterawfood" or "rawfood" or "raw" => DietCheckMode.AteRawFood,
                                "atecannibalfood" or "cannibal" => DietCheckMode.AteCannibalFood,
                                "ateinsectmeat" or "insect" => DietCheckMode.AteInsectMeat,
                                "atelowqualityfood" or "lowquality" => DietCheckMode.AteLowQualityFood,
                                "starving" or "hungry" => DietCheckMode.Starving,
                                "malnourished" or "malnutrition" => DietCheckMode.Malnourished,
                                "atespecificfoodtype" or "specificfood" => DietCheckMode.AteSpecificFoodType,
                                "violateddietaryrestriction" or "dietviolation" or "violation" => DietCheckMode.ViolatedDietaryRestriction,
                                _ => checker.Mode
                            };
                            break;
                        case "maxFoodMoodOffset":
                            if (float.TryParse(param.value, out float maxOffset))
                                checker.MaxFoodMoodOffset = maxOffset;
                            break;
                        case "starvationThreshold":
                            if (float.TryParse(param.value, out float starveThresh))
                                checker.StarvationThreshold = starveThresh;
                            break;
                        case "malnourishedThreshold":
                            if (float.TryParse(param.value, out float malnThresh))
                                checker.MalnourishedThreshold = malnThresh;
                            break;
                        case "timeWindow":
                            if (int.TryParse(param.value, out int window))
                                checker.TimeWindow = window;
                            break;
                        case "ignoreCannibalThoughts":
                            if (bool.TryParse(param.value, out bool ignoreCann))
                                checker.IgnoreCannibalThoughts = ignoreCann;
                            break;
                        case "targetFoodDefs":
                            checker.TargetFoodDefNames = [.. param.value
                                .Split(',')
                                .Select(s => s.Trim())
                                .Where(s => s.Length > 0)];
                            break;
                    }
                }
            }
            return checker;
        }

        /// <summary>
        /// 创建并配置附近生命体检测器
        /// </summary>
        private PawnNearbyLivingThingChecker CreateNearbyLivingThingChecker()
        {
            var checker = new PawnNearbyLivingThingChecker();
            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key)) continue;
                    switch (param.key)
                    {
                        case "targetKinds":
                            checker.TargetKinds = ParseTargetKinds(param.value);
                            break;
                        case "checkMode":
                            checker.CheckMode = ParseCheckMode(param.value);
                            break;
                        case "hostileMode":
                            checker.HostileMode = ParseHostileMode(param.value);
                            break;
                        case "requireWild":
                            if (bool.TryParse(param.value, out bool wild))
                                checker.RequireWild = wild;
                            break;
                        case "traitDefs":
                            checker.RequiredTraitDefNames = [.. param.value
                                .Split(',')
                                .Select(s => s.Trim())
                                .Where(s => s.Length > 0)];
                            break;
                        case "detectionRadius":
                            if (float.TryParse(param.value, out float radius))
                                checker.DetectionRadius = radius;
                            break;
                        case "minCount":
                            if (int.TryParse(param.value, out int minCnt))
                                checker.MinCount = minCnt;
                            break;
                        case "maxCount":
                            if (int.TryParse(param.value, out int maxCnt))
                                checker.MaxCount = maxCnt;
                            break;
                        case "mode":
                            (checker.CheckMode, checker.HostileMode) = param.value switch
                            {
                                "any" or "hasNearby" => (NearbyLivingThingCheckMode.HasTarget, HostileFilterMode.Any),
                                "hostile" => (NearbyLivingThingCheckMode.HasHostileTarget, HostileFilterMode.Any),
                                "friendly" => (NearbyLivingThingCheckMode.HasFriendlyTarget, HostileFilterMode.Any),
                                "count" => (NearbyLivingThingCheckMode.CountTargets, HostileFilterMode.Any),
                                _ => (NearbyLivingThingCheckMode.HasTarget, HostileFilterMode.Any)
                            };
                            if (checker.TargetKinds == LivingThingKind.All)
                                checker.TargetKinds = LivingThingKind.Mechanoid;
                            break;
                    }
                }
            }
            return checker;
        }

        /// <summary>
        /// 评估单个条件检测器（使用缓存的检测器实例）
        /// 性能优化：检测器在初始化时创建并配置，Tick时直接复用，零GC分配
        /// </summary>
        private bool EvaluateSingleChecker(Pawn pawn, string checkerId)
        {
            // 确保检测器已初始化
            EnsureCheckersInitialized();

            // 季节检测器多阶段模式特殊处理
            if (checkerId == "PawnSeason" && Props.multiStageMode)
            {
                return EvaluateSeason(pawn);
            }

            // 殖民地崩溃计数多阶段模式特殊处理（与PawnSeason一致）
            // 该检测器没有对应的独立检测器类，阶段细分由EvaluateConditionCheckerAsInt处理
            // 初始检查时只需判断"是否有人崩溃"，避免走入注册中心产生无效警告
            if (checkerId == "PawnColonyMentalStateCount" && Props.multiStageMode)
            {
                return EvaluateColonyMentalStateCount(pawn) > 0;
            }

            // 使用缓存的单检测器
            var checker = cachedSingleChecker;
            if (checker == null)
            {
                if (!ConditionCheckerRegistry.HasChecker(checkerId))
                {
                    LogUtil.Warning($"[QING DynamicTrigger] 未找到检测器: {checkerId}");
                    return false;
                }
                usesRegistryChecker = true;
                checker = ConditionCheckerRegistry.GetChecker(checkerId);
            }

            using var lease = CreateCheckerContext(pawn);
            return checker.Check(lease.Context);
        }

        /// <summary>
        /// 评估明暗检测器：使用缓存的检测器实例
        /// </summary>
        private bool EvaluateLight(Pawn pawn)
        {
            EnsureCheckersInitialized();
            var context = new ConditionCheckContext(pawn);
            return cachedSingleChecker?.Check(context) ?? false;
        }

        /// <summary>
        /// 评估时段检测器：创建PawnTimeOfDayChecker实例，从Props.checkerParameters配置属性后调用
        /// </summary>
        private bool EvaluateTimeOfDay(Pawn pawn)
        {
            var checker = new PawnTimeOfDayChecker();
            var context = new ConditionCheckContext(pawn);

            // 从Props.checkerParameters读取配置参数并设置到检测器属性
            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key))
                        continue;

                    switch (param.key)
                    {
                        case "mode":
                            if (param.value == "night")
                                checker.Mode = PawnTimeOfDayChecker.TimeOfDayMode.Nighttime;
                            else if (param.value == "day")
                                checker.Mode = PawnTimeOfDayChecker.TimeOfDayMode.Daytime;
                            break;
                        case "startHour":
                            if (int.TryParse(param.value, out int startH))
                            {
                                checker.DaytimeStartPercent = startH / 24f;
                                checker.UseCustomHours = true;
                            }
                            break;
                        case "endHour":
                            if (int.TryParse(param.value, out int endH))
                            {
                                checker.DaytimeEndPercent = endH / 24f;
                                checker.UseCustomHours = true;
                            }
                            break;
                    }
                }
            }

            return checker.Check(context);
        }

        /// <summary>
        /// 评估位置检测器：创建PawnLocationChecker实例，从Props.checkerParameters配置属性后调用
        /// </summary>
        private bool EvaluateLocation(Pawn pawn)
        {
            var checker = new PawnLocationChecker();
            var context = new ConditionCheckContext(pawn);

            // 从Props.checkerParameters读取配置参数并设置到检测器属性
            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key))
                        continue;

                    switch (param.key)
                    {
                        case "requireIndoors":
                            if (bool.TryParse(param.value, out bool requireIndoors))
                            {
                                checker.Mode = requireIndoors
                                    ? PawnLocationChecker.LocationCheckMode.Indoor
                                    : PawnLocationChecker.LocationCheckMode.Outdoor;
                            }
                            break;
                    }
                }
            }

            return checker.Check(context);
        }

        /// <summary>
        /// 评估征召状态检测器：创建PawnDraftChecker实例，从Props.checkerParameters配置属性后调用
        /// </summary>
        private bool EvaluateDraft(Pawn pawn)
        {
            var checker = new PawnDraftChecker();
            var context = new ConditionCheckContext(pawn);

            // 从Props.checkerParameters读取配置参数并设置到检测器属性
            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key))
                        continue;

                    switch (param.key)
                    {
                        case "requireDrafted":
                            if (bool.TryParse(param.value, out bool requireDrafted))
                            {
                                checker.RequireDrafted = requireDrafted;
                            }
                            break;
                    }
                }
            }

            return checker.Check(context);
        }

        /// <summary>
        /// 评估工作状态检测器：创建PawnJobChecker实例，从Props.checkerParameters配置属性后调用
        /// </summary>
        private bool EvaluateJob(Pawn pawn)
        {
            var checker = new PawnJobChecker();
            var context = new ConditionCheckContext(pawn);

            // 从Props.checkerParameters读取配置参数并设置到检测器属性
            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key))
                        continue;

                    switch (param.key)
                    {
                        case "requireJob":
                            if (bool.TryParse(param.value, out bool requireJob))
                            {
                                checker.RequireJob = requireJob;
                            }
                            break;
                        case "requirePlayerForced":
                            if (bool.TryParse(param.value, out bool requirePlayerForced))
                            {
                                checker.RequirePlayerForced = requirePlayerForced;
                            }
                            break;
                    }
                }
            }

            return checker.Check(context);
        }

        /// <summary>
        /// 评估季节检测器：创建PawnSeasonChecker实例，从Props.checkerParameters配置属性后调用
        /// 支持参数：requiredSeason(spring/summer/fall/winter), checkWarmSeason, checkColdSeason
        /// </summary>
        private bool EvaluateSeason(Pawn pawn)
        {
            var checker = new PawnSeasonChecker();
            var context = new ConditionCheckContext(pawn);

            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key))
                        continue;

                    switch (param.key)
                    {
                        case "requiredSeason":
                            checker.RequiredSeason = param.value switch
                            {
                                "spring" => Season.Spring,
                                "summer" => Season.Summer,
                                "fall" => Season.Fall,
                                "winter" => Season.Winter,
                                _ => Season.Spring
                            };
                            break;
                        case "checkWarmSeason":
                            if (bool.TryParse(param.value, out bool warm))
                                checker.CheckWarmSeason = warm;
                            break;
                        case "checkColdSeason":
                            if (bool.TryParse(param.value, out bool cold))
                                checker.CheckColdSeason = cold;
                            break;
                    }
                }
            }

            return checker.Check(context);
        }

        /// <summary>
        /// 多阶段模式下的季节评估
        /// 返回当前季节的索引值：0=春, 1=夏, 2=秋, 3=冬
        /// 用于四季动态效果切换
        /// </summary>
        private int EvaluateSeasonAsInt(Pawn pawn)
        {
            if (pawn.Map == null) return 0;

            Season currentSeason = GenLocalDate.Season(pawn);
            return currentSeason switch
            {
                Season.Spring => 0,
                Season.Summer => 1,
                Season.Fall => 2,
                Season.Winter => 3,
                _ => 0
            };
        }

        /// <summary>
        /// 评估殖民地精神崩溃计数（多阶段模式）
        /// 扫描殖民地中正在精神崩溃的自由殖民者数量，返回0~5的阶段索引
        /// 0 = 无人崩溃（索然无味/属性降低）
        /// 1~5 = 对应人数的增益阶段，5封顶
        /// </summary>
        private int EvaluateColonyMentalStateCount(Pawn pawn)
        {
            // 性能过滤：只对玩家派系生效，敌对方不浪费殖民地扫描
            if (pawn.Faction != Faction.OfPlayer)
                return 0;

            int count = 0;

            // 地图场景：扫描地图上的自由殖民者
            if (pawn.Map != null)
            {
                List<Pawn> colonists = pawn.Map.mapPawns.FreeColonists;
                for (int i = 0; i < colonists.Count; i++)
                {
                    Pawn p = colonists[i];
                    if (p != pawn && p.InMentalState)
                    {
                        count++;
                        if (count >= 5) return 5;
                    }
                }
            }
            // 远征队场景：扫描商队成员
            else if (pawn.IsCaravanMember())
            {
                Caravan caravan = pawn.GetCaravan();
                if (caravan != null)
                {
                    List<Pawn> pawns = caravan.PawnsListForReading;
                    for (int i = 0; i < pawns.Count; i++)
                    {
                        Pawn p = pawns[i];
                        if (p.IsFreeColonist && p != pawn && p.InMentalState)
                        {
                            count++;
                            if (count >= 5) return 5;
                        }
                    }
                }
            }

            return count;
        }

        /// <summary>
        /// 评估天气检测器：创建PawnWeatherChecker实例，从Props.checkerParameters配置属性后调用
        /// 支持参数：mode(rain/clear/specific)
        /// </summary>
        private bool EvaluateWeather(Pawn pawn)
        {
            var checker = new PawnWeatherChecker();
            var context = new ConditionCheckContext(pawn);

            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key))
                        continue;

                    switch (param.key)
                    {
                        case "mode":
                            checker.Mode = param.value switch
                            {
                                "rain" or "raining" => PawnWeatherChecker.WeatherCheckMode.Raining,
                                "clear" => PawnWeatherChecker.WeatherCheckMode.Clear,
                                "specific" => PawnWeatherChecker.WeatherCheckMode.SpecificWeather,
                                _ => PawnWeatherChecker.WeatherCheckMode.Raining
                            };
                            break;
                    }
                }
            }

            return checker.Check(context);
        }

        /// <summary>
        /// 评估服装/裸体检测器：创建PawnApparelChecker实例，从Props.checkerParameters配置属性后调用
        /// 支持参数：mode(naked/poorApparel/missingApparel/specificApparel/qualityBelow/coverageBelow)
        /// </summary>
        private bool EvaluateApparel(Pawn pawn)
        {
            var checker = new PawnApparelChecker();
            var context = new ConditionCheckContext(pawn);

            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key))
                        continue;

                    switch (param.key)
                    {
                        case "mode":
                            checker.Mode = param.value switch
                            {
                                "naked" => ApparelCheckMode.Naked,
                                "poorApparel" => ApparelCheckMode.PoorApparel,
                                "missingApparel" => ApparelCheckMode.MissingApparelOnBodyPart,
                                "specificApparel" => ApparelCheckMode.WearingSpecificApparel,
                                "qualityBelow" => ApparelCheckMode.ApparelQualityBelowThreshold,
                                "coverageBelow" => ApparelCheckMode.ApparelCoverageBelowThreshold,
                                _ => ApparelCheckMode.Naked
                            };
                            break;
                        case "coverageThreshold":
                            if (float.TryParse(param.value, out float coverage))
                                checker.CoverageThreshold = coverage;
                            break;
                    }
                }
            }

            return checker.Check(context);
        }

        /// <summary>
        /// 评估心情值检测器：创建PawnMoodChecker实例，从Props.checkerParameters配置属性后调用
        /// 支持参数：minMood(0-100), maxMood(0-100)
        /// </summary>
        private bool EvaluateMood(Pawn pawn)
        {
            var checker = new PawnMoodChecker();
            var context = new ConditionCheckContext(pawn);

            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key))
                        continue;

                    switch (param.key)
                    {
                        case "minMood":
                            if (float.TryParse(param.value, out float min))
                                checker.MinMood = min;
                            break;
                        case "maxMood":
                            if (float.TryParse(param.value, out float max))
                                checker.MaxMood = max;
                            break;
                    }
                }
            }

            return checker.Check(context);
        }

        /// <summary>
        /// 评估太空环境检测器：创建PawnSpaceHabitatChecker实例，从Props.checkerParameters配置属性后调用
        /// 支持参数：
        /// - mode: 检测模式 (inSpace/onSurface, 默认inSpace)
        /// - specificBiome: 特定biome匹配（可选，如"Orbit"）
        /// </summary>
        private bool EvaluateSpaceHabitat(Pawn pawn)
        {
            var checker = new PawnSpaceHabitatChecker();
            var context = new ConditionCheckContext(pawn);

            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key))
                        continue;

                    switch (param.key)
                    {
                        case "mode":
                            checker.Mode = param.value?.ToLowerInvariant() switch
                            {
                                "inspace" or "space" => PawnSpaceHabitatChecker.SpaceCheckMode.InSpace,
                                "onsurface" or "surface" or "ground" => PawnSpaceHabitatChecker.SpaceCheckMode.OnSurface,
                                _ => PawnSpaceHabitatChecker.SpaceCheckMode.InSpace
                            };
                            break;
                        case "specificBiome":
                            checker.SpecificBiomeDefName = param.value;
                            break;
                    }
                }
            }

            return checker.Check(context);
        }

        /// <summary>
        /// 评估附近生命体检测器（统一版）：创建PawnNearbyLivingThingChecker实例，从Props.checkerParameters配置属性后调用
        /// 替代原来的 PawnNearbyMechanoidChecker / PawnNearbyAnimalChecker / PawnNearbyPawnChecker
        ///
        /// 支持参数：
        /// - targetKinds: 目标类型 (humanlike/animal/mechanoid/all, 默认all)
        /// - checkMode: 检测模式 (hasTarget/countTargets/hasHostileTarget/hasFriendlyTarget/hasWildTarget/hasTargetWithTrait, 默认hasTarget)
        /// - detectionRadius: 检测半径格数 (默认10)
        /// - minCount: 最小数量 (默认1)
        /// - maxCount: 最大数量 (-1=无限制)
        /// - hostileMode: 敌对过滤 (any/hostileOnly/nonHostile/sameFactionOnly, 默认any)
        /// - requireWild: 是否要求野生动物 (true/false, 默认false)
        /// - traitDefs: 需要的特性Def名称列表 (逗号分隔, 用于hasTargetWithTrait模式)
        ///
        /// 向后兼容：旧参数 mode/hostile/friendly 仍被支持并自动映射到新参数体系
        /// </summary>
        private bool EvaluateNearbyLivingThing(Pawn pawn)
        {
            var checker = new PawnNearbyLivingThingChecker();
            var context = new ConditionCheckContext(pawn);

            if (Props.checkerParameters != null)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param == null || string.IsNullOrEmpty(param.key))
                        continue;

                    switch (param.key)
                    {
                        // === 新版统一参数 ===

                        case "targetKinds":
                            // 解析目标类型（支持逗号分隔的组合值）
                            checker.TargetKinds = ParseTargetKinds(param.value);
                            break;

                        case "checkMode":
                            checker.CheckMode = ParseCheckMode(param.value);
                            break;

                        case "hostileMode":
                            checker.HostileMode = ParseHostileMode(param.value);
                            break;

                        case "requireWild":
                            if (bool.TryParse(param.value, out bool wild))
                                checker.RequireWild = wild;
                            break;

                        case "traitDefs":
                            // 逗号分隔的特性Def名称列表
                            checker.RequiredTraitDefNames = [.. param.value
                                .Split(',')
                                .Select(s => s.Trim())
                                .Where(s => s.Length > 0)];
                            break;

                        // === 通用参数（新旧通用） ===

                        case "detectionRadius":
                            if (float.TryParse(param.value, out float radius))
                                checker.DetectionRadius = radius;
                            break;

                        case "minCount":
                            if (int.TryParse(param.value, out int minCnt))
                                checker.MinCount = minCnt;
                            break;

                        case "maxCount":
                            if (int.TryParse(param.value, out int maxCnt))
                                checker.MaxCount = maxCnt;
                            break;

                        // === 向后兼容：旧版机械体检测器参数 ===

                        case "mode":
                            // 旧版mode映射到新版checkMode + hostileMode
                            (checker.CheckMode, checker.HostileMode) = param.value switch
                            {
                                "any" or "hasNearby" => (NearbyLivingThingCheckMode.HasTarget, HostileFilterMode.Any),
                                "hostile" => (NearbyLivingThingCheckMode.HasHostileTarget, HostileFilterMode.Any),
                                "friendly" => (NearbyLivingThingCheckMode.HasFriendlyTarget, HostileFilterMode.Any),
                                "count" => (NearbyLivingThingCheckMode.CountTargets, HostileFilterMode.Any),
                                _ => (NearbyLivingThingCheckMode.HasTarget, HostileFilterMode.Any)
                            };
                            // 旧ID默认目标类型为机械体
                            if (checker.TargetKinds == LivingThingKind.All)
                                checker.TargetKinds = LivingThingKind.Mechanoid;
                            break;
                    }
                }
            }

            return checker.Check(context);
        }

        #region 参数解析工具方法

        /// <summary>
        /// 解析目标类型字符串为 LivingThingKind 枚举
        /// 支持单个值或逗号分隔的组合值
        /// </summary>
        private static LivingThingKind ParseTargetKinds(string value)
        {
            if (string.IsNullOrEmpty(value))
                return LivingThingKind.All;

            LivingThingKind result = LivingThingKind.None;
            var parts = value.Split(',');

            foreach (var part in parts)
            {
                string trimmed = part.Trim().ToLowerInvariant();
                result |= trimmed switch
                {
                    "humanlike" or "human" or "pawn" => LivingThingKind.Humanlike,
                    "animal" or "creature" => LivingThingKind.Animal,
                    "mechanoid" or "mech" => LivingThingKind.Mechanoid,
                    "all" or "any" => LivingThingKind.All,
                    _ => LivingThingKind.None
                };
            }

            // 如果解析结果为空，默认返回All
            return result == LivingThingKind.None ? LivingThingKind.All : result;
        }

        /// <summary>
        /// 解析检测模式字符串为 NearbyLivingThingCheckMode 枚举
        /// </summary>
        private static NearbyLivingThingCheckMode ParseCheckMode(string value)
        {
            return value?.ToLowerInvariant() switch
            {
                "hastarget" or "hasnearby" or "has" or "any" => NearbyLivingThingCheckMode.HasTarget,
                "counttargets" or "count" => NearbyLivingThingCheckMode.CountTargets,
                "hastargetwithtrait" or "withtrait" or "trait" => NearbyLivingThingCheckMode.HasTargetWithTrait,
                "hashostiletarget" or "hostile" => NearbyLivingThingCheckMode.HasHostileTarget,
                "hasfriendlytarget" or "friendly" => NearbyLivingThingCheckMode.HasFriendlyTarget,
                "haswildtarget" or "wild" => NearbyLivingThingCheckMode.HasWildTarget,
                _ => NearbyLivingThingCheckMode.HasTarget
            };
        }

        /// <summary>
        /// 解析敌对性过滤模式字符串为 HostileFilterMode 枚举
        /// </summary>
        private static HostileFilterMode ParseHostileMode(string value)
        {
            return value?.ToLowerInvariant() switch
            {
                "any" or "none" => HostileFilterMode.Any,
                "hostileonly" or "hostile" => HostileFilterMode.HostileOnly,
                "nonhostile" or "neutral" => HostileFilterMode.NonHostile,
                "samefactiononly" or "samefaction" or "ally" => HostileFilterMode.SameFactionOnly,
                _ => HostileFilterMode.Any
            };
        }

        #endregion

        private bool EvaluateMultipleCheckers(Pawn pawn)
        {
            // 确保检测器已初始化并缓存
            EnsureCheckersInitialized();

            var checkers = cachedMultiCheckers;
            if (checkers == null || checkers.Length == 0)
                return false;

            using var lease = CreateCheckerContext(pawn);
            var context = lease.Context;

            if (Props.conditionLogic == QING_ConditionLogic.Or)
            {
                foreach (var checker in checkers)
                {
                    if (checker != null && checker.Check(context))
                    {
                        return true;
                    }
                }
                return false;
            }
            else
            {
                foreach (var checker in checkers)
                {
                    if (checker == null || !checker.Check(context))
                    {
                        return false;
                    }
                }
                return true;
            }
        }

        // 仅内建的同步检测器借用。检测期间槽位为空，重入时不会改写外层的角色和参数。
        private readonly ref struct CheckerLease(ConditionCheckContext context, bool reusable)
        {
            internal readonly ConditionCheckContext Context = context;
            public void Dispose()
            {
                if (!reusable) return;
                Context.Room = null;
                Context.Map = null;
                Context.Pawn = null;
                Context.Source = null;
                Context.Instigator = null;
                Context.DamageInfo = null;
                Context.ResultDetail = null;
                Context.IsConditionMet = false;
                Context.ExtraData.Clear();
                spareContext = Context;
            }
        }

        private CheckerLease CreateCheckerContext(Pawn pawn)
        {
            var context = usesRegistryChecker ? null : spareContext;
            if (context == null)
                context = new ConditionCheckContext(pawn);
            else
            {
                spareContext = null;
                context.Pawn = pawn;
                context.CurrentTick = GenTicks.TicksGame;
            }
            context.IncludeDetail = false;

            if (Props.checkerParameters != null && Props.checkerParameters.Count > 0)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param != null && !string.IsNullOrEmpty(param.key))
                    {
                        context.SetExtraData(param.key, param.value);
                    }
                }
            }

            return new CheckerLease(context, !usesRegistryChecker);
        }

        // ═══════════════════════════════════════════════════════════
        // 过滤条件检查
        // ═══════════════════════════════════════════════════════════

        private bool CheckFilterConditions(Pawn pawn)
        {
            if (Props.requireDrafted && !pawn.Drafted) return false;
            if (Props.requireNotDrafted && pawn.Drafted) return false;
            return true;
        }

        // ═══════════════════════════════════════════════════════════
        // 配置验证和初始化
        // ═══════════════════════════════════════════════════════════

        private void ValidateConfiguration()
        {
            if (Props.triggerType == QING_DynamicTriggerType.None)
            {
                LogUtil.Warning($"[QING DynamicTrigger] triggerType为None，组件将不会触发任何效果 ({GetDebugLabel()})");
            }

            if (Props.effectDurationTicks < 0)
            {
                LogUtil.Warning($"[QING DynamicTrigger] effectDurationTicks不能为负数，已重置为0 ({GetDebugLabel()})");
                Props.effectDurationTicks = 0;
            }
        }

        private void PerformInitialCheck()
        {
            Pawn pawn = parent?.pawn;
            if (pawn == null || pawn.Dead || pawn.Destroyed)
            {
                isActive = false;
                return;
            }

            // 初始条件检测：设置初始的effectEndTime
            try
            {
                if (!CheckFilterConditions(pawn)) return;

                bool conditionMet = EvaluateCondition(pawn);
                if (conditionMet)
                {
                    int currentTick = Find.TickManager.TicksGame;
                    effectEndTime = currentTick + Props.effectDurationTicks;
                    lastTriggerTick = currentTick;
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING DynamicTrigger] 初始检测异常 ({GetDebugLabel()}): {ex}");
            }
        }

        private string GetDebugLabel()
        {
            return parent?.def?.defName ?? "Unknown";
        }
    }
}
