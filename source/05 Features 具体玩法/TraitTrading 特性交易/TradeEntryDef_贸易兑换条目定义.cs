using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 数据贸易通讯台 - 兑换条目Def
    /// 通过XML配置每个兑换项：兑换什么物品、数量、消耗多少数据
    /// 标签页由 tab 字段决定：BasicResources / AdvancedMaterials / SpecialItems / TraitDataPacks
    /// </summary>
    public class QING_TradeEntryDef : Def
    {
        /// <summary> 兑换获得的物品 </summary>
        public ThingDef thingToReceive;

        /// <summary> 兑换获得的数量 </summary>
        public int receiveCount = 1;

        /// <summary> 消耗特性修饰数据的数量（0表示不消耗） </summary>
        public int traitDataCost = 0;

        /// <summary> 消耗高级数据记录的数量（0表示不消耗） </summary>
        public int advancedDataCost = 0;

        /// <summary> 所属标签页：BasicResources / AdvancedMaterials / SpecialItems / TraitDataPacks </summary>
        public string tab = "BasicResources";
    }
}
