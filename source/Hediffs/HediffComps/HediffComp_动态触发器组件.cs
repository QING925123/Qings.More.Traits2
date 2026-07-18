using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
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
        private Dictionary<int, int> stageEndTimes = [];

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
            if (stageEndTimes.TryGetValue(currentMultiStageIndex, out int endTime) && currentTick < endTime)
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
            base.CompPostPostAdd(dinfo);
            try
            {
                ValidateConfiguration();
                PerformInitialCheck();
            }
            catch (Exception ex)
            {
                Log.Error($"[QING DynamicTrigger] 初始化异常 ({GetDebugLabel()}): {ex.Message}");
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
                    int stageIndex = EvaluateConditionAsInt(pawn);

                    // 限制在有效范围内
                    stageIndex = Math.Max(0, Math.Min(stageIndex, Props.stageCount - 1));

                    // 如果阶段发生变化或需要更新时间窗口
                    if (stageIndex != currentMultiStageIndex)
                    {
                        currentMultiStageIndex = stageIndex;
                        int currentTick = Find.TickManager.TicksGame;
                        if (!stageEndTimes.ContainsKey(stageIndex))
                        {
                            stageEndTimes[stageIndex] = 0;
                        }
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
                Log.Error($"[QING DynamicTrigger] Tick异常 ({GetDebugLabel()}): {ex.Message}");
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
                    Scribe_Collections.Look(ref stageEndTimes, "dt_stageEndTimes", LookMode.Value, LookMode.Value);
                }

                if (Scribe.mode == LoadSaveMode.PostLoadInit)
                {
                    PerformInitialCheck();
                }
            }
            catch (Exception ex)
            {
                Log.Error($"[QING DynamicTrigger] 序列化异常 ({GetDebugLabel()}): {ex.Message}");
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
                    Log.Warning($"[QING DynamicTrigger] 未知的触发类型: {Props.triggerType}");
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

            Log.Warning($"[QING DynamicTrigger] triggerType=ConditionChecker 但未指定检测器ID ({GetDebugLabel()})");
            return false;
        }

        /// <summary>
        /// 评估单个条件检测器
        /// 直接创建检测器实例并从Props.checkerParameters配置参数后调用
        /// 因为注册中心的单例共享模式会导致参数传递不可靠
        /// </summary>
        private bool EvaluateSingleChecker(Pawn pawn, string checkerId)
        {
            // 时段检测器：直接创建实例，从Props读取参数
            if (checkerId == "PawnTimeOfDay")
            {
                return EvaluateTimeOfDay(pawn);
            }

            // 明暗检测器：直接创建实例，从Props读取参数
            if (checkerId == "PawnLight")
            {
                return EvaluateLight(pawn);
            }

            // 位置检测器：直接创建实例，从Props读取参数
            if (checkerId == "PawnLocation")
            {
                return EvaluateLocation(pawn);
            }

            // 征召状态检测器：直接创建实例，从Props读取参数
            if (checkerId == "PawnDraft")
            {
                return EvaluateDraft(pawn);
            }

            // 工作状态检测器：直接创建实例，从Props读取参数
            if (checkerId == "PawnJob")
            {
                return EvaluateJob(pawn);
            }

            // 季节检测器：直接创建实例，从Props读取参数
            if (checkerId == "PawnSeason")
            {
                return EvaluateSeason(pawn);
            }

            // 天气检测器：直接创建实例，从Props读取参数
            if (checkerId == "PawnWeather")
            {
                return EvaluateWeather(pawn);
            }

            // 服装/裸体检测器：直接创建实例，从Props读取参数
            // 注意：PawnApparelChecker的CheckerId是动态的("PawnApparel_" + Mode)，所以用StartsWith匹配
            if (checkerId == "PawnApparel" || checkerId.StartsWith("PawnApparel_"))
            {
                return EvaluateApparel(pawn);
            }

            // 心情值检测器：直接创建实例，从Props读取参数
            if (checkerId == "PawnMood")
            {
                return EvaluateMood(pawn);
            }

            // 太空环境检测器：直接创建实例，从Props读取参数
            if (checkerId == "PawnSpaceHabitat")
            {
                return EvaluateSpaceHabitat(pawn);
            }

            // 附近生命体检测器（统一版）：支持检测人类/动物/机械体
            // 兼容旧ID "PawnNearbyMechanoidChecker"，新代码请使用 "PawnNearbyLivingThingChecker"
            if (checkerId == "PawnNearbyMechanoidChecker" || checkerId == "PawnNearbyLivingThingChecker")
            {
                return EvaluateNearbyLivingThing(pawn);
            }

            if (!ConditionCheckerRegistry.HasChecker(checkerId))
            {
                Log.Warning($"[QING DynamicTrigger] 未找到检测器: {checkerId}");
                return false;
            }

            var context = CreateCheckerContext(pawn);
            return ConditionCheckerRegistry.Check(checkerId, context);
        }

        /// <summary>
        /// 评估明暗检测器：创建PawnLightChecker实例，从Props.checkerParameters配置属性后调用
        /// </summary>
        private bool EvaluateLight(Pawn pawn)
        {
            var checker = new PawnLightChecker();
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
                        case "requireDarkness":
                            if (bool.TryParse(param.value, out bool requireDark))
                            {
                                checker.RequireDarkness = requireDark;
                            }
                            break;
                        case "darknessThreshold":
                            if (float.TryParse(param.value, out float threshold))
                            {
                                checker.DarknessThreshold = threshold;
                            }
                            break;
                    }
                }
            }

            return checker.Check(context);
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
            var context = CreateCheckerContext(pawn);

            if (Props.conditionLogic == QING_ConditionLogic.Or)
            {
                foreach (var checkerId in Props.conditionCheckerIds)
                {
                    if (ConditionCheckerRegistry.HasChecker(checkerId))
                    {
                        if (ConditionCheckerRegistry.Check(checkerId, context))
                        {
                            return true;
                        }
                    }
                }
                return false;
            }
            else
            {
                foreach (var checkerId in Props.conditionCheckerIds)
                {
                    if (!ConditionCheckerRegistry.HasChecker(checkerId))
                    {
                        Log.Warning($"[QING DynamicTrigger] 未找到检测器: {checkerId}");
                        return false;
                    }

                    if (!ConditionCheckerRegistry.Check(checkerId, context))
                    {
                        return false;
                    }
                }
                return true;
            }
        }

        private ConditionCheckContext CreateCheckerContext(Pawn pawn)
        {
            var context = new ConditionCheckContext(pawn);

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

            return context;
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
                Log.Warning($"[QING DynamicTrigger] triggerType为None，组件将不会触发任何效果 ({GetDebugLabel()})");
            }

            if (Props.effectDurationTicks < 0)
            {
                Log.Warning($"[QING DynamicTrigger] effectDurationTicks不能为负数，已重置为0 ({GetDebugLabel()})");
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
                Log.Error($"[QING DynamicTrigger] 初始检测异常 ({GetDebugLabel()}): {ex.Message}");
            }
        }

        private string GetDebugLabel()
        {
            return parent?.def?.defName ?? "Unknown";
        }
    }
}
