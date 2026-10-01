using RimWorld;
using Verse;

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
    /// - 检测 otherPawn 是否是当前病娇的执念目标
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
    /// {0} → 执念目标名字（如"小明"）
    /// {1} → 病娇自己的名字（如"小红"）
    /// 
    /// V2.2 优化：
    /// 1. 改为向 GameComponent_BJ_执念管理器 做 O(1) 反向索引查询，
    ///    不再每次遍历目标身上的全部 Hediff，也不再每次调用 HediffDef.Named()
    /// 2. 移除实例字段 cachedTargetName（ThoughtWorker 是 ThoughtDef 级共享单例，
    ///    实例字段会被多个病娇互相覆盖，导致描述里显示别人的名字）
    /// </summary>
    public class ThoughtWorker_BJ_ObsessionOpinion : ThoughtWorker
    {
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

            // 3. O(1) 查询本病的执念目标，判断是否就是正在社交的这个对象
            Pawn target = GameComponent_BJ_执念管理器.GetObsessionTarget(pawn);
            if (target != null && target == otherPawn)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            // 无执念关系 → 不触发
            return ThoughtState.Inactive;
        }

        /// <summary>
        /// 后处理描述文本 - 动态替换占位符为实际名字
        /// 
        /// 注意：PostProcessDescription 只会收到 pawn 与 description，
        /// 拿不到 otherPawn，因此这里按需查询"该病娇的执念目标"。
        /// 语义上二者等价：能被替换进来的名字本来就是执念目标的名字。
        /// </summary>
        public override string PostProcessDescription(Pawn pawn, string description)
        {
            Pawn target = GameComponent_BJ_执念管理器.GetObsessionTarget(pawn);

            if (target == null || string.IsNullOrEmpty(target.LabelShort))
                return description;

            return description.Formatted(target.LabelShort, pawn.LabelShort);
        }
    }
}
