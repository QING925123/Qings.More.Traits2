using System;
using System.Collections.Generic;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 病娇·执念看法 - 社交看法检测器
    /// 
    /// 设计意图：
    /// 当病娇对某个角色使用执念技能后，对该角色产生极度的正面看法（+100）
    /// 
    /// 核心机制：
    /// - 检测当前Pawn是否是病娇
    /// - 检测其他Pawn是否被当前病娇标记为执念目标
    /// - 如果是 → 返回+100看法
    /// 
    /// 适用场景：
    /// - 社交面板显示
    /// - 影响互动行为
    /// 
    /// ⚠️ 重要说明：
    /// Thought_SituationalSocial 类型必须重写 CurrentSocialStateInternal() 方法！
    /// 不能使用 CurrentStateInternal()，否则会抛出 NotImplementedException
    /// 
    /// 占位符说明：
    /// {0} → 执念目标名字（由RimWorld自动替换为otherPawn）
    /// {1} → 病娇自己的名字（由RimWorld自动替换为pawn）
    /// </summary>
    public class ThoughtWorker_BJ_ObsessionOpinion : ThoughtWorker
    {
        #region 目标名字缓存

        private string cachedTargetName = "";

        #endregion

        /// <summary>
        /// 社交看法状态检测 - 必须实现此方法！
        /// 
        /// 参数说明：
        /// - pawn: 当前检测的角色（病娇）
        /// - otherPawn: 交互的目标角色（可能是执念目标）
        /// 
        /// 返回值：
        /// - ActiveAtStage(0): 有执念关系，显示+100看法
        /// - Inactive: 无执念关系
        /// </summary>
        protected override ThoughtState CurrentSocialStateInternal(Pawn pawn, Pawn otherPawn)
        {
            // 1. 检查是否有病娇特性
            if (!QING_TraitCache.HasTrait(pawn, "QING_BJ"))
                return ThoughtState.Inactive;

            // 2. 安全检查：确保目标有效
            if (otherPawn == null || otherPawn == pawn)
                return ThoughtState.Inactive;

            // 3. 检查otherPawn是否有被pawn执念的标记
            HediffComp_BJ_执念标记 marker = FindObsessionMarker(otherPawn, pawn);
            if (marker != null)
            {
                // 缓存目标名字供 PostProcessDescription 使用
                cachedTargetName = otherPawn.LabelShort;
                return ThoughtState.ActiveAtStage(0);
            }

            // 无执念标记 → 不触发
            cachedTargetName = "";
            return ThoughtState.Inactive;
        }

        /// <summary>
        /// 后处理描述文本 - 动态替换占位符为实际名字
        /// </summary>
        public override string PostProcessDescription(Pawn pawn, string description)
        {
            if (string.IsNullOrEmpty(cachedTargetName))
                return description;

            return description.Formatted(cachedTargetName, pawn.LabelShort);
        }

        #region 辅助方法

        /// <summary>
        /// 查找指定目标身上的执念标记组件
        /// 验证该标记是否属于指定的病娇角色
        /// </summary>
        private HediffComp_BJ_执念标记 FindObsessionMarker(Pawn target, Pawn yandere)
        {
            if (target?.health?.hediffSet == null)
                return null;

            foreach (Hediff hediff in target.health.hediffSet.hediffs)
            {
                if (hediff?.def != HediffDef.Named("QING_Hediff_Obsession"))
                    continue;

                var comp = hediff.TryGetComp<HediffComp_BJ_执念标记>();
                if (comp?.ObsessionSource == yandere)
                    return comp;
            }

            return null;
        }

        #endregion
    }
}
