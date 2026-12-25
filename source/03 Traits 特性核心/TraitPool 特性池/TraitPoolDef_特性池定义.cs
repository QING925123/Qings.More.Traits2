using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.TraitPool
{
    /// <summary>
    /// 特性池定义
    ///
    /// 一个池 = 若干筛选器的组合。筛选器只回答「某个 (特性, 等级) 算不算在这个池里」，
    /// 与具体角色无关，所以结果可以全局缓存；角色相关的适配闸门由 TraitPoolPawnFit 负责。
    ///
    /// 三组筛选器的语义：
    ///   allOf  —— 必须全部满足（AND）
    ///   anyOf  —— 至少满足一个（OR）；为空时视为「不限制」
    ///   noneOf —— 必须全部不满足（NOT-AND，等价于对整体取反）
    ///
    /// 三组都为空 → 无限制池（全部特性都算命中）。
    ///
    /// 使用方式：
    /// &lt;QING_Traits.TraitPool.QING_PoolDef&gt;
    ///     &lt;defName&gt;QING_Pool_QINGOnly&lt;/defName&gt;
    ///     &lt;label&gt;仅 QING 特性&lt;/label&gt;
    ///     &lt;allOf&gt;
    ///         &lt;li Class="QING_Traits.TraitPool.TraitPoolFilter_Prefix"&gt;
    ///             &lt;prefixes&gt;&lt;li&gt;QING_&lt;/li&gt;&lt;/prefixes&gt;
    ///         &lt;/li&gt;
    ///     &lt;/allOf&gt;
    /// &lt;/QING_Traits.TraitPool.QING_PoolDef&gt;
    /// </summary>
    public class QING_PoolDef : Def
    {
        /// <summary>
        /// 全部满足（AND）。为空表示这一组不施加限制。
        /// </summary>
        public List<TraitPoolFilter> allOf = [];

        /// <summary>
        /// 至少满足一个（OR）。为空表示这一组不施加限制。
        /// 注意：非空时，任何一个都不满足即判为不在池内。
        /// </summary>
        public List<TraitPoolFilter> anyOf = [];

        /// <summary>
        /// 必须全部不满足（NOT-AND）。为空表示这一组不施加限制。
        /// </summary>
        public List<TraitPoolFilter> noneOf = [];

        /// <summary>
        /// 标签快捷方式：等价于往 allOf 里追加一个「必须带齐这些标签」的 TraitPoolFilter_Tag。
        /// 写在这里比嵌套一层筛选器可读性好得多。
        /// </summary>
        public List<string> tags = [];

        /// <summary>
        /// 是否按等级（degree）把特性拆成多个独立候选。
        /// 默认 true —— 同名特性的不同等级在抽取时是不同个体。
        /// 设为 false 时按「特性」去重，抽中后再决定等级（预留给未来的「按特性抽、等级随机」模式）。
        /// </summary>
        public bool allowDegreeSplit = true;

        // 池的简短说明直接用基类 Def.description，不要另起同名字段（会隐藏基类字段并产生 CS0108 警告）。

        /// <summary>
        /// 是否允许在设置界面里被玩家手动关闭。
        /// 内置的 QING_Pool_All 关掉会让所有抽取系统直接空池，所以它应当设为 false。
        /// </summary>
        public bool userToggleable = true;

        /// <summary>
        /// 是否出现在「特性列表」页的池筛选下拉里。
        /// </summary>
        /// <remarks>
        /// 默认 true。但内部口径的池不该暴露给玩家看：
        ///   QING_Pool_All / QING_Pool_QING / QING_Pool_QINGEnabled / QING_Pool_Vanilla
        ///     这几个的语义可以用「来源」筛选（Core / 本 Mod / 其它 Mod）等价表达，
        ///     重复列出只会让玩家困惑；
        ///   QING_Pool_DeathLoopTrait
        ///     是死境循环专用的内部黑名单池，玩家没有任何理由按它筛。
        /// 所以这几个在 XML 里设成 false。
        ///
        /// 标签池（QING_Pool_Tag:xxx 这种虚拟池）不受本字段控制，
        /// 由 TraitPoolRegistry.GetFilterablePoolKeys() 统一追加 —— 因为标签池数量随玩家自定义标签变化，
        /// 没有对应的 Def 可以写这个开关。
        /// </remarks>
        public bool showInTraitFilter = true;
    }
}
