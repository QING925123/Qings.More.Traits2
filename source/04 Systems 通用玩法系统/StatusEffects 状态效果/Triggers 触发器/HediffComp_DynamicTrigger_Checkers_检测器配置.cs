using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{

    /// <summary>将触发器参数映射到具体检测器，保持各类型的默认值。</summary>
    public partial class QING_HediffComp_DynamicTrigger
    {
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
    }
}
