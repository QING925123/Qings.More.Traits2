using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 食物类型分类
    /// 与原版 FoodKind 一一对应，提供更语义化的命名
    /// </summary>
    public enum FoodCategory
    {
        /// <summary>
        /// 未知/混合（无法判断是纯荤还是纯素）
        /// 例如：动物产品（奶、蛋）、混合餐点等
        /// </summary>
        Unknown,

        /// <summary>
        /// 荤食（肉类、尸体、鱼肉等）
        /// 对应原版 FoodKind.Meat
        /// </summary>
        Meat,

        /// <summary>
        /// 素食（蔬果、植物、菌类等）
        /// 对应原版 FoodKind.NonMeat
        /// </summary>
        Vegetarian
    }

    /// <summary>
    /// 饮食状态检测模式
    /// 定义饮食检测的各种维度
    /// </summary>
    public enum DietCheckMode
    {
        /// <summary>
        /// 是否生食（未烹饪的食物）
        /// </summary>
        AteRawFood,

        /// <summary>
        /// 是否同类相食（食用人肉）
        /// </summary>
        AteCannibalFood,

        /// <summary>
        /// 是否食用昆虫肉
        /// </summary>
        AteInsectMeat,

        /// <summary>
        /// 是否食用低质量食物（触发负面食物思想）
        /// </summary>
        AteLowQualityFood,

        /// <summary>
        /// 是否处于饥饿状态
        /// </summary>
        Starving,

        /// <summary>
        /// 是否营养不良（长期饥饿或饮食不当）
        /// </summary>
        Malnourished,

        /// <summary>
        /// 最近是否吃过特定类型的食物
        /// </summary>
        AteSpecificFoodType,

        /// <summary>
        /// 食物是否违反了饮食限制（如素食者吃肉）
        /// </summary>
        ViolatedDietaryRestriction
    }

    /// <summary>
    /// Pawn饮食状态检测器
    /// 检测Pawn的饮食习惯和营养状态，包括生食、同类相食、低质量食物等维度
    ///
    /// 核心设计原则：
    /// - 检测逻辑统一在此处，外部系统（特性补丁、动态触发器等）统一调用
    /// - 提供静态工具方法（如 GetFoodCategory）供事件驱动场景直接使用
    /// - 同时支持轮询模式（ConditionChecker 接口）供动态触发器使用
    ///
    /// 食物类型判断使用原版 FoodUtility.GetFoodKind() API，这是最可靠的方式：
    /// - 生肉/鱼 → FoodKind.Meat → Meat
    /// - 蔬果/植物 → FoodKind.NonMeat → Vegetarian
    /// - 烹饪餐点 → 递归检查 CompIngredients 成分
    /// - 无法判断（空成分/动物产品）→ FoodKind.Any → Unknown
    /// </summary>
    public class PawnDietChecker : ConditionCheckerBase
    {
        #region 配置属性

        /// <summary>
        /// 检测模式
        /// 决定检测的具体维度
        /// </summary>
        public DietCheckMode Mode { get; set; } = DietCheckMode.AteRawFood;

        /// <summary>
        /// 最大食物质量阈值（用于 AteLowQualityFood 模式）
        /// 食物情绪偏移低于此值时视为"低质量"
        /// 默认-3表示非常负面的食物体验
        /// </summary>
        public float MaxFoodMoodOffset { get; set; } = -3f;

        /// <summary>
        /// 目标食物ThingDef列表（用于 AteSpecificFoodType 模式）
        /// 检测Pawn最近是否吃过这些食物
        /// </summary>
        public List<ThingDef> TargetFoodDefs { get; set; }

        /// <summary>
        /// 目标食物Def名称列表（备用）
        /// </summary>
        public List<string> TargetFoodDefNames { get; set; }

        /// <summary>
        /// 是否忽略同类相食思想（用于非食人族的检测）
        /// true = 即使是食人族也不算违规
        /// false = 正常检测
        /// </summary>
        public bool IgnoreCannibalThoughts { get; set; } = false;

        /// <summary>
        /// 饥饿阈值（用于 Starving 模式）
        /// 饥饿度低于此值时视为"饥饿"
        /// 默认0.2表示20%的饱食度
        /// </summary>
        public float StarvationThreshold { get; set; } = 0.2f;

        /// <summary>
        /// 营养不良阈值（用于 Malnourished 模式）
        /// 营养值低于此值时视为"营养不良"
        /// 默认0.3f
        /// </summary>
        public float MalnourishedThreshold { get; set; } = 0.3f;

        /// <summary>
        /// 时间窗口ticks（用于 AteSpecificFoodType 和 ViolatedDietaryRestriction 模式）
        /// 在此时间内发生过相关饮食行为则触发检测通过
        /// 默认60000 ticks = 1游戏日
        /// </summary>
        public int TimeWindow { get; set; } = 60000;

        /// <summary>
        /// 思想缓存（复用对象避免GC）
        /// </summary>
        private readonly List<Thought> thoughtCache = [];

        #endregion

        #region 基础属性

        public override string CheckerId => "PawnDiet_" + Mode.ToString();

        public override string Label => Mode switch
        {
            DietCheckMode.AteRawFood => "生食检测",
            DietCheckMode.AteCannibalFood => "同类相食检测",
            DietCheckMode.AteInsectMeat => "昆虫肉检测",
            DietCheckMode.AteLowQualityFood => "低质量食物检测",
            DietCheckMode.Starving => "饥饿状态检测",
            DietCheckMode.Malnourished => "营养不良检测",
            DietCheckMode.AteSpecificFoodType => "特定食物类型检测",
            DietCheckMode.ViolatedDietaryRestriction => "饮食违规检测",
            _ => "饮食状态检测"
        };

        public override string Description => "检测Pawn的饮食习惯和营养状态";

        /// <summary>
        /// 饮食检测器默认使用事件驱动模式
        /// 冷却设为0，确保事件触发时能立即响应
        /// </summary>
        public override int CooldownTicks => 0;

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        #endregion

        #region 静态工具方法（供外部事件驱动场景直接调用）

        /// <summary>
        /// 判断食物属于荤食还是素食
        ///
        /// 使用原版 FoodUtility.GetFoodKind() API 检测，这是最可靠的方式：
        /// - 生肉/鱼 → FoodKind.Meat → Meat
        /// - 蔬果/植物 → FoodKind.NonMeat → Vegetarian
        /// - 烹饪餐点 → 递归检查 CompIngredients 成分
        /// - 无法判断（空成分/动物产品）→ FoodKind.Any → Unknown
        ///
        /// 参考：The Sims Traits 的 Vegan 特性也使用此 API
        /// </summary>
        /// <param name="food">食物物品</param>
        /// <returns>食物分类（Meat/Vegetarian/Unknown）</returns>
        public static FoodCategory GetFoodCategory(Thing food)
        {
            if (food == null)
                return FoodCategory.Unknown;

            return FoodUtility.GetFoodKind(food) switch
            {
                FoodKind.Meat => FoodCategory.Meat,
                FoodKind.NonMeat => FoodCategory.Vegetarian,
                _ => FoodCategory.Unknown
            };
        }

        /// <summary>
        /// 检查食物是否为荤食
        /// </summary>
        /// <param name="food">食物物品</param>
        /// <returns>true=荤食，false=非荤食（素食或未知）</returns>
        public static bool IsMeatFood(Thing food)
        {
            return GetFoodCategory(food) == FoodCategory.Meat;
        }

        /// <summary>
        /// 检查食物是否为素食
        /// </summary>
        /// <param name="food">食物物品</param>
        /// <returns>true=素食，false=非素食（荤食或未知）</returns>
        public static bool IsVegetarianFood(Thing food)
        {
            return GetFoodCategory(food) == FoodCategory.Vegetarian;
        }

        #endregion

        #region 核心检测逻辑（轮询模式）

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn == null)
                return false;

            // 非人类种族的饮食逻辑可能不同
            if (!context.Pawn.RaceProps.Humanlike && !context.Pawn.RaceProps.Animal)
                return false;

            return Mode switch
            {
                DietCheckMode.AteRawFood => CheckAteRawFood(context),
                DietCheckMode.AteCannibalFood => CheckAteCannibalFood(context),
                DietCheckMode.AteInsectMeat => CheckAteInsectMeat(context),
                DietCheckMode.AteLowQualityFood => CheckAteLowQualityFood(context),
                DietCheckMode.Starving => CheckStarving(context),
                DietCheckMode.Malnourished => CheckMalnourished(context),
                DietCheckMode.AteSpecificFoodType => CheckAteSpecificFood(context),
                DietCheckMode.ViolatedDietaryRestriction => CheckDietViolation(context),
                _ => false
            };
        }

        #endregion

        #region 具体检测方法

        /// <summary>
        /// 检测Pawn是否生食
        /// 通过检查负面思想中是否有与生食相关的条目
        /// </summary>
        private bool CheckAteRawFood(ConditionCheckContext context)
        {
            // 获取所有心情思想
            var foodThoughts = GetFoodRelatedThoughts(context);

            foreach (Thought thought in foodThoughts)
            {
                if (thought == null || thought is not Thought_FoodEaten foodThought)
                    continue;

                // 生食相关的思想特征：通常有特定的defName模式
                if (IsRawFoodThought(foodThought.def))
                {
                    context.ResultDetail = $"Pawn生食: {foodThought.def.label} (情绪偏移: {foodThought.MoodOffset():F0})";
                    return true;
                }
            }

            context.ResultDetail = "Pawn未生食";
            return false;
        }

        /// <summary>
        /// 检测Pawn是否同类相食
        /// 通过检查是否有同类相食相关思想
        /// </summary>
        private bool CheckAteCannibalFood(ConditionCheckContext context)
        {
            if (IgnoreCannibalThoughts)
            {
                context.ResultDetail = "已忽略同类相食检测";
                return false;
            }

            var foodThoughts = GetFoodRelatedThoughts(context);

            foreach (Thought thought in foodThoughts)
            {
                if (thought == null || thought is not Thought_FoodEaten foodThought)
                    continue;

                if (IsCannibalFoodThought(foodThought.def))
                {
                    context.ResultDetail = $"Pawn同类相食: {foodThought.def.label} (情绪偏移: {foodThought.MoodOffset():F0})";
                    return true;
                }
            }

            context.ResultDetail = "Pawn未同类相食";
            return false;
        }

        /// <summary>
        /// 检测Pawn是否食用昆虫肉
        /// </summary>
        private bool CheckAteInsectMeat(ConditionCheckContext context)
        {
            var foodThoughts = GetFoodRelatedThoughts(context);

            foreach (Thought thought in foodThoughts)
            {
                if (thought == null || thought is not Thought_FoodEaten foodThought)
                    continue;

                if (IsInsectMeatThought(foodThought.def))
                {
                    context.ResultDetail = $"Pawn食用昆虫肉: {foodThought.def.label} (情绪偏移: {foodThought.MoodOffset():F0})";
                    return true;
                }
            }

            context.ResultDetail = "Pawn未食用昆虫肉";
            return false;
        }

        /// <summary>
        /// 检测Pawn是否食用低质量食物
        /// 参考 Geneva Checklist 的 CrimeChecker_DietViolated 实现
        /// </summary>
        private bool CheckAteLowQualityFood(ConditionCheckContext context)
        {
            var foodThoughts = GetFoodRelatedThoughts(context);

            foreach (Thought thought in foodThoughts)
            {
                if (thought == null || thought is not Thought_FoodEaten foodThought)
                    continue;

                // 忽略正面情绪的食物
                if (foodThought.MoodOffset() >= 0)
                    continue;

                // 忽略同类相食思想（如果配置要求）
                if (IgnoreCannibalThoughts && IsCannibalFoodThought(foodThought.def))
                    continue;

                // 检查是否低于质量阈值
                if (foodThought.MoodOffset() <= MaxFoodMoodOffset)
                {
                    context.ResultDetail = $"食用低质量食物: {foodThought.def.label} (情绪偏移: {foodThought.MoodOffset():F0}, 阈值: {MaxFoodMoodOffset:F0})";
                    return true;
                }
            }

            context.ResultDetail = $"食物质量正常（阈值: {MaxFoodMoodOffset:F0}）";
            return false;
        }

        /// <summary>
        /// 检测Pawn是否处于饥饿状态
        /// </summary>
        private bool CheckStarving(ConditionCheckContext context)
        {
            Need foodNeed = context.Pawn.needs?.TryGetNeed(NeedDefOf.Food);

            if (foodNeed == null)
            {
                context.ResultDetail = "无食物需求（可能是机械体）";
                return false;
            }

            float foodLevel = foodNeed.CurLevel;

            if (foodLevel < StarvationThreshold)
            {
                context.ResultDetail = $"Pawn饥饿: 食物需求 {foodLevel:F2} (阈值: {StarvationThreshold:F2})";
                return true;
            }

            context.ResultDetail = $"Pawn不饥饿: 食物需求 {foodLevel:F2}";
            return false;
        }

        /// <summary>
        /// 检测Pawn是否营养不良
        /// 基于饥饿持续时间或特殊Hediff判断
        /// </summary>
        private bool CheckMalnourished(ConditionCheckContext context)
        {
            // 方法1：检查是否有营养不良Hediff
            HediffDef malnutritionDef = DefDatabase<HediffDef>.GetNamedSilentFail("Malnutrition");

            if (malnutritionDef != null)
            {
                Hediff malnutrition = context.Pawn.health?.hediffSet?.GetFirstHediffOfDef(malnutritionDef);

                if (malnutrition != null)
                {
                    context.ResultDetail = $"营养不良: {malnutrition.Severity:F2}";
                    return true;
                }
            }

            // 方法2：基于饥饿程度和时间判断
            Need foodNeed = context.Pawn.needs?.TryGetNeed(NeedDefOf.Food);

            if (foodNeed != null && foodNeed.CurLevel < MalnourishedThreshold)
            {
                // 进一步检查是否长期处于低饥饿状态
                // 通过检查是否有饥饿相关思想来辅助判断
                var foodThoughts = GetFoodRelatedThoughts(context);

                bool hasHungerThought = foodThoughts.Any(t =>
                {
                    if (t == null || t.def == null) return false;
                    return t.def.defName.Contains("Hungry") || t.def.defName.Contains("Starving");
                });

                if (hasHungerThought)
                {
                    context.ResultDetail = $"营养不良迹象: 食物需求 {foodNeed.CurLevel:F2}, 有饥饿思想";
                    return true;
                }
            }

            context.ResultDetail = "营养状况正常";
            return false;
        }

        /// <summary>
        /// 检测Pawn最近是否吃过特定类型的食物
        /// </summary>
        private bool CheckAteSpecificFood(ConditionCheckContext context)
        {
            var targetFoods = GetTargetFoodDefs();

            if (targetFoods.Count == 0)
            {
                context.ResultDetail = "未配置目标食物类型";
                return false;
            }

            var foodThoughts = GetFoodRelatedThoughts(context);

            var eatenFoods = new List<string>();

            foreach (Thought thought in foodThoughts)
            {
                if (thought == null || thought is not Thought_FoodEaten foodThought)
                    continue;

                // 检查食物来源是否匹配目标
                foreach (ThingDef targetFood in targetFoods)
                {
                    if (IsFoodFromSource(foodThought, targetFood))
                    {
                        eatenFoods.Add(targetFood.label);
                        break;
                    }
                }
            }

            if (eatenFoods.Count > 0)
            {
                context.ResultDetail = $"近期吃过目标食物: {string.Join(", ", eatenFoods)}";
                return true;
            }

            context.ResultDetail = $"未吃过目标食物: {string.Join(", ", targetFoods.Select(f => f.label))}";
            return false;
        }

        /// <summary>
        /// 检测Pawn是否违反了饮食限制
        /// 如素食者吃肉、厌食者进食等
        /// </summary>
        private bool CheckDietViolation(ConditionCheckContext context)
        {
            // 检查特性中的饮食限制
            if (context.Pawn.story?.traits == null)
            {
                context.ResultDetail = "无特性信息";
                return false;
            }

            var violations = new List<string>();

            foreach (Trait trait in context.Pawn.story.traits.allTraits)
            {
                switch (trait.def.defName)
                {
                    case "Vegetarian":
                        // 素食者：检查是否吃了肉
                        if (AteMeat(context))
                            violations.Add("素食者吃肉");
                        break;

                    case "Cannibal":
                        // 同类相食者不算违规（除非特别指定）
                        break;

                    case "Ascetic":
                        // 苦行主义者：检查是否吃了精致食物
                        if (AteFineMeal(context))
                            violations.Add("苦行主义吃精致食物");
                        break;

                    case "Gourmand":
                        // 美食家：不会违规，但可能有其他问题
                        break;
                }
            }

            if (violations.Count > 0)
            {
                context.ResultDetail = $"饮食违规: {string.Join(", ", violations)}";
                return true;
            }

            context.ResultDetail = "饮食符合限制";
            return false;
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 获取所有与食物相关的心情思想
        /// 使用缓存对象避免GC
        /// </summary>
        private List<Thought> GetFoodRelatedThoughts(ConditionCheckContext context)
        {
            thoughtCache.Clear();

            if (context.Pawn.needs?.mood?.thoughts == null)
                return thoughtCache;

            context.Pawn.needs.mood.thoughts.GetAllMoodThoughts(thoughtCache);

            return thoughtCache;
        }

        /// <summary>
        /// 判断是否为生食相关思想
        /// </summary>
        private static bool IsRawFoodThought(ThoughtDef def)
        {
            if (def == null)
                return false;

            string defName = def.defName.ToLower();

            // 常见的生食思想关键词
            string[] rawFoodKeywords =
            [
                "raw",          // 生食
                "uncooked",     // 未煮熟
                "awfulmeal",    // 糟糕餐食
                "rotten",       // 腐烂
                "spoiled"       // 变质
            ];

            return rawFoodKeywords.Any(keyword => defName.Contains(keyword));
        }

        /// <summary>
        /// 判断是否为同类相食相关思想
        /// </summary>
        private static bool IsCannibalFoodThought(ThoughtDef def)
        {
            if (def == null)
                return false;

            string defName = def.defName.ToLower();

            // 同类相食思想特征
            string[] cannibalKeywords =
            [
                "cannibal",      // 同类相食
                "humanmeat",     // 人肉
                "atehumanmeat",  // 吃人肉
                "rawcannibal",   // 生食人肉
                "cookcannibal"   // 熟食人肉
            ];

            return cannibalKeywords.Any(keyword => defName.Contains(keyword));
        }

        /// <summary>
        /// 判断是否为昆虫肉相关思想
        /// </summary>
        private static bool IsInsectMeatThought(ThoughtDef def)
        {
            if (def == null)
                return false;

            string defName = def.defName.ToLower();

            string[] insectKeywords =
            [
                "insect",        // 昆虫
                "megaloceras",   // 巨型甲虫
                "megaspider",    // 巨蛛
                "insectmeat"     // 昆虫肉
            ];

            return insectKeywords.Any(keyword => defName.Contains(keyword));
        }

        /// <summary>
        /// 判断食物思想是否来自特定食物源
        /// </summary>
        private static bool IsFoodFromSource(Thought_FoodEaten foodThought, ThingDef targetFood)
        {
            if (foodThought == null || targetFood == null)
                return false;

            // 通过多种方式判断食物来源

            // 方式1：直接比较def名称
            if (foodThought.def?.defName?.Contains(targetFood.defName) ?? false)
                return true;

            // 方式2：检查食物的sourceDef（如果可访问）
            // 注意：这可能需要反射或访问内部字段

            // 方式3：通过标签模糊匹配
            if (targetFood.label != null &&
                foodThought.def != null &&
                foodThought.def.label != null &&
                foodThought.def.label.ToLower().Contains(targetFood.label.ToLower()))
                return true;

            return false;
        }

        /// <summary>
        /// 检查Pawn是否吃过肉类
        /// 用于素食者违规检测
        /// </summary>
        private bool AteMeat(ConditionCheckContext context)
        {
            var foodThoughts = GetFoodRelatedThoughts(context);

            foreach (Thought thought in foodThoughts)
            {
                if (thought is null or not Thought_FoodEaten)
                    continue;

                string defName = thought.def?.defName?.ToLower() ?? "";

                // 肉类食物关键词
                string[] meatKeywords =
                [
                    "meat",      // 肉
                    "steak",     // 牛排
                    "pork",      // 猪肉
                    "beef",      // 牛肉
                    "chicken",   // 鸡肉
                    "fish",      // 鱼
                    "corpse"     // 尸体
                ];

                if (meatKeywords.Any(k => defName.Contains(k)))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 检查Pawn是否吃过精致食物
        /// 用于苦行主义者违规检测
        /// </summary>
        private bool AteFineMeal(ConditionCheckContext context)
        {
            var foodThoughts = GetFoodRelatedThoughts(context);

            foreach (Thought thought in foodThoughts)
            {
                if (thought == null || thought is not Thought_FoodEaten foodThought)
                    continue;

                // 精致食物通常有正面的情绪偏移
                if (foodThought.MoodOffset() > 5f)  // 高品质食物的情绪偏移通常 > 5
                {
                    string defName = thought.def?.defName?.ToLower() ?? "";

                    // 精致食物关键词
                    string[] fineMealKeywords =
                    [
                        "fine",         // 精致
                        "lavish",       // 奢华
                        "gourmet",      // 美食
                        "sumptuous",    // 盛宴
                        "exquisite"     // 极品
                    ];

                    if (fineMealKeywords.Any(k => defName.Contains(k)))
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 获取目标食物Def列表
        /// </summary>
        private List<ThingDef> GetTargetFoodDefs()
        {
            var defs = new List<ThingDef>();

            if (TargetFoodDefs != null && TargetFoodDefs.Count > 0)
                return TargetFoodDefs;

            if (TargetFoodDefNames != null && TargetFoodDefNames.Count > 0)
            {
                foreach (string defName in TargetFoodDefNames)
                {
                    ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                    if (def != null)
                        defs.Add(def);
                }
            }

            return defs;
        }

        #endregion
    }
}
