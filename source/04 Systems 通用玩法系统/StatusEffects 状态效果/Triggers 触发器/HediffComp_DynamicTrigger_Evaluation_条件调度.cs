using Verse;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{

    /// <summary>选择布尔或多阶段判定路径，按配置创建和复用检测器。</summary>
    public partial class QING_HediffComp_DynamicTrigger
    {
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
            bool result = EvaluateConditionChecker(pawn);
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
            if (Props.conditionCheckerIds != null && Props.conditionCheckerIds.Count > 0)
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
            if (CheckerParameterFactory.Handles(checkerId))
                return CheckerParameterFactory.Create(checkerId, Props.checkerParameters, Props.conditionCheckerIds?.Count > 1);
            if (PawnBodyPartCheckerFactory.Handles(checkerId))
                return PawnBodyPartCheckerFactory.Create(checkerId, Props.checkerParameters, mixed: Props.conditionCheckerIds?.Count > 1);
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
    }
}
