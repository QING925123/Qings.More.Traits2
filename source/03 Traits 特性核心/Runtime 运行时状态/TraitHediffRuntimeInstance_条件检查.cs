using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{
    public partial class TraitHediffRuntimeInstance : IExposable
    {
        #region 条件检查 — 统一调度

        /// <summary>
        /// 检查是否满足应用状态的前提条件
        ///
        /// 统一调度架构（v4）：
        /// - 所有条件走 config.GetCheckerConfigs() 解析，一条循环遍历
        /// - 快捷字段（onlyWhenDrafted、minMood等）在配置层映射为 CheckerConfig
        /// - 新增条件只需在 GetCheckerConfigs() 加一行映射，无需动此方法
        ///
        /// 性能优化（继承v2/v3）：
        /// - 使用缓存的 ConditionCheckContext（复用对象，零GC）
        /// - 使用缓存的检测器实例（常见检测器仅创建一次）
        /// - 参数注入走 switch dispatch，零反射
        /// </summary>
        /// <summary>
        /// 每个 CheckerConfig 只创建并配置一次的检测器实例
        /// 检测器配置在 Def 加载期已固定，之后重复解析参数（float.TryParse / DefDatabase 查找）纯属浪费
        /// </summary>
        // 配置对象作为弱键。仅共享参数在解析后固定、角色数据由 context 提供的内置检测器。
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CheckerConfig, ConditionCheckerBase> sharedConditions = new();
        internal static void ResetSharedConditions() => sharedConditions.Clear();

        private static ConditionCheckerBase CreateShared(CheckerConfig cfg)
        {
            ConditionCheckerBase checker = cfg.CheckerId switch
            {
                "PawnLight" => new PawnLightChecker(),
                "PawnWeather" => new PawnWeatherChecker(),
                "PawnGameCondition" => new PawnGameConditionChecker(),
                "PawnSpaceHabitat" => new PawnSpaceHabitatChecker(),
                _ => new PawnMoodChecker()
            };
            ConfigureDynamicChecker(checker, cfg);
            _ = checker.GetCacheKey();
            return checker;
        }

        private Dictionary<CheckerConfig, ConditionCheckerBase> cachedCheckerByConfig;

        private bool CheckConditions(HediffApplicationConfig config)
        {
            var context = cachedContext;
            var checkerConfigs = config.GetCheckerConfigs();

            for (int i = 0; i < checkerConfigs.Count; i++)
            {
                var cfg = checkerConfigs[i];

                if (cachedCheckerByConfig == null)
                    cachedCheckerByConfig = new Dictionary<CheckerConfig, ConditionCheckerBase>();

                if (!cachedCheckerByConfig.TryGetValue(cfg, out var checker) || checker == null)
                {
                    if (cfg.CheckerId is "PawnLight" or "PawnWeather" or "PawnGameCondition" or "PawnSpaceHabitat" or "PawnMood")
                        checker = sharedConditions.GetValue(cfg, CreateShared);
                    else
                    {
                        checker = GetOrCreateCachedChecker(cfg);
                        ConfigureDynamicChecker(checker, cfg);
                    }
                    cachedCheckerByConfig[cfg] = checker;
                }

                // 执行检测
                if (!checker.Check(context))
                    return false;
            }

            return true;
        }

        #endregion

        #region 检测器缓存与参数注入

        /// <summary>
        /// 获取或创建缓存的检测器实例
        ///
        /// 性能策略：
        /// - 常见的固定检测器使用预先缓存的专用字段（零GC，零分配）
        /// - 动态检测器（PawnHediff_*、PawnNeed_*）按需创建
        /// - 除动态检测器外，无任何额外内存分配
        /// </summary>
        private ConditionCheckerBase GetOrCreateCachedChecker(CheckerConfig cfg)
        {
            switch (cfg.CheckerId)
            {
                // 参数化检测器每个配置独立持有实例（由 CheckConditions 按 cfg 缓存，只配置一次），
                // 避免多条配置共用同一实例时参数被后来者覆盖
                case "PawnDraft":          return cachedDraftChecker ??= new PawnDraftChecker();
                case "PawnColonyTrait":    return new PawnColonyTraitChecker();
                case "PawnSick":           return cachedSickChecker ??= new PawnSickChecker();
                case "PawnMentalState_InAnyMentalState": return new PawnMentalStateChecker();

                // 动态检测器（每个PawnNeed/PawnHediff有独立的CheckerId）
                case string s when s.StartsWith("PawnNeed_"):
                    return new PawnNeedChecker();

                case string s when s.StartsWith("PawnHediff_"):
                    return new PawnHediffChecker();

                // 其他检测器：尝试从注册中心获取单例
                default:
                    var checker = ConditionCheckerRegistry.GetChecker(cfg.CheckerId) as ConditionCheckerBase;
                    if (checker == null)
                    {
                        LogUtil.Warning($"[TraitHediffRuntimeInstance] 未找到检测器: {cfg.CheckerId}，将创建临时实例");
                        checker = new PawnMoodChecker(); // 兜底，避免NullReference
                    }
                    return checker;
            }
        }

        /// <summary>
        /// 配置参数化检测器的动态参数
        /// 根据 CheckerConfig 中的 Parameters 列表设置检测器的属性
        ///
        /// 设计说明：
        /// - 纯 switch dispatch，无反射，零额外GC
        /// - 无参检测器（PawnDraft、PawnSick）无需处理，直接返回
        /// - 每个 case 从 Parameters 中提取所需字段并设置到检测器属性
        /// </summary>
        private static void ConfigureDynamicChecker(ConditionCheckerBase checker, CheckerConfig cfg)
        {
            if (cfg.Parameters == null || cfg.Parameters.Count == 0)
                return;

            switch (checker)
            {
                case PawnMoodChecker mood:
                    ConfigureMoodChecker(mood, cfg.Parameters);
                    break;

                case PawnWeatherChecker weather:
                    ConfigureWeatherChecker(weather, cfg.Parameters);
                    break;

                case PawnLightChecker light:
                    ConfigureLightChecker(light, cfg.Parameters);
                    break;

                case PawnGameConditionChecker gc:
                    ConfigureGameConditionChecker(gc, cfg.Parameters);
                    break;

                case PawnColonyTraitChecker ct:
                    ConfigureColonyTraitChecker(ct, cfg.Parameters);
                    break;

                case PawnNeedChecker need:
                    ConfigureNeedChecker(need, cfg.Parameters);
                    break;

                case PawnHediffChecker hediff:
                    ConfigureHediffChecker(hediff, cfg.Parameters);
                    break;

                case PawnSpaceHabitatChecker space:
                    ConfigureSpaceHabitatChecker(space, cfg.Parameters);
                    break;
            }
        }

        /// <summary>
        /// 配置心情值检测器参数
        /// </summary>
        private static void ConfigureMoodChecker(PawnMoodChecker checker, List<QING_CheckerParameter> parameters)
        {
            for (int i = 0; i < parameters.Count; i++)
            {
                var p = parameters[i];
                if (p.key == "minMood" && float.TryParse(p.value, out float minVal))
                    checker.MinMood = minVal;
                else if (p.key == "maxMood" && float.TryParse(p.value, out float maxVal))
                    checker.MaxMood = maxVal;
            }
        }

        /// <summary>
        /// 配置天气检测器参数
        /// </summary>
        private static void ConfigureWeatherChecker(PawnWeatherChecker checker, List<QING_CheckerParameter> parameters)
        {
            for (int i = 0; i < parameters.Count; i++)
            {
                var p = parameters[i];
                if (p.key == "mode")
                {
                    checker.Mode = p.value switch
                    {
                        "Raining" => PawnWeatherChecker.WeatherCheckMode.Raining,
                        "Clear" => PawnWeatherChecker.WeatherCheckMode.Clear,
                        "SpecificWeather" => PawnWeatherChecker.WeatherCheckMode.SpecificWeather,
                        _ => checker.Mode
                    };
                }
            }

            // SpecificWeather 模式下收集 requiredWeather 参数
            if (checker.Mode == PawnWeatherChecker.WeatherCheckMode.SpecificWeather)
            {
                checker.RequiredWeathers ??= [];
                checker.RequiredWeathers.Clear();
                for (int i = 0; i < parameters.Count; i++)
                {
                    if (parameters[i].key == "requiredWeather")
                        checker.RequiredWeathers.Add(parameters[i].value);
                }
            }
        }

        /// <summary>
        /// 配置明暗检测器参数
        /// </summary>
        private static void ConfigureLightChecker(PawnLightChecker checker, List<QING_CheckerParameter> parameters)
        {
            for (int i = 0; i < parameters.Count; i++)
            {
                var p = parameters[i];
                if (p.key == "requireDarkness" && bool.TryParse(p.value, out bool val))
                    checker.RequireDarkness = val;
                else if (p.key == "darknessThreshold" && float.TryParse(p.value, out float threshold))
                    checker.DarknessThreshold = threshold;
            }
        }

        /// <summary>
        /// 配置游戏事件检测器参数
        /// </summary>
        private static void ConfigureGameConditionChecker(PawnGameConditionChecker checker, List<QING_CheckerParameter> parameters)
        {
            checker.RequiredGameConditions ??= [];
            checker.RequiredGameConditions.Clear();
            checker.RequireAll = false;

            for (int i = 0; i < parameters.Count; i++)
            {
                if (parameters[i].key == "requiredGameCondition")
                    checker.RequiredGameConditions.Add(parameters[i].value);
            }
        }

        /// <summary>
        /// 配置殖民地特性检测器参数
        /// </summary>
        private static void ConfigureColonyTraitChecker(PawnColonyTraitChecker checker, List<QING_CheckerParameter> parameters)
        {
            checker.RequiredTraitDefNames ??= [];
            checker.RequiredTraitDefNames.Clear();
            checker.RequireAll = false;

            for (int i = 0; i < parameters.Count; i++)
            {
                if (parameters[i].key == "requiredTrait")
                    checker.RequiredTraitDefNames.Add(parameters[i].value);
            }
        }

        /// <summary>
        /// 配置需求值检测器参数
        /// </summary>
        private static void ConfigureNeedChecker(PawnNeedChecker checker, List<QING_CheckerParameter> parameters)
        {
            string targetNeedStr = null;
            for (int i = 0; i < parameters.Count; i++)
            {
                var p = parameters[i];
                switch (p.key)
                {
                    case "targetNeedDef":
                        targetNeedStr = p.value;
                        break;
                    case "minNeedLevel" when float.TryParse(p.value, out float minVal):
                        checker.MinLevel = minVal;
                        break;
                    case "maxNeedLevel" when float.TryParse(p.value, out float maxVal):
                        checker.MaxLevel = maxVal;
                        break;
                    case "checkBelowMin" when bool.TryParse(p.value, out bool val):
                        checker.CheckBelowMin = val;
                        break;
                }
            }

            // 解析 NeedDef（仅在需要时）
            if (!string.IsNullOrEmpty(targetNeedStr))
            {
                checker.TargetNeedDef = DefDatabase<NeedDef>.GetNamedSilentFail(targetNeedStr);
                if (checker.TargetNeedDef == null)
                    LogUtil.Warning($"[TraitHediffRuntimeInstance] 找不到需求定义: {targetNeedStr}");
            }
        }

        /// <summary>
        /// 配置健康状态检测器参数
        /// </summary>
        private static void ConfigureHediffChecker(PawnHediffChecker checker, List<QING_CheckerParameter> parameters)
        {
            for (int i = 0; i < parameters.Count; i++)
            {
                var p = parameters[i];
                if (p.key == "hediffDefName")
                {
                    var hediffDef = DefDatabase<HediffDef>.GetNamed(p.value, false);
                    if (hediffDef != null)
                    {
                        checker.TargetHediffDef = hediffDef;
                        checker.CheckNotExists = false;
                    }
                }
            }
        }

        /// <summary>
        /// 配置太空环境检测器参数
        /// </summary>
        private static void ConfigureSpaceHabitatChecker(PawnSpaceHabitatChecker checker, List<QING_CheckerParameter> parameters)
        {
            for (int i = 0; i < parameters.Count; i++)
            {
                var p = parameters[i];
                switch (p.key)
                {
                    case "mode":
                        checker.Mode = p.value?.ToLowerInvariant() switch
                        {
                            "inspace" or "space" => PawnSpaceHabitatChecker.SpaceCheckMode.InSpace,
                            "onsurface" or "surface" or "ground" => PawnSpaceHabitatChecker.SpaceCheckMode.OnSurface,
                            _ => PawnSpaceHabitatChecker.SpaceCheckMode.InSpace
                        };
                        break;
                    case "specificBiome":
                        checker.SpecificBiomeDefName = p.value;
                        break;
                }
            }
        }

        #endregion

        #region 辅助检查方法

        /// <summary>
        /// 检查击杀效果是否处于活跃期
        /// </summary>
        private bool IsKillEffectActive(HediffApplicationConfig config)
        {
            if (lastKillTicks == null)
                return false;

            if (!lastKillTicks.TryGetValue(config.hediffDef, out int lastTick))
                return false;

            // 击杀效果持续一定时间后消失
            int durationTicks = config.durationTicks > 0 ? config.durationTicks : 60000; // 默认1天
            return GenTicks.TicksGame - lastTick < durationTicks;
        }

        /// <summary>
        /// 检查健康状态是否是自管理类型
        /// </summary>
        private static bool IsSelfManagedHediff(HediffDef hediffDef)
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
    }
}
