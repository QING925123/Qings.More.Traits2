using System.Collections.Generic;
using Verse;

namespace QING_Traits.TraitPool
{
    /// <summary>
    /// 特性池标签扩展（注入式打标通路②）
    ///
    /// 挂在 TraitDef 的 modExtensions 上，就能让这个特性自动归属若干标签池，
    /// **不需要改动任何既有 TraitDef 的其他内容，也不需要写 QING_PoolDef**。
    ///
    /// XML 用法：
    /// &lt;modExtensions&gt;
    ///     &lt;li Class="QING_Traits.TraitPool.TraitPoolTagsExtension"&gt;
    ///         &lt;tags&gt;
    ///             &lt;li&gt;QING_TraitTag_Personality&lt;/li&gt;
    ///             &lt;li&gt;QING_TraitTag_Combat&lt;/li&gt;
    ///         &lt;/tags&gt;
    ///     &lt;/li&gt;
    /// &lt;/modExtensions&gt;
    ///
    /// 标签本身不区分「特性级 / 等级级」；如果你只想让某个 degree 归属标签，
    /// 用 QING_TraitTagDef.traitDefNames 里的 "Name:degree" 写法更合适。
    /// </summary>
    public class TraitPoolTagsExtension : DefModExtension
    {
        /// <summary>归属的标签 defName 列表（对应 QING_TraitTagDef.defName）</summary>
        public List<string> tags = [];
    }
}
