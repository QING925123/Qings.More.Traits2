using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 「特性组合」心情配置扩展（DefModExtension）
    ///
    /// ============================================================
    /// 为什么需要它
    /// ============================================================
    /// ThoughtDef 自带的 &lt;requiredTraits&gt; 是 **OR** 语义——
    /// `ThoughtUtility.CanGetThought` 里只要命中一个就 break 放行。
    /// 所以「同时拥有 A 和 B 才触发」这种 AND 判定，纯 XML 表达不出来，
    /// 必须自己写 worker。本扩展就是这个 worker 的数据来源。
    ///
    /// 用法：
    ///   &lt;modExtensions&gt;
    ///     &lt;li Class="QING_Traits.ThoughtExtension_CombinedTraits"&gt;
    ///       &lt;allOf&gt;
    ///         &lt;li&gt;QING_JZS&lt;/li&gt;
    ///         &lt;li&gt;QING_CS&lt;/li&gt;
    ///       &lt;/allOf&gt;
    ///     &lt;/li&gt;
    ///   &lt;/modExtensions&gt;
    ///
    /// ============================================================
    /// 与 requiredTraits 的分工
    /// ============================================================
    /// - 想「有 A 或 B 之一即可」→ 用原版 &lt;requiredTraits&gt;，不要用本扩展。
    /// - 想「A 和 B 都要有」→ 用本扩展的 allOf。
    /// - 两者可以叠加：requiredTraits 先由框架判（不满足直接不进 worker），
    ///   allOf 再由 worker 判，等于 (A|B) &amp;&amp; (C&amp;&amp;D)。
    /// </summary>
    public class ThoughtExtension_CombinedTraits : DefModExtension
    {
        /// <summary>
        /// 必须「全部拥有」才会触发的心情。
        /// 空列表时该心情永不触发（由 ConfigErrors 提前告警）。
        /// </summary>
        public List<TraitDef> allOf = new List<TraitDef>();

        /// <summary>
        /// 是否反相：改成「一个都没有」才触发。
        /// false（默认）：allOf 全中 → 触发。
        /// true            ：allOf 一个都没中 → 触发（常用于「与这组特性完全不沾边」的场合）。
        /// </summary>
        public bool invert = false;

        public override IEnumerable<string> ConfigErrors()
        {
            if (allOf == null || allOf.Count == 0)
            {
                yield return "ThoughtExtension_CombinedTraits 未配置 allOf，该心情将永不触发。";
                yield break;
            }

            // 只有一个元素时，本扩展等价于 requiredTraits，属于设计冗余，提示一下但不报错
            if (allOf.Count == 1 && !invert)
            {
                yield return "ThoughtExtension_CombinedTraits 的 allOf 只有 1 个元素，建议直接改用 ThoughtDef 的 <requiredTraits>。";
            }

            for (int i = 0; i < allOf.Count; i++)
            {
                if (allOf[i] == null)
                {
                    yield return $"ThoughtExtension_CombinedTraits 的 allOf[{i}] 为空或 defName 拼写错误（未能解析到 TraitDef）。";
                }
            }
        }
    }
}
