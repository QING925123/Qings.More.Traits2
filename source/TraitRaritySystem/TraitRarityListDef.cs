using System.Collections.Generic;
using Verse;

namespace QING_Traits.TraitRaritySystem
{
    /// <summary>
    /// 特性稀有度列表定义
    /// 用于批量指定一组特性的稀有度，避免在每个特性中添加 modExtensions
    /// 
    /// 使用方式（可以在特性XML文件末尾添加）：
    /// &lt;QING_Traits.TraitRaritySystem.TraitRarityListDef&gt;
    ///     &lt;defName&gt;QING_RarityList_B&lt;/defName&gt;
    ///     &lt;rarity&gt;B&lt;/rarity&gt;
    ///     &lt;traitDefNames&gt;
    ///         &lt;li&gt;QING_Trait1&lt;/li&gt;
    ///         &lt;li&gt;QING_Trait2:1&lt;/li&gt;  // 指定degree为1的特性
    ///     &lt;/traitDefNames&gt;
    /// &lt;/QING_Traits.TraitRaritySystem.TraitRarityListDef&gt;
    /// 
    /// 优先级：
    /// 1. 特性的 TraitRarityExtension（最高优先级）
    /// 2. TraitRarityListDef（列表定义）
    /// 
    /// 注意：
    /// - traitDefNames支持两种格式："TraitDefName" 或 "TraitDefName:degree"
    /// - 不指定degree时，该稀有度应用于特性的所有degree
    /// - 指定degree时，该稀有度仅应用于指定的degree
    /// </summary>
    public class TraitRarityListDef : Def
    {
        /// <summary>
        /// 此列表中所有特性的稀有度
        /// </summary>
        public RarityType rarity = RarityType.N;

        /// <summary>
        /// 特性定义名称列表
        /// 支持格式："TraitDefName" 或 "TraitDefName:degree"
        /// 例如："DrugDesire" 或 "DrugDesire:2"
        /// </summary>
        public List<string> traitDefNames = new List<string>();

        /// <summary>
        /// 是否应用稀有度的commonality（默认true）
        /// </summary>
        public bool applyCommonality = true;

        /// <summary>
        /// 是否应用稀有度的marketValueFactorOffset（默认true）
        /// </summary>
        public bool applyMarketValue = true;
    }
}
