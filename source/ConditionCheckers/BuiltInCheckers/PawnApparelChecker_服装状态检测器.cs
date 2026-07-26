using System;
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
        ApparelCoverageBelowThreshold,

        /// <summary>
        /// 服装耐久度是否低于阈值（破损/磨损检测）
        /// 参考原版 ThoughtWorker_ApparelDamaged
        /// </summary>
        ApparelDamagedBelowThreshold,

        /// <summary>
        /// 是否穿着死人的衣服
        /// 参考原版 ThoughtWorker_DeadMansApparel
        /// </summary>
        WearingDeadMansApparel,

        /// <summary>
        /// 是否穿着性别不匹配的服装
        /// 参考原版 ThoughtWorker_WrongApparelGender
        /// </summary>
        WearingWrongGenderApparel,

        /// <summary>
        /// 服装平均品质是否低于指定等级
        /// 参考 Fashionable Trait mod 的计算方式
        /// </summary>
        ApparelAverageQualityBelowThreshold,

        /// <summary>
        /// 服装总价值是否低于阈值
        /// 计算所有穿着衣物的市场价值总和
        /// </summary>
        ApparelTotalValueBelowThreshold,

        /// <summary>
        /// 是否穿着带有指定标签的服装
        /// 检测 apparel.tags 中是否包含目标标签
        /// </summary>
        WearingApparelWithTag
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
        /// 耐久度阈值（0.0-1.0）（用于 ApparelDamagedBelowThreshold 模式）
        /// 最低耐久度百分比低于此值时触发检测通过
        /// 参考原版：0.5=磨损, 0.2=破烂
        /// </summary>
        public float DurabilityThreshold { get; set; } = 0.5f;

        /// <summary>
        /// 平均品质阈值（用于 ApparelAverageQualityBelowThreshold 模式）
        /// 平均品质低于此值时触发检测通过
        /// </summary>
        public QualityCategory AverageQualityThreshold { get; set; } = QualityCategory.Normal;

        /// <summary>
        /// 总价值阈值（用于 ApparelTotalValueBelowThreshold 模式）
        /// 服装总市场价值低于此值时触发检测通过
        /// </summary>
        public float TotalValueThreshold { get; set; } = 100f;

        /// <summary>
        /// 目标服装标签（用于 WearingApparelWithTag 模式）
        /// 检测是否穿着带有此标签的服装
        /// </summary>
        public string TargetApparelTag { get; set; }

        /// <summary>
        /// 目标服装标签列表（备用，优先级低于 TargetApparelTag）
        /// </summary>
        public List<string> TargetApparelTags { get; set; }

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
            ApparelCheckMode.ApparelDamagedBelowThreshold => "服装耐久度检测",
            ApparelCheckMode.WearingDeadMansApparel => "死人衣服检测",
            ApparelCheckMode.WearingWrongGenderApparel => "性别不匹配服装检测",
            ApparelCheckMode.ApparelAverageQualityBelowThreshold => "服装平均品质检测",
            ApparelCheckMode.ApparelTotalValueBelowThreshold => "服装总价值检测",
            ApparelCheckMode.WearingApparelWithTag => "服装标签检测",
            _ => "服装状态检测"
        };

        public override string Description => "检测Pawn的服装穿戴状态";

        /// <summary>
        /// 重写缓存键：将模式和关键参数拼接到缓存键中
        /// 修复（v3.1）：原缓存仅用 CheckerId 作为key，导致同一Pawn在同一Tick内
        /// 被不同参数的同类型检测器检查时结果错误复用。
        /// </summary>
        public override string GetCacheKey()
        {
            return Mode switch
            {
                ApparelCheckMode.ApparelQualityBelowThreshold => $"PawnApparel_{Mode}_{MinQualityThreshold}",
                ApparelCheckMode.ApparelCoverageBelowThreshold => $"PawnApparel_{Mode}_{CoverageThreshold:F2}",
                ApparelCheckMode.ApparelDamagedBelowThreshold => $"PawnApparel_{Mode}_{DurabilityThreshold:F2}",
                ApparelCheckMode.ApparelAverageQualityBelowThreshold => $"PawnApparel_{Mode}_{AverageQualityThreshold}",
                ApparelCheckMode.ApparelTotalValueBelowThreshold => $"PawnApparel_{Mode}_{TotalValueThreshold:F0}",
                ApparelCheckMode.WearingSpecificApparel => $"PawnApparel_{Mode}_{TargetApparelDef?.defName ?? string.Join(",", TargetApparelDefNames ?? [])}",
                ApparelCheckMode.WearingApparelWithTag => $"PawnApparel_{Mode}_{TargetApparelTag ?? string.Join(",", TargetApparelTags ?? [])}",
                _ => CheckerId
            };
        }

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        /// <summary>
        /// 禁用冷却机制：服装变化需要实时响应，事件驱动架构已有间隔控制
        /// 符合项目约定：所有内置检测器 CooldownTicks 设为 0
        /// </summary>
        public override int CooldownTicks => 0;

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
                ApparelCheckMode.ApparelDamagedBelowThreshold => CheckDamagedBelow(context),
                ApparelCheckMode.WearingDeadMansApparel => CheckDeadMansApparel(context),
                ApparelCheckMode.WearingWrongGenderApparel => CheckWrongGenderApparel(context),
                ApparelCheckMode.ApparelAverageQualityBelowThreshold => CheckAverageQualityBelow(context),
                ApparelCheckMode.ApparelTotalValueBelowThreshold => CheckTotalValueBelow(context),
                ApparelCheckMode.WearingApparelWithTag => CheckWearingApparelWithTag(context),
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

        /// <summary>
        /// 检测Pawn的最低服装耐久度是否低于阈值
        /// 参考原版 ThoughtWorker_ApparelDamaged
        /// </summary>
        private bool CheckDamagedBelow(ConditionCheckContext context)
        {
            var wornApparel = context.Pawn.apparel.WornApparel;
            
            if (wornApparel == null || wornApparel.Count == 0)
            {
                context.ResultDetail = "未穿着任何服装（耐久度视为合格）";
                return false;
            }

            // 找出耐久度最低的服装
            float minDurability = 1f;
            Apparel worstApparel = null;

            foreach (Apparel apparel in wornApparel)
            {
                if (apparel == null)
                    continue;

                // 跳过不使用生命值的物品，或设置了不关心破损的服装
                if (!apparel.def.useHitPoints || apparel.def.apparel?.careIfDamaged == false)
                    continue;

                float durability = apparel.MaxHitPoints > 0 ? (float)apparel.HitPoints / apparel.MaxHitPoints : 1f;

                if (durability < minDurability)
                {
                    minDurability = durability;
                    worstApparel = apparel;
                }
            }

            // 比较耐久度
            if (minDurability < DurabilityThreshold)
            {
                context.ResultDetail = $"最低服装耐久度: {minDurability * 100:F1}% (阈值: {DurabilityThreshold * 100:F1}%), 最差物品: {worstApparel?.def.label ?? "未知"}";
                return true;
            }

            context.ResultDetail = $"最低服装耐久度: {minDurability * 100:F1}% (符合要求)";
            return false;
        }

        /// <summary>
        /// 检测Pawn是否穿着死人的衣服
        /// 参考原版 ThoughtWorker_DeadMansApparel
        /// </summary>
        private bool CheckDeadMansApparel(ConditionCheckContext context)
        {
            var wornApparel = context.Pawn.apparel.WornApparel;
            
            if (wornApparel == null || wornApparel.Count == 0)
            {
                context.ResultDetail = "未穿着任何服装";
                return false;
            }

            int deadMansCount = 0;
            Apparel firstDeadMansApparel = null;

            foreach (Apparel apparel in wornApparel)
            {
                if (apparel == null)
                    continue;

                // 检查是否是死人衣服，且该服装关心是否被尸体穿过
                if (apparel.WornByCorpse && apparel.def.apparel?.careIfWornByCorpse != false)
                {
                    deadMansCount++;
                    if (firstDeadMansApparel == null)
                        firstDeadMansApparel = apparel;
                }
            }

            if (deadMansCount > 0)
            {
                context.ResultDetail = $"穿着 {deadMansCount} 件死人衣服: {firstDeadMansApparel?.def.label ?? "未知"}";
                return true;
            }

            context.ResultDetail = "未穿着死人衣服";
            return false;
        }

        /// <summary>
        /// 检测Pawn是否穿着性别不匹配的服装
        /// 参考原版 ThoughtWorker_WrongApparelGender
        /// </summary>
        private bool CheckWrongGenderApparel(ConditionCheckContext context)
        {
            var wornApparel = context.Pawn.apparel.WornApparel;
            
            if (wornApparel == null || wornApparel.Count == 0)
            {
                context.ResultDetail = "未穿着任何服装";
                return false;
            }

            Gender pawnGender = context.Pawn.gender;
            int wrongGenderCount = 0;
            Apparel firstWrongApparel = null;

            foreach (Apparel apparel in wornApparel)
            {
                if (apparel?.def?.apparel == null)
                    continue;

                Gender apparelGender = apparel.def.apparel.gender;
                
                // 无性别限制或Pawn无性别，跳过
                if (apparelGender == Gender.None || pawnGender == Gender.None)
                    continue;

                if (apparelGender != pawnGender)
                {
                    wrongGenderCount++;
                    if (firstWrongApparel == null)
                        firstWrongApparel = apparel;
                }
            }

            if (wrongGenderCount > 0)
            {
                context.ResultDetail = $"穿着 {wrongGenderCount} 件性别不匹配服装: {firstWrongApparel?.def.label ?? "未知"}";
                return true;
            }

            context.ResultDetail = "所有服装性别匹配";
            return false;
        }

        /// <summary>
        /// 检测Pawn的平均服装品质是否低于阈值
        /// 参考 Fashionable Trait mod 的计算方式
        /// </summary>
        private bool CheckAverageQualityBelow(ConditionCheckContext context)
        {
            var wornApparel = context.Pawn.apparel.WornApparel;
            
            if (wornApparel == null || wornApparel.Count == 0)
            {
                context.ResultDetail = "未穿着任何服装（视为平均品质不合格）";
                return true;
            }

            int validClothesCount = 0;
            int totalQuality = 0;

            for (int i = 0; i < wornApparel.Count; i++)
            {
                Apparel apparel = wornApparel[i];
                if (apparel == null)
                    continue;

                // 只计算有品质的服装
                if (apparel.TryGetQuality(out QualityCategory quality))
                {
                    validClothesCount++;
                    totalQuality += (int)quality;
                }
            }

            if (validClothesCount == 0)
            {
                context.ResultDetail = "没有有品质的服装（视为平均品质不合格）";
                return true;
            }

            float averageQuality = (float)totalQuality / validClothesCount;
            QualityCategory avgCategory = (QualityCategory)Math.Round(averageQuality);

            if (avgCategory < AverageQualityThreshold)
            {
                context.ResultDetail = $"平均服装品质: {avgCategory} ({averageQuality:F2}) (阈值: {AverageQualityThreshold}), 有效服装数: {validClothesCount}";
                return true;
            }

            context.ResultDetail = $"平均服装品质: {avgCategory} ({averageQuality:F2}) (符合要求)";
            return false;
        }

        /// <summary>
        /// 检测Pawn的服装总价值是否低于阈值
        /// 计算所有穿着衣物的市场价值总和
        /// </summary>
        private bool CheckTotalValueBelow(ConditionCheckContext context)
        {
            var wornApparel = context.Pawn.apparel.WornApparel;
            
            if (wornApparel == null || wornApparel.Count == 0)
            {
                context.ResultDetail = "未穿着任何服装（总价值为0）";
                return 0f < TotalValueThreshold;
            }

            float totalValue = 0f;

            foreach (Apparel apparel in wornApparel)
            {
                if (apparel == null)
                    continue;

                totalValue += apparel.MarketValue;
            }

            if (totalValue < TotalValueThreshold)
            {
                context.ResultDetail = $"服装总价值: {totalValue:F2} (阈值: {TotalValueThreshold:F2})";
                return true;
            }

            context.ResultDetail = $"服装总价值: {totalValue:F2} (符合要求)";
            return false;
        }

        /// <summary>
        /// 检测Pawn是否穿着带有指定标签的服装
        /// 检查 apparel.tags 中是否包含目标标签
        /// </summary>
        private bool CheckWearingApparelWithTag(ConditionCheckContext context)
        {
            var targetTags = GetTargetApparelTags();
            
            if (targetTags == null || targetTags.Count == 0)
            {
                context.ResultDetail = "未配置目标服装标签";
                return false;
            }

            var wornApparel = context.Pawn.apparel.WornApparel;
            
            if (wornApparel == null || wornApparel.Count == 0)
            {
                context.ResultDetail = "未穿着任何服装";
                return false;
            }

            foreach (Apparel apparel in wornApparel)
            {
                if (apparel?.def?.apparel?.tags == null)
                    continue;

                foreach (string tag in apparel.def.apparel.tags)
                {
                    if (targetTags.Contains(tag))
                    {
                        context.ResultDetail = $"穿着带标签 '{tag}' 的服装: {apparel.def.label}";
                        return true;
                    }
                }
            }

            context.ResultDetail = $"未穿着带指定标签的服装";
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
        /// 获取目标服装标签列表
        /// 优先使用直接配置，其次使用列表配置
        /// </summary>
        private List<string> GetTargetApparelTags()
        {
            var tags = new List<string>();

            if (!TargetApparelTag.NullOrEmpty())
            {
                tags.Add(TargetApparelTag);
            }

            if (TargetApparelTags != null && TargetApparelTags.Count > 0)
            {
                foreach (string tag in TargetApparelTags)
                {
                    if (!tag.NullOrEmpty() && !tags.Contains(tag))
                    {
                        tags.Add(tag);
                    }
                }
            }

            return tags;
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
