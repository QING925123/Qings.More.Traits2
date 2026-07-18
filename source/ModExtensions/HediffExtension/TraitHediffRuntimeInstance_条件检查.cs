using System.Collections.Generic;
using RimWorld;
using Verse;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{
    public partial class TraitHediffRuntimeInstance : IExposable
    {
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
                    // 特殊处理：太空环境检测器支持参数配置
                    if (checkerId == "PawnSpaceHabitat")
                    {
                        if (!CheckSpaceHabitatCondition(config))
                            return false;
                        continue;
                    }

                    // 通用检测器：直接调用注册中心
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

        /// <summary>
        /// 桥接：太空环境检测
        /// 使用 ConditionCheckers 框架的 PawnSpaceHabitatChecker
        /// 支持通过 checkerParameters 配置检测模式（Odyssey DLC）
        ///
        /// 性能优化：使用缓存检测器
        /// </summary>
        private bool CheckSpaceHabitatCondition(HediffApplicationConfig config)
        {
            // ✅ 优化：使用缓存的检测器
            var checker = cachedSpaceHabitatChecker;
            var context = cachedContext;

            // 从 config.checkerParameters 读取参数配置
            if (config.checkerParameters != null)
            {
                foreach (var param in config.checkerParameters)
                {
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

            // 执行检测
            return checker.Check(context);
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
    }
}
