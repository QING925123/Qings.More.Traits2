using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 「同类同伴计数」心情配置扩展（DefModExtension）
    ///
    /// ============================================================
    /// 用途
    /// ============================================================
    /// 让心情随「殖民地里有几个跟我同特性的人」变化。
    /// 群居型（群居本能）、独行型（独狼）、职业型（矿工越多越来劲）都靠它。
    ///
    /// 用法：
    ///   &lt;modExtensions&gt;
    ///     &lt;li Class="QING_Traits.ThoughtExtension_TraitPeers"&gt;
    ///       &lt;trait&gt;QING_RL&lt;/trait&gt;
    ///       &lt;stageThresholds&gt;
    ///         &lt;li&gt;2&lt;/li&gt;
    ///         &lt;li&gt;4&lt;/li&gt;
    ///       &lt;/stageThresholds&gt;
    ///     &lt;/li&gt;
    ///   &lt;/modExtensions&gt;
    ///
    /// stageThresholds 的含义：第 i 档需要「同类人数 ≥ stageThresholds[i]」。
    /// 上例中 2 人 → 第 0 档，4 人 → 第 1 档，不足 2 人 → 不触发。
    /// 所以 stages 的条数必须 ≥ stageThresholds 的条数（由 ConfigErrors 检查）。
    /// </summary>
    public class ThoughtExtension_TraitPeers : DefModExtension
    {
        /// <summary>
        /// 用来比对的特性。判定的是「地图上其他殖民者里有几个拥有这个特性」。
        /// </summary>
        public TraitDef trait;

        /// <summary>
        /// 各档的人数门槛，升序。
        /// 空列表时退化为「至少 1 个同类即触发第 0 档」。
        /// </summary>
        public List<int> stageThresholds = new List<int>();

        /// <summary>
        /// 是否把自己算进同类人数。
        /// true  ：最小值为 1（自己），适合「我们这类人」的叙事。
        /// false（默认）：只数别人，适合「殖民地还有几个同伴」的叙事。
        /// </summary>
        public bool countSelf = false;

        public override IEnumerable<string> ConfigErrors()
        {
            if (trait == null)
            {
                yield return "ThoughtExtension_TraitPeers 未配置 trait，该心情将永不触发。";
                yield break;
            }

            if (stageThresholds != null)
            {
                for (int i = 1; i < stageThresholds.Count; i++)
                {
                    if (stageThresholds[i] <= stageThresholds[i - 1])
                    {
                        yield return $"ThoughtExtension_TraitPeers 的 stageThresholds 必须严格升序，第 {i} 项 {stageThresholds[i]} 不大于前一项 {stageThresholds[i - 1]}。";
                    }
                }
            }
        }
    }
}
