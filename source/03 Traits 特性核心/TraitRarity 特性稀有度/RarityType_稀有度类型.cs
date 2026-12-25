namespace QING_Traits.TraitRaritySystem
{
    /// <summary>
    /// 特性稀有度枚举
    /// 定义特性的稀有度等级，用于颜色标签和概率配置
    /// </summary>
    public enum RarityType
    {
        /// <summary>
        /// 未设置 - 使用原始配置
        /// </summary>
        Unset,

        /// <summary>
        /// 劣等 - 灰色
        /// </summary>
        B,

        /// <summary>
        /// 普通 - 白色
        /// </summary>
        N,

        /// <summary>
        /// 稀有 - 蓝色
        /// </summary>
        R,

        /// <summary>
        /// 史诗 - 紫色
        /// </summary>
        SR,

        /// <summary>
        /// 传说 - 橙色
        /// </summary>
        SSR,

        /// <summary>
        /// 异常 - 红色
        /// </summary>
        UR
    }
}
