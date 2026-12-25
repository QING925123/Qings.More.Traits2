using System.Collections.Generic;
using Verse;

namespace QING_Traits.TraitRaritySystem
{
    /// <summary>
    /// 特性稀有度默认值定义
    /// 用于设置全局默认稀有度，当特性没有指定 TraitRarityExtension 时使用
    /// 
    /// 使用方式（在任意XML文件中，如 Qing_TraitRarityDefs.xml）：
    /// &lt;QING_Traits.TraitRaritySystem.TraitRarityDefaultDef&gt;
    ///     &lt;defName&gt;QING_RarityDefault&lt;/defName&gt;
    ///     &lt;rarity&gt;N&lt;/rarity&gt;
    ///     &lt;applyCommonality&gt;true&lt;/applyCommonality&gt;
    ///     &lt;applyMarketValue&gt;true&lt;/applyMarketValue&gt;
    /// &lt;/QING_Traits.TraitRaritySystem.TraitRarityDefaultDef&gt;
    /// 
    /// 注意：
    /// - 整个mod只需要一个 TraitRarityDefaultDef
    /// - 如果特性有自己的 TraitRarityExtension，则优先使用特性的设置
    /// - 如果没有 TraitRarityDefaultDef，则没有指定稀有度的特性不会被着色
    /// </summary>
    public class TraitRarityDefaultDef : Def
    {
        /// <summary>
        /// 默认稀有度类型
        /// </summary>
        public RarityType rarity = RarityType.N;

        /// <summary>
        /// 是否应用稀有度的commonality（默认true）
        /// </summary>
        public bool applyCommonality = true;

        /// <summary>
        /// 是否应用稀有度的marketValueFactorOffset（默认true）
        /// </summary>
        public bool applyMarketValue = true;

        /// <summary>
        /// 获取全局默认稀有度定义
        /// </summary>
        public static TraitRarityDefaultDef GetDefault()
        {
            List<TraitRarityDefaultDef> defs = DefDatabase<TraitRarityDefaultDef>.AllDefsListForReading;
            if (defs.Count > 0)
            {
                return defs[0];
            }
            return null;
        }
    }
}
