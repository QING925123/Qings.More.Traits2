using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn服装状态检测模式
    /// 定义服装检测的各种维度
    /// </summary>
    public enum ApparelCheckMode
    {
        /// <summary>
        /// 是否裸体（无任何衣物）
        /// </summary>
        Naked,

        /// <summary>
        /// 是否衣衫褴褛（触发负面服装思想）
        /// </summary>
        PoorApparel,

        /// <summary>
        /// 是否缺少特定身体部位的装备
        /// </summary>
        MissingApparelOnBodyPart,

        /// <summary>
        /// 是否穿着指定类型的服装
        /// </summary>
        WearingSpecificApparel,

        /// <summary>
        /// 服装品质是否低于指定等级
        /// </summary>
        ApparelQualityBelowThreshold,

        /// <summary>
        /// 服装总覆盖度是否低于阈值
        /// </summary>
        ApparelCoverageBelowThreshold
    }

    /// <summary>
    /// Pawn服装状态检测器
    /// 检测Pawn的服装穿戴状态，包括裸体、衣衫褴褛、缺少装备等维度
    /// 参考 Geneva Checklist 的 CrimeChecker_BadClothing 实现
    /// 可用于特性系统（如"暴露狂"、"洁癖"）和苦难点系统（如寒冷+无衣物=冻伤风险）
    /// </summary>
    public class PawnApparelChecker : ConditionCheckerBase
    {
        #region 配置属性

        /// <summary>
        /// 检测模式
        /// 决定检测的具体维度
        /// </summary>
        public ApparelCheckMode Mode { get; set; } = ApparelCheckMode.PoorApparel;

        /// <summary>
        /// 目标服装Def（用于 WearingSpecificApparel 模式）
        /// 检测Pawn是否穿着此类型服装
        /// </summary>
        public ThingDef TargetApparelDef { get; set; }

        /// <summary>
        /// 目标服装Def名称列表（备用，优先级低于 TargetApparelDef）
        /// </summary>
        public List<string> TargetApparelDefNames { get; set; }

        /// <summary>
        /// 最小品质要求（用于 ApparelQualityBelowThreshold 模式）
        /// 品质低于此值时触发检测通过
        /// </summary>
        public QualityCategory MinQualityThreshold { get; set; } = QualityCategory.Awful;

        /// <summary>
        /// 要求覆盖的身体部位组列表（用于 MissingApparelOnBodyPart 模式）
        /// Pawn必须在这些部位都有装备才算通过
        /// </summary>
        public List<BodyPartGroupDef> RequiredBodyPartGroups { get; set; }

        /// <summary>
        /// 覆盖度阈值（0.0-1.0）（用于 ApparelCoverageBelowThreshold 模式）
        /// 总覆盖度低于此值时触发检测通过
        /// </summary>
        public float CoverageThreshold { get; set; } = 0.3f;

        /// <summary>
        /// 思想Def缓存（用于 PoorApparel 模式）
        /// 从 ThoughtGroupDef 中获取负面服装思想列表
        /// </summary>
        private List<ThoughtDef> cachedNegativeApparelThoughts;

        /// <summary>
        /// 思想缓存列表（复用对象避免GC）
        /// </summary>
        private readonly List<Thought> thoughtCache = [];

        #endregion

        #region 基础属性

        public override string CheckerId => "PawnApparel_" + Mode.ToString();

        public override string Label => Mode switch
        {
            ApparelCheckMode.Naked => "裸体检测",
            ApparelCheckMode.PoorApparel => "衣衫褴褛检测",
            ApparelCheckMode.MissingApparelOnBodyPart => "身体部位缺装检测",
            ApparelCheckMode.WearingSpecificApparel => "指定服装检测",
            ApparelCheckMode.ApparelQualityBelowThreshold => "服装品质检测",
            ApparelCheckMode.ApparelCoverageBelowThreshold => "服装覆盖度检测",
            _ => "服装状态检测"
        };

        public override string Description => "检测Pawn的服装穿戴状态";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        #endregion

        #region 核心检测逻辑

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn == null || context.Pawn.apparel == null)
                return false;

            // 非人类种族通常不穿衣服，直接返回false
            if (!context.Pawn.RaceProps.Humanlike)
                return false;

            return Mode switch
            {
                ApparelCheckMode.Naked => CheckNaked(context),
                ApparelCheckMode.PoorApparel => CheckPoorApparel(context),
                ApparelCheckMode.MissingApparelOnBodyPart => CheckMissingApparel(context),
                ApparelCheckMode.WearingSpecificApparel => CheckWearingSpecific(context),
                ApparelCheckMode.ApparelQualityBelowThreshold => CheckQualityBelow(context),
                ApparelCheckMode.ApparelCoverageBelowThreshold => CheckCoverageBelow(context),
                _ => false
            };
        }

        #endregion

        #region 具体检测方法

        /// <summary>
        /// 检测Pawn是否裸体
        /// 条件：apparel.WornApparelCount == 0
        /// </summary>
        private bool CheckNaked(ConditionCheckContext context)
        {
            bool isNaked = context.Pawn.apparel.WornApparelCount == 0;

            if (isNaked)
            {
                context.ResultDetail = "Pawn处于裸体状态";
                return true;
            }

            context.ResultDetail = $"Pawn穿着 {context.Pawn.apparel.WornApparelCount} 件物品";
            return false;
        }

        /// <summary>
        /// 检测Pawn是否衣衫褴褛
        /// 通过检查负面服装相关思想来判断
        /// 参考 Geneva Checklist 的 PrisonerOfWarUtility.IsPawnImproperlyClothed()
        /// </summary>
        private bool CheckPoorApparel(ConditionCheckContext context)
        {
            // 如果没有心情需求，无法判断衣衫褴褛
            if (context.Pawn.needs?.mood?.thoughts == null)
                return false;

            // 初始化负面服装思想缓存
            if (cachedNegativeApparelThoughts == null)
            {
                InitializeNegativeApparelThoughts();
            }

            if (cachedNegativeApparelThoughts == null || cachedNegativeApparelThoughts.Count == 0)
                return false;

            // 清空缓存并获取当前所有心情思想
            thoughtCache.Clear();
            context.Pawn.needs.mood.thoughts.GetAllMoodThoughts(thoughtCache);

            // 检查是否存在任何负面服装思想
            foreach (Thought thought in thoughtCache)
            {
                if (thought == null)
                    continue;

                // 检查是否在负面服装思想列表中
                if (cachedNegativeApparelThoughts.Any(t => t == thought.def))
                {
                    // 确保该思想没有被其他机制抵消
                    if (!ThoughtUtility.ThoughtNullified(context.Pawn, thought.def))
                    {
                        context.ResultDetail = $"Pawn衣衫褴褛: {thought.def.label}";
                        return true;
                    }
                }
            }

            context.ResultDetail = "Pawn服装状况良好";
            return false;
        }

        /// <summary>
        /// 检测Pawn是否缺少特定身体部位的装备
        /// </summary>
        private bool CheckMissingApparel(ConditionCheckContext context)
        {
            if (RequiredBodyPartGroups == null || RequiredBodyPartGroups.Count == 0)
            {
                context.ResultDetail = "未配置要求的身体部位组";
                return false;
            }

            // 获取Pawn当前所有已覆盖的部位组
            var coveredGroups = new HashSet<BodyPartGroupDef>();
            var wornApparel = context.Pawn.apparel.WornApparel;

            foreach (Apparel apparel in wornApparel)
            {
                if (apparel?.def?.apparel == null)
                    continue;

                foreach (BodyPartGroupDef group in apparel.def.apparel.bodyPartGroups)
                {
                    coveredGroups.Add(group);
                }
            }

            // 检查是否有未覆盖的必需部位
            var missingGroups = RequiredBodyPartGroups.Where(g => !coveredGroups.Contains(g)).ToList();

            if (missingGroups.Count > 0)
            {
                context.ResultDetail = $"缺少部位装备: {string.Join(", ", missingGroups.Select(g => g.label))}";
                return true;
            }

            context.ResultDetail = $"所有必需部位都已覆盖: {string.Join(", ", RequiredBodyPartGroups.Select(g => g.label))}";
            return false;
        }

        /// <summary>
        /// 检测Pawn是否穿着指定类型的服装
        /// </summary>
        private bool CheckWearingSpecific(ConditionCheckContext context)
        {
            ThingDef targetDef = GetTargetApparelDef();
            
            if (targetDef == null)
            {
                context.ResultDetail = "未配置目标服装";
                return false;
            }

            // 检查是否穿着目标服装
            bool isWearing = context.Pawn.apparel.WornApparel.Any(a => a?.def == targetDef);

            if (isWearing)
            {
                context.ResultDetail = $"穿着目标服装: {targetDef.label}";
                return true;
            }

            context.ResultDetail = $"未穿着目标服装: {targetDef.label}";
            return false;
        }

        /// <summary>
        /// 检测Pawn的最低服装品质是否低于阈值
        /// </summary>
        private bool CheckQualityBelow(ConditionCheckContext context)
        {
            var wornApparel = context.Pawn.apparel.WornApparel;
            
            if (wornApparel == null || wornApparel.Count == 0)
            {
                context.ResultDetail = "未穿着任何服装（视为品质不合格）";
                return true;
            }

            // 找出品质最低的服装
            QualityCategory minQuality = QualityCategory.Legendary;
            Apparel worstApparel = null;

            foreach (Apparel apparel in wornApparel)
            {
                if (apparel == null)
                    continue;

                QualityCategory quality = apparel.TryGetQuality(out QualityCategory q) ? q : QualityCategory.Normal;

                if (quality < minQuality)
                {
                    minQuality = quality;
                    worstApparel = apparel;
                }
            }

            // 比较品质
            if (minQuality < MinQualityThreshold)
            {
                context.ResultDetail = $"最低服装品质: {minQuality} (阈值: {MinQualityThreshold}), 最差物品: {worstApparel?.def.label ?? "未知"}";
                return true;
            }

            context.ResultDetail = $"最低服装品质: {minQuality} (符合要求)";
            return false;
        }

        /// <summary>
        /// 检测Pawn的总服装覆盖度是否低于阈值
        /// 覆盖度基于身体部位组的覆盖率计算
        /// </summary>
        private bool CheckCoverageBelow(ConditionCheckContext context)
        {
            var wornApparel = context.Pawn.apparel.WornApparel;
            
            if (wornApparel == null || wornApparel.Count == 0)
            {
                context.ResultDetail = "未穿着任何服装（覆盖度0%）";
                return true;
            }

            // 收集所有被覆盖的身体部位组
            var coveredParts = new HashSet<BodyPartGroupDef>();

            foreach (Apparel apparel in wornApparel)
            {
                if (apparel?.def?.apparel == null)
                    continue;

                foreach (BodyPartGroupDef group in apparel.def.apparel.bodyPartGroups)
                {
                    coveredParts.Add(group);
                }
            }

            // 计算理论最大覆盖部位数（核心身体部位）
            int maxCoverableParts = GetMaxCoverableBodyPartGroups().Count;
            float coverageRatio = maxCoverableParts > 0 ? (float)coveredParts.Count / maxCoverableParts : 0f;

            if (coverageRatio < CoverageThreshold)
            {
                context.ResultDetail = $"服装覆盖度: {coverageRatio * 100:F1}% (阈值: {CoverageThreshold * 100:F1}%)";
                return true;
            }

            context.ResultDetail = $"服装覆盖度: {coverageRatio * 100:F1}% (符合要求)";
            return false;
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 获取目标服装Def
        /// 优先使用直接引用，其次使用名称查找
        /// </summary>
        private ThingDef GetTargetApparelDef()
        {
            if (TargetApparelDef != null)
                return TargetApparelDef;

            if (TargetApparelDefNames != null && TargetApparelDefNames.Count > 0)
            {
                foreach (string defName in TargetApparelDefNames)
                {
                    ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                    if (def != null)
                        return def;
                }
            }

            return null;
        }

        /// <summary>
        /// 初始化负面服装思想缓存
        /// 从 ThoughtGroupDef 中提取所有与服装相关的负面思想
        /// </summary>
        private void InitializeNegativeApparelThoughts()
        {
            cachedNegativeApparelThoughts = [];

            // 备用方案：手动添加常见的负面服装思想
            AddCommonNegativeApparelThoughts();
        }

        /// <summary>
        /// 添加常见的负面服装思想作为备用
        /// 这些是原版和常见mod中的标准负面服装思想
        /// </summary>
        private void AddCommonNegativeApparelThoughts()
        {
            // 原版负面服装思想
            string[] commonNegativeThoughts =
            [
                "ApparelScoreBroken",          // 破烂服装
                "ApparelScoreShoddy",          // 劣质服装
                "ApparelScorePoor",            // 低质量服装
                "ApparelScoreAwful",           // 极差服装
                "Naked",                       // 裸体
                "NoPants",                     // 无裤子
                "No Shirt",                    // 无上衣
                "WearingApparelDeath",         // 穿着死者服装
                "WearingApparelCorpseBlood",   // 穿着沾血服装
                "WearingApparelTattered"       // 穿着破旧服装
            ];

            foreach (string thoughtDefName in commonNegativeThoughts)
            {
                ThoughtDef def = DefDatabase<ThoughtDef>.GetNamedSilentFail(thoughtDefName);
                if (def != null)
                {
                    cachedNegativeApparelThoughts.Add(def);
                }
            }
        }

        /// <summary>
        /// 获取可覆盖的最大身体部位组集合
        /// 用于计算覆盖度百分比
        /// </summary>
        private static List<BodyPartGroupDef> cachedMaxBodyPartGroups;

        private static List<BodyPartGroupDef> GetMaxCoverableBodyPartGroups()
        {
            if (cachedMaxBodyPartGroups != null)
                return cachedMaxBodyPartGroups;

            cachedMaxBodyPartGroups = [];

            // 核心可覆盖部位： torso（躯干）、legs（腿部）、arms（手臂）、shoulders（肩膀）、neck（颈部）、head（头部）
            string[] coreBodyPartGroups =
            [
                "Torso",
                "Legs",
                "Arms",
                "Shoulders",
                "Neck",
                "Head",
                "Feet"
            ];

            foreach (string groupName in coreBodyPartGroups)
            {
                BodyPartGroupDef def = DefDatabase<BodyPartGroupDef>.GetNamedSilentFail(groupName);
                if (def != null)
                {
                    cachedMaxBodyPartGroups.Add(def);
                }
            }

            return cachedMaxBodyPartGroups;
        }

        #endregion
    }
}
