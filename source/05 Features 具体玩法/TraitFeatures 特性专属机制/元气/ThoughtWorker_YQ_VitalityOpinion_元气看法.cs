using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 元气·亲和力 - 社交看法检测器
    ///
    /// 设计意图：
    /// 当其他 Pawn 看到元气持有者时，产生正面看法。
    ///
    /// 核心机制：
    /// - 检测 otherPawn 是否是元气（QING_YQ）持有者
    /// - 如果是 → 返回 ActiveAtStage(0)，看法数值由 Def 的 baseOpinionOffset 决定
    ///
    /// ⚠️ 重要说明：
    /// Thought_SituationalSocial 类型必须重写 CurrentSocialStateInternal() 方法！
    /// 不能使用 CurrentStateInternal()，否则会抛出 NotImplementedException。
    ///
    /// ⚠️ 为什么这里不缓存对方名字、也不重写 PostProcessDescription：
    /// ThoughtWorker 是「一个 ThoughtDef 一个实例」的共享对象，
    /// 同一帧里会被拿去逐个判定「我对全图每一个人」的看法。
    /// 一旦把 otherPawn 的名字存进实例字段，下一个人的判定就会把它覆盖，
    /// 最终描述里出现的是别人的名字 —— 这也是 ThoughtWorker_BJ_ObsessionOpinion
    /// 在 V2.2 里删掉 cachedTargetName 的原因。
    ///
    /// 而 PostProcessDescription(Pawn pawn, string description) 的签名里没有 otherPawn，
    /// 拿不到对方就不可能安全地填对方名字。
    /// 因此本条的 description 不写任何占位符，改用「TA」泛指；
    /// 父类默认的 description.Formatted(p.Named("PAWN")) 对无占位符文本是空操作，安全。
    /// </summary>
    public class ThoughtWorker_YQ_VitalityOpinion : ThoughtWorker
    {
        /// <summary>
        /// 社交看法状态检测 - 必须实现此方法！
        /// </summary>
        protected override ThoughtState CurrentSocialStateInternal(Pawn pawn, Pawn otherPawn)
        {
            if (otherPawn == null || otherPawn == pawn)
                return ThoughtState.Inactive;

            if (!QING_TraitCache.HasTrait(otherPawn, "QING_YQ"))
                return ThoughtState.Inactive;

            return ThoughtState.ActiveAtStage(0);
        }
    }
}
