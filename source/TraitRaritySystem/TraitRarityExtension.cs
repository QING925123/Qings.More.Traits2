using Verse;

namespace QING_Traits.TraitRaritySystem
{
    /// <summary>
    /// 特性稀有度扩展
    /// 作为DefModExtension挂载到TraitDef上，用于标记特性的稀有度
    /// 使用方式：
    /// <modExtensions>
    ///     <li Class="QING_Traits.TraitRaritySystem.TraitRarityExtension">
    ///         <rarity>B</rarity>
    ///     </li>
    /// </modExtensions>
    /// </summary>
    public class TraitRarityExtension : DefModExtension
    {
        /// <summary>
        /// 稀有度类型
        /// </summary>
        public RarityType rarity = RarityType.N;

        /// <summary>
        /// 是否应用稀有度的commonality（默认true）
        /// 设为false则保留特性XML中的原始值
        /// </summary>
        public bool applyCommonality = true;

        /// <summary>
        /// 是否应用稀有度的marketValueFactorOffset（默认true）
        /// 设为false则保留特性XML中的原始值
        /// </summary>
        public bool applyMarketValue = true;

        /// <summary>
        /// 获取对应的稀有度定义
        /// </summary>
        public TraitRarityDef GetRarityDef()
        {
            return TraitRarityDefCache.GetRarityDef(rarity);
        }

        /// <summary>
        /// 获取稀有度对应的颜色
        /// </summary>
        public UnityEngine.Color GetColor()
        {
            TraitRarityDef def = GetRarityDef();
            return def != null ? def.GetColor() : UnityEngine.Color.white;
        }

        /// <summary>
        /// 获取稀有度对应的颜色十六进制字符串
        /// </summary>
        public string GetColorHex()
        {
            TraitRarityDef def = GetRarityDef();
            return def != null ? def.GetColorHex() : "FFFFFF";
        }
    }
}
