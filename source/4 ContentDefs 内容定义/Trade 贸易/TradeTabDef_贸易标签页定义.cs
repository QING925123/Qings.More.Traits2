using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 数据贸易通讯台 - 标签页定义
    /// 通过XML配置贸易窗口中的标签页名称和内部标识
    /// QING_TradeEntryDef.tab 字段与此 Def 的 tabKey 匹配即可归入该标签页
    /// </summary>
    public class QING_TradeTabDef : Def
    {
        /// <summary>内部引用标识，QING_TradeEntryDef.tab 字段匹配此值</summary>
        public string tabKey;
    }
}
