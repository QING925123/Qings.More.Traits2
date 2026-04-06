using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 毒舌特性持续社交看法工作器
    /// 处理毒舌特性的持续社交看法
    /// </summary>
    public class ThoughtWorker_DS_Opinion : ThoughtWorker
    {
        /// <summary>
        /// 当前社交思考状态
        /// </summary>
        protected override ThoughtState CurrentSocialStateInternal(Pawn pawn, Pawn other)
        {
            // 检查pawn和other是否有效
            if (pawn == null || other == null)
                return ThoughtState.Inactive;

            // 检查other是否有毒舌特性
            if (!other.story.traits.HasTrait(DefDatabase<TraitDef>.GetNamed("QING_DS")))
                return ThoughtState.Inactive;

            // 检查两个Pawn是否相互认识
            if (!RelationsUtility.PawnsKnowEachOther(pawn, other))
                return ThoughtState.Inactive;

            // 只要满足以上条件，就显示持续的社交看法
            return ThoughtState.ActiveDefault;
        }
    }
}
