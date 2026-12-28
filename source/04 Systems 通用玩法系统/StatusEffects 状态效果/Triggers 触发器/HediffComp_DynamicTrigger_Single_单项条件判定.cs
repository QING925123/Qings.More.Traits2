using RimWorld;
using Verse;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{

    /// <summary>执行单项条件检查，处理时段、位置、工作与季节判定。</summary>
    public partial class QING_HediffComp_DynamicTrigger
    {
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
            if (checker == null && (PawnBodyPartCheckerFactory.Handles(checkerId) || CheckerParameterFactory.Handles(checkerId))) return false;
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
    }
}
