using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 社交心情「观察对方特性」配置扩展（DefModExtension）
    ///
    /// ============================================================
    /// 设计意图
    /// ============================================================
    /// 本项目有大量「看到某种人就产生看法」的社交心情（Thought_SituationalSocial）。
    /// 如果每条心情都写一个 ThoughtWorker 子类，20 条就是 20 个类，
    /// 不但代码重复，将来加一条「看到 X 特性的人」还得再开一个 .cs 并登记工程。
    ///
    /// 因此这里把「要看对方的哪些特性」抽成数据，写在 ThoughtDef 的 modExtensions 里：
    ///
    ///   &lt;modExtensions&gt;
    ///     &lt;li Class="QING_Traits.ThoughtExtension_ObservedTraits"&gt;
    ///       &lt;traits&gt;
    ///         &lt;li&gt;QING_YYGM&lt;/li&gt;
    ///       &lt;/traits&gt;
    ///     &lt;/li&gt;
    ///   &lt;/modExtensions&gt;
    ///
    /// 再由唯一的通用 worker（ThoughtWorker_SocialByTrait）读取本扩展做判定。
    /// 于是「新增一条社交心情」退化成纯 XML 工作，不再动 C#。
    ///
    /// ============================================================
    /// 注意事项
    /// ============================================================
    /// 1. 本扩展只描述「对方（otherPawn）身上的条件」。
    ///    「我自己必须是什么特性」请用 ThoughtDef 自带的 &lt;requiredTraits&gt; ——
    ///    ThoughtWorker.FailState() 会先走 ThoughtUtility.CanGetThought 把 requiredTraits 判掉，
    ///    worker 里不需要、也不应该重复判断。
    /// 2. 本扩展不影响「心情正负」：正负完全由 stages 的 baseMoodEffect / baseOpinionOffset 决定，
    ///    同一个扩展可以被正面心情和负面心情同时引用。
    /// 3. traits 为空列表时 worker 直接返回 Inactive（视为配置错误，不触发）。
    /// </summary>
    public class ThoughtExtension_ObservedTraits : DefModExtension
    {
        /// <summary>
        /// 需要观察的对方特性列表。
        /// 语义：对方「拥有其中任意一个」即算命中（OR 关系）。
        /// 写成空列表或只写无效 defName 时，该心情永不触发。
        /// </summary>
        public List<TraitDef> traits = new List<TraitDef>();

        /// <summary>
        /// 是否反相判定。
        /// false（默认）：对方「有」这些特性之一 → 命中。
        /// true            ：对方「完全没有」这些特性 → 命中。
        ///
        /// ⚠️ 注意与 ThoughtDef 自带的 &lt;invert&gt; 区分：
        ///    原版 invert 是在 PostProcessedState 里对本 worker 的最终结果取反，
        ///    语义是「没人时反而触发」这类场合；
        ///    本字段只反转「对方特性命中」这一步，不碰整体状态。
        ///    两者可以叠加使用，但通常只需要一个。
        /// </summary>
        public bool invert = false;

        /// <summary>
        /// Def 加载期的自检：把明显的配置错误尽早暴露在日志里，
        /// 而不是让玩家面对一条「永远不触发」的隐形心情。
        /// </summary>
        public override IEnumerable<string> ConfigErrors()
        {
            if (traits == null || traits.Count == 0)
            {
                yield return "ThoughtExtension_ObservedTraits 未配置任何 traits，该社交心情将永不触发。";
            }
            else
            {
                for (int i = 0; i < traits.Count; i++)
                {
                    if (traits[i] == null)
                    {
                        yield return $"ThoughtExtension_ObservedTraits 的 traits[{i}] 为空或 defName 拼写错误（未能解析到 TraitDef）。";
                    }
                }
            }
        }
    }
}
