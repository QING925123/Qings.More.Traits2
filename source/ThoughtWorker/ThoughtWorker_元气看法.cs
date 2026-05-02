using System;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 元气·亲和力 - 社交看法检测器
    /// 
    /// 设计意图：
    /// 当其他Pawn看到元气持有者时，产生+50的正面看法
    /// 
    /// 核心机制：
    /// - 检测otherPawn是否是元气持有者
    /// - 如果是 → 返回+50看法
    ///
    /// ⚠️ 重要说明：
    /// Thought_SituationalSocial 类型必须重写 CurrentSocialStateInternal() 方法！
    /// 
    /// 占位符说明：
    /// {0} → 元气持有者名字（由RimWorld自动替换为otherPawn）
    /// {1} → 当前观察者名字（由RimWorld自动替换为pawn）
    /// </summary>
    public class ThoughtWorker_YQ_VitalityOpinion : ThoughtWorker
    {
        #region 目标名字缓存

        private string cachedTargetName = "";

        #endregion

        /// <summary>
        /// 社交看法状态检测 - 必须实现此方法！
        /// </summary>
        protected override ThoughtState CurrentSocialStateInternal(Pawn pawn, Pawn otherPawn)
        {
            if (otherPawn == null || otherPawn == pawn)
                return ThoughtState.Inactive;

            if (!QING_TraitCache.HasTrait(otherPawn, "QING_YQ"))
                return ThoughtState.Inactive;

            cachedTargetName = otherPawn.LabelShort;
            return ThoughtState.ActiveAtStage(0);
        }

        public override string PostProcessDescription(Pawn pawn, string description)
        {
            if (string.IsNullOrEmpty(cachedTargetName))
                return description;

            return description.Formatted(cachedTargetName, pawn.LabelShort);
        }
    }
}
