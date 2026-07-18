using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 通用生产组件属性 - XML配置
    /// </summary>
    public class HediffCompProperties_Production : HediffCompProperties
    {
        // 生产类型（默认：物品）- 向后兼容
        public ProductionType productionType = ProductionType.Item;

        // 产物Def（生产物品时必填）- 向后兼容
        public ThingDef productDef;

        // 产物数量（默认5）- 向后兼容
        public int productCount = 5;

        // 荣誉点数（生产荣誉时必填）- 向后兼容
        public int honorPoints = 3;

        // 生产间隔天数（默认1天）- 向后兼容
        public float productionIntervalDays = 1f;

        // 生产条件（默认：玩家派系）- 向后兼容
        public ProductionCondition productionCondition = ProductionCondition.PlayerFactionOnly;

        // 是否显示生产消息（默认true）- 向后兼容
        public bool showProductionMessage = true;

        // 是否在工具提示中显示（默认true）- 向后兼容
        public bool showInTooltip = true;

        // 多配置支持
        public List<ProductionConfig> configs;

        // 生产模式：Fixed（固定生产所有配置）或 Random（随机选择一个配置生产）
        public ProductionMode productionMode = ProductionMode.Fixed;

        // 缓存的旧配置（用于向后兼容）
        private ProductionConfig cachedLegacyConfig;

        public HediffCompProperties_Production()
        {
            compClass = typeof(HediffComp_Production);
        }

        /// <summary>
        /// 获取旧配置的列表（向后兼容）
        /// </summary>
        public List<ProductionConfig> GetLegacyConfigList()
        {
            cachedLegacyConfig ??= new ProductionConfig
                {
                    productionType = productionType,
                    productDef = productDef,
                    productCount = productCount,
                    honorPoints = honorPoints,
                    productionIntervalDays = productionIntervalDays,
                    productionCondition = productionCondition,
                    showProductionMessage = showProductionMessage,
                    showInTooltip = showInTooltip
                };
            return [cachedLegacyConfig];
        }
    }

    /// <summary>
    /// 生产模式枚举
    /// </summary>
    public enum ProductionMode
    {
        /// <summary>固定生产所有配置</summary>
        Fixed,

        /// <summary>随机选择一个配置生产</summary>
        Random
    }

    /// <summary>
    /// 生产类型枚举
    /// </summary>
    public enum ProductionType
    {
        /// <summary>生产物品</summary>
        Item,

        /// <summary>授予荣誉</summary>
        Honor
    }

    /// <summary>
    /// 生产条件枚举
    /// </summary>
    public enum ProductionCondition
    {
        /// <summary>总是生产</summary>
        Always,

        /// <summary>仅殖民者</summary>
        ColonistOnly,

        /// <summary>仅玩家派系</summary>
        PlayerFactionOnly,

        /// <summary>非囚犯</summary>
        NotPrisoner
    }
}