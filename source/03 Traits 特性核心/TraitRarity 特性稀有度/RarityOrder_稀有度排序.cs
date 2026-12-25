#nullable enable

namespace QING_Traits.TraitRaritySystem
{
    /// <summary>特性显示排序共用的档位权重，独立于枚举的存储值和抽取概率。</summary>
    internal static class RarityOrder
    {
        /// <summary>越稀有权重越大。未定档和未知值使用调用方指定的回退权重。</summary>
        internal static int Rank(RarityType rarity, int fallback = 0) => rarity switch
        {
            RarityType.B => 1,
            RarityType.N => 2,
            RarityType.R => 3,
            RarityType.SR => 4,
            RarityType.SSR => 5,
            RarityType.UR => 6,
            _ => fallback
        };
    }
}
