using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{

    /// <summary>处理殖民地状态、天气、服装、心情、太空环境和周边对象判定。</summary>
    public partial class QING_HediffComp_DynamicTrigger
    {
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
    }
}
