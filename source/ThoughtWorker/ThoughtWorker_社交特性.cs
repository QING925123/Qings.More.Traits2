using System.Collections.Generic;
using RimWorld;
using Verse;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{
    /// <summary>
    /// 社交特性思考工作器
    /// 用于处理基于社交特性的思考状态
    /// </summary>
    public class ThoughtWorker_社交特性 : ThoughtWorker
    {
        /// <summary>
        /// 社交特性检测器
        /// </summary>
        private PawnSocialTraitChecker socialTraitChecker;

        /// <summary>
        /// 构造函数
        /// </summary>
        public ThoughtWorker_社交特性()
        {
            // 初始化社交特性检测器
            socialTraitChecker = new PawnSocialTraitChecker();
        }

        /// <summary>
        /// 当前社交思考状态
        /// </summary>
        protected override ThoughtState CurrentSocialStateInternal(Pawn pawn, Pawn other)
        {
            // 检查pawn和other是否有效
            if (pawn == null || other == null)
                return ThoughtState.Inactive;

            // 创建检测上下文
            var context = new ConditionCheckContext(pawn)
            {
                Instigator = other, // 将other作为目标
                Source = "ThoughtWorker_社交特性"
            };

            // 配置检测器参数
            ConfigureChecker();

            // 执行检测
            bool result = socialTraitChecker.Check(context);

            // 根据检测结果返回思考状态
            return result ? ThoughtState.ActiveAtStage(0) : ThoughtState.Inactive;
        }

        /// <summary>
        /// 配置检测器参数
        /// 这里可以根据需要进行配置
        /// </summary>
        private void ConfigureChecker()
        {
            // 配置检测模式
            socialTraitChecker.Mode = SocialTraitCheckMode.HasAnySocialTrait;

            // 配置其他参数
            socialTraitChecker.SameFactionOnly = false;
            socialTraitChecker.ValidWithDisfigured = true;
            socialTraitChecker.MinOpinion = -999;
            socialTraitChecker.MaxOpinion = 999;
        }

        /// <summary>
        /// 为特定社交特性创建配置
        /// </summary>
        /// <param name="traitDefs">目标特性列表</param>
        /// <param name="minOpinion">最小好感度</param>
        /// <param name="maxOpinion">最大好感度</param>
        public void ConfigureForSpecificTraits(List<TraitDef> traitDefs, int minOpinion = -999, int maxOpinion = 999)
        {
            socialTraitChecker.Mode = SocialTraitCheckMode.HasSpecificTrait;
            socialTraitChecker.TargetTraits = traitDefs;
            socialTraitChecker.MinOpinion = minOpinion;
            socialTraitChecker.MaxOpinion = maxOpinion;
        }

        /// <summary>
        /// 为特定类型的社交特性创建配置
        /// </summary>
        /// <param name="traitTypeIdentifier">特性类型标识符</param>
        /// <param name="traitDefPrefix">特性定义前缀</param>
        /// <param name="traitDefContains">特性定义包含字符串列表</param>
        public void ConfigureForTraitType(string traitTypeIdentifier = "", string traitDefPrefix = "", List<string> traitDefContains = null)
        {
            socialTraitChecker.Mode = SocialTraitCheckMode.HasSocialTraitOfType;
            socialTraitChecker.TraitTypeIdentifier = traitTypeIdentifier;
            socialTraitChecker.TraitDefPrefix = traitDefPrefix;
            socialTraitChecker.TraitDefContains = traitDefContains ?? new List<string>();
        }

        /// <summary>
        /// 配置检测器的通用参数
        /// </summary>
        /// <param name="sameFactionOnly">是否需要同一派系</param>
        /// <param name="validWithDisfigured">是否对毁容的Pawn有效</param>
        /// <param name="requireCapacityOfPawn">发起者需要的身体能力</param>
        /// <param name="requireCapacityOfTarget">目标需要的身体能力</param>
        public void ConfigureGeneralParams(bool sameFactionOnly = false, bool validWithDisfigured = true, 
            PawnCapacityDef requireCapacityOfPawn = null, PawnCapacityDef requireCapacityOfTarget = null)
        {
            socialTraitChecker.SameFactionOnly = sameFactionOnly;
            socialTraitChecker.ValidWithDisfigured = validWithDisfigured;
            socialTraitChecker.RequireCapacityOfPawn = requireCapacityOfPawn;
            socialTraitChecker.RequireCapacityOfTarget = requireCapacityOfTarget;
        }
    }
}
