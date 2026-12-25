using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 「按好感度判定社交看法」的配置扩展
    ///
    /// 设计意图：
    ///   原版 Thought_SituationalSocial 只能按「固定条件」给固定心情，
    ///   而「记仇」的核心是「这个人在我心里是好是坏」——这是一条随好感浮动的连续量。
    ///   本扩展把「阈值 + 方向」外置成 XML 配置，让一条 worker 同时服务
    ///   「仇人在场（负）」和「恩人在场（正）」两个相反方向，
    ///   后续任何「按好感给心情」的特性都能直接复用，不必再写 worker。
    ///
    /// XML 用法：
    ///   &lt;modExtensions&gt;
    ///     &lt;li Class="QING_Traits.ThoughtExtension_OpinionThreshold"&gt;
    ///       &lt;requiredTrait&gt;QING_JC&lt;/requiredTrait&gt;
    ///       &lt;threshold&gt;-30&lt;/threshold&gt;
    ///       &lt;hostile&gt;true&lt;/hostile&gt;
    ///     &lt;/li&gt;
    ///   &lt;/modExtensions&gt;
    /// </summary>
    public class ThoughtExtension_OpinionThreshold : DefModExtension
    {
        /// <summary>需要拥有此特性才生效；留空则所有殖民者都适用</summary>
        public TraitDef requiredTrait;

        /// <summary>好感判定阈值</summary>
        public float threshold = -30f;

        /// <summary>
        /// 判定方向：
        ///   true  = 自己对对方的好感 ≤ threshold 时激活（仇人向，负面）
        ///   false = 自己对对方的好感 ≥ threshold 时激活（恩人向，正面）
        /// 两个方向阈值互不重叠，因此同一个人身上不可能同时出现两种心情。
        /// </summary>
        public bool hostile = true;
    }

    /// <summary>
    /// 按「自己对对方的好感（opinion）」判定是否产生社交心情
    ///
    /// 为什么用 opinion 而不是自建账本：
    ///   原版 Pawn.relations.OpinionOf(other) 本身就是一个恩怨账本——
    ///   被人善待会上涨、被人加害会下跌、有上下限、有自然回归，
    ///   而且关系面板直接显示给玩家看。再自建一套 Dictionary 只是重复造轮子，
    ///   还多一份存档负担与存档损坏风险。
    ///
    /// 1.7 实测要点：
    ///   挂了 workerClass 的 ThoughtDef，其 Description 会改调
    ///   PostProcessDescription(pawn, description)，只传 pawn 不传 otherPawn，
    ///   所以 label / description 里只能写 {PAWN} 系列占位符；
    ///   要点名「对面是谁」必须用 &lt;labelSocial&gt;（Thought_SituationalSocial 才支持）。
    /// </summary>
    public class ThoughtWorker_OpinionSocial : ThoughtWorker
    {
        protected override ThoughtState CurrentSocialStateInternal(Pawn pawn, Pawn otherPawn)
        {
            // ── 防御性空值检查 ──
            if (pawn == null || otherPawn == null)
                return ThoughtState.Inactive;

            // 自己看自己不算社交
            if (pawn == otherPawn)
                return ThoughtState.Inactive;

            // 关系系统缺失（极少数非人类实体）直接跳过
            if (pawn.relations == null)
                return ThoughtState.Inactive;

            // 死亡/销毁的对象不产生看法
            if (otherPawn.Dead || otherPawn.Destroyed)
                return ThoughtState.Inactive;

            // ── 读取配置 ──
            var ext = def.GetModExtension<ThoughtExtension_OpinionThreshold>();
            if (ext == null)
                return ThoughtState.Inactive;

            // ── 特性门控：只有「记仇」这类特性的持有者才会这样想 ──
            if (ext.requiredTrait != null && !QING_TraitCache.HasTrait(pawn, ext.requiredTrait.defName))
                return ThoughtState.Inactive;

            // ── 取好感并判定方向 ──
            int opinion = pawn.relations.OpinionOf(otherPawn);
            bool active = ext.hostile
                ? opinion <= ext.threshold
                : opinion >= ext.threshold;

            return active ? ThoughtState.ActiveAtStage(0) : ThoughtState.Inactive;
        }
    }
}
