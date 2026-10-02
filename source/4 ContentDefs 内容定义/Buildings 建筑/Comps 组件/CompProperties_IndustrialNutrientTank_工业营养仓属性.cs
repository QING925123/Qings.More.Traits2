using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 工业营养仓组件属性 - 定义配方和生产参数
    /// </summary>
    public class CompProperties_IndustrialNutrientTank : CompProperties
    {
        /// <summary>配方列表</summary>
        public List<NutrientTankRecipeDef> recipes;

        public CompProperties_IndustrialNutrientTank()
        {
            compClass = typeof(CompIndustrialNutrientTank);
        }
    }

    /// <summary>
    /// 工业营养仓配方定义 - 单个配方的输入输出配置
    /// </summary>
    public class NutrientTankRecipeDef
    {
        /// <summary>配方唯一标识</summary>
        public string defName;

        /// <summary>配方显示名称（翻译Key）</summary>
        public string labelKey;

        /// <summary>配方描述（翻译Key）</summary>
        public string descriptionKey;

        /// <summary>产出物品defName</summary>
        public string outputThing;

        /// <summary>产出数量</summary>
        public int outputCount = 1;

        /// <summary>生产时间（ticks）</summary>
        public int productionDuration = 600000;

        /// <summary>输入材料列表</summary>
        public List<IngredientRequirement> ingredients = [];
    }

    /// <summary>
    /// 输入材料需求 - 单种材料的数量要求
    /// </summary>
    public class IngredientRequirement
    {
        /// <summary>物品defName</summary>
        public string thingDef;

        /// <summary>需要数量</summary>
        public int count;
    }
}