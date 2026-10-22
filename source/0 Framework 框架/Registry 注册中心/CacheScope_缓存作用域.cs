namespace QING_Traits.CacheSystem
{
    /// <summary>
    /// 缓存作用域
    ///
    /// 含义：描述「这份缓存的数据来源是什么」。
    /// 用途：让 CacheRegistry 能按作用域精确清除，而不是只有「全清」一种粒度。
    ///
    /// 为什么需要它：
    /// 现在所有缓存只能整批清空。设置变更、Def 重载这类场景其实只影响其中一小部分缓存，
    /// 全清会连带丢掉大量能继续复用的结果（例如全局羁绊扫描很贵），
    /// 因此之前只能在 ModSettings 里手工写 TraitColorCache.UpdateCache(true) 这种特例。
    /// </summary>
    public enum CacheScope
    {
        /// <summary>
        /// 由 Def 数据派生
        /// 数据只取决于 Def（特性定义、颜色配置、文本规则等），与具体存档无关。
        /// 清除时机：Def 重新加载、模组列表变化。
        ///
        /// 【已知取舍，I3】当前全工程没有任何 ClearByScope(CacheScope.DefDerived) 的调用点，
        /// 这是**有意为之**而不是缺口：RimWorld 的 Def XML 改动必须重启进程才生效，
        /// 而进程重启会让所有静态字段自然归零 —— DefDerived 缓存本就不需要运行时清除入口。
        /// 保留该枚举值是为了语义完整；将来若真出现「运行期可重载 Def」的场景，入口即在此。
        /// </summary>
        DefDerived = 0,

        /// <summary>
        /// 由运行环境 / 模组设置派生
        /// 例如「已加载了哪些模组」的检测结果：运行时固定，但更换模组列表或改设置后需要重建。
        /// 清除时机：玩家修改模组设置、模组列表变化。
        /// </summary>
        Settings = 1,

        /// <summary>
        /// 游戏状态衍生数据
        /// 依赖地图、殖民地、角色等运行时对象。
        /// 清除时机：读档、开新档、地图卸载 —— 必须清除，否则会造成跨存档数据污染。
        /// </summary>
        GameState = 2,

        /// <summary>
        /// 瞬态数据
        /// 生命周期极短，随时丢弃都不影响正确性（例如只在一个 tick 内有效的中间结果）。
        /// </summary>
        Transient = 3
    }
}
