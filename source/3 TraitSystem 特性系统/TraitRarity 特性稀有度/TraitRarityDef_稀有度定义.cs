using UnityEngine;
using Verse;

namespace QING_Traits.TraitRaritySystem
{
    /// <summary>
    /// 特性稀有度定义
    /// 可通过XML配置各稀有度的颜色、出现概率、市场价值等属性
    /// </summary>
    public class TraitRarityDef : Def
    {
        /// <summary>
        /// 稀有度类型枚举值
        /// </summary>
        public RarityType rarityType;

        /// <summary>
        /// 显示颜色（RGB格式）
        /// </summary>
        public Color color = Color.white;

        /// <summary>
        /// 颜色十六进制字符串（如"#8B8989"）
        /// 用于XML配置，优先于color字段
        /// </summary>
        public string colorHex;

        /// <summary>
        /// 默认出现概率
        /// </summary>
        public float commonality = 1f;

        /// <summary>
        /// 默认市场价值偏移
        /// </summary>
        public float marketValueFactorOffset = 0f;

        /// <summary>
        /// 稀有度显示名称（用于UI显示）
        /// 使用new关键字隐藏基类Def的label字段
        /// </summary>
        public new string label;

        /// <summary>
        /// 稀有度描述
        /// 使用new关键字隐藏基类Def的description字段
        /// </summary>
        public new string description;

        /// <summary>
        /// 获取实际使用的颜色
        /// 优先使用colorHex解析的颜色，否则使用color字段
        /// </summary>
        public Color GetColor()
        {
            // 如果配置了十六进制颜色字符串，尝试解析
            if (!string.IsNullOrEmpty(colorHex))
            {
                // 移除#前缀（如果有）
                string hex = colorHex.StartsWith("#") ? colorHex.Substring(1) : colorHex;

                // 尝试解析颜色
                if (ColorUtility.TryParseHtmlString("#" + hex, out Color parsedColor))
                {
                    return parsedColor;
                }
            }

            // 返回直接配置的颜色
            return color;
        }

        /// <summary>
        /// 获取颜色的十六进制字符串（不含#前缀）
        /// </summary>
        public string GetColorHex()
        {
            Color c = GetColor();
            return ColorUtility.ToHtmlStringRGB(c);
        }

        /// <summary>
        /// 解析后处理
        /// </summary>
        public override void PostLoad()
        {
            base.PostLoad();

            // 如果没有配置label，使用defName作为默认值
            if (string.IsNullOrEmpty(label))
            {
                label = defName;
            }
        }
    }
}
