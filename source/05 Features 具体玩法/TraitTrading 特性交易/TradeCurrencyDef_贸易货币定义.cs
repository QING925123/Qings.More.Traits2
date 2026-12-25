using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 数据贸易通讯台 - 货币定义
    /// 通过XML配置贸易中使用的货币类型，可灵活增删货币种类
    /// order 决定货币在 QING_TradeEntryDef 中对应哪个 cost 字段：
    ///   order=0 → traitDataCost
    ///   order=1 → advancedDataCost
    /// </summary>
    public class QING_TradeCurrencyDef : Def
    {
        /// <summary>作为货币的物品Def</summary>
        public ThingDef thingDef;

        /// <summary>排序（0=第一货币, 1=第二货币），对应 TradeEntryDef 的 cost 字段</summary>
        public int order = 0;
    }
}
