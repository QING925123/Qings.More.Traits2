using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 社交特性检测模式
    /// </summary>
    public enum SocialTraitCheckMode
    {
        /// <summary>
        /// 检测目标是否拥有指定特性
        /// </summary>
        HasSpecificTrait,
        /// <summary>
        /// 检测目标是否拥有任何社交特性
        /// </summary>
        HasAnySocialTrait,
        /// <summary>
        /// 检测目标是否拥有特定类型的社交特性
        /// </summary>
        HasSocialTraitOfType
    }

    /// <summary>
    /// 社交特性检测器
    /// 用于检测Pawn的社交特性相关条件
    /// 作为一个通用框架，可以检测任意特性
    /// </summary>
    public class PawnSocialTraitChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 检测器唯一标识符
        /// </summary>
        public override string CheckerId => "QING_SocialTraitChecker";

        /// <summary>
        /// 检测器显示名称
        /// </summary>
        public override string Label => "社交特性检测器";

        /// <summary>
        /// 检测器描述
        /// </summary>
        public override string Description => "检测Pawn的社交特性相关条件，可配置检测任意特性";

        /// <summary>
        /// 检测频率
        /// </summary>
        public override CheckFrequency Frequency => CheckFrequency.EventDriven;

        /// <summary>
        /// 检测模式
        /// </summary>
        public SocialTraitCheckMode Mode { get; set; } = SocialTraitCheckMode.HasSpecificTrait;

        /// <summary>
        /// 目标特性列表
        /// </summary>
        public List<TraitDef> TargetTraits { get; set; } = new List<TraitDef>();

        /// <summary>
        /// 特性类型标识符
        /// </summary>
        public string TraitTypeIdentifier { get; set; } = "";

        /// <summary>
        /// 特性定义名称前缀
        /// </summary>
        public string TraitDefPrefix { get; set; } = "";

        /// <summary>
        /// 特性定义名称包含字符串
        /// </summary>
        public List<string> TraitDefContains { get; set; } = new List<string>();

        /// <summary>
        /// 是否需要同一派系
        /// </summary>
        public bool SameFactionOnly { get; set; } = false;

        /// <summary>
        /// 是否对毁容的Pawn有效
        /// </summary>
        public bool ValidWithDisfigured { get; set; } = true;

        /// <summary>
        /// 发起者需要的身体能力
        /// </summary>
        public PawnCapacityDef RequireCapacityOfPawn { get; set; } = null;

        /// <summary>
        /// 目标需要的身体能力
        /// </summary>
        public PawnCapacityDef RequireCapacityOfTarget { get; set; } = null;

        /// <summary>
        /// 最小好感度
        /// </summary>
        public int MinOpinion { get; set; } = -999;

        /// <summary>
        /// 最大好感度
        /// </summary>
        public int MaxOpinion { get; set; } = 999;

        /// <summary>
        /// 实际的条件检测逻辑
        /// </summary>
        protected override bool DoCheck(ConditionCheckContext context)
        {
            // 获取目标Pawn
            Pawn target = context.Instigator;
            if (target == null)
                return false;

            // 检查目标是否是类人生物
            if (!target.RaceProps.Humanlike)
                return false;

            // 检查两个Pawn是否相互认识
            if (!RelationsUtility.PawnsKnowEachOther(context.Pawn, target))
                return false;

            // 检查是否对毁容的Pawn有效
            if (!ValidWithDisfigured && RelationsUtility.IsDisfigured(target, null, false))
                return false;

            // 检查是否需要同一派系
            if (SameFactionOnly && context.Pawn.Faction != target.Faction)
                return false;

            // 检查发起者是否具有需要的身体能力
            if (RequireCapacityOfPawn != null && !context.Pawn.health.capacities.CapableOf(RequireCapacityOfPawn))
                return false;

            // 检查目标是否具有需要的身体能力
            if (RequireCapacityOfTarget != null && !target.health.capacities.CapableOf(RequireCapacityOfTarget))
                return false;

            // 检查好感度
            int opinion = context.Pawn.relations.OpinionOf(target);
            if (opinion < MinOpinion || opinion > MaxOpinion)
                return false;

            // 根据检测模式检查特性
            switch (Mode)
            {
                case SocialTraitCheckMode.HasSpecificTrait:
                    return TargetTraits != null && TargetTraits.Any(trait => target.story.traits.HasTrait(trait));

                case SocialTraitCheckMode.HasAnySocialTrait:
                    // 检查目标是否拥有任何特性（可以根据需要扩展此逻辑）
                    return target.story.traits.allTraits.Any();

                case SocialTraitCheckMode.HasSocialTraitOfType:
                    // 根据配置的特性类型标识符、前缀或包含字符串进行检查
                    return target.story.traits.allTraits.Any(trait => {
                        bool match = false;
                        
                        // 检查特性类型标识符
                        if (!string.IsNullOrEmpty(TraitTypeIdentifier) && 
                            trait.def.defName.Contains(TraitTypeIdentifier))
                        {
                            match = true;
                        }
                        
                        // 检查特性定义前缀
                        if (!match && !string.IsNullOrEmpty(TraitDefPrefix) && 
                            trait.def.defName.StartsWith(TraitDefPrefix))
                        {
                            match = true;
                        }
                        
                        // 检查特性定义包含字符串
                        if (!match && TraitDefContains != null && TraitDefContains.Any() && 
                            TraitDefContains.Any(containsStr => trait.def.defName.Contains(containsStr)))
                        {
                            match = true;
                        }
                        
                        return match;
                    });

                default:
                    return false;
            }
        }

        /// <summary>
        /// 条件满足时的回调
        /// </summary>
        public override void OnConditionMet(ConditionCheckContext context)
        {
            base.OnConditionMet(context);
            // 这里可以添加额外的逻辑，例如触发特殊的社交互动
        }
    }
}
