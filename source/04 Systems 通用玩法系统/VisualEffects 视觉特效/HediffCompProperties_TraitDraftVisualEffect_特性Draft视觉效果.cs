using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性征召视觉效果组件属性类
    /// 用于配置特性在征召状态下的视觉效果（范围圈、连接线等）
    /// </summary>
    public class HediffCompProperties_TraitDraftVisualEffect : HediffCompProperties
    {
        public HediffCompProperties_TraitDraftVisualEffect()
        {
            this.compClass = typeof(HediffComp_TraitDraftVisualEffect);
        }

        /// <summary>
        /// 效果半径（格），0=不显示范围圈
        /// </summary>
        public float effectRadius = 0f;

        /// <summary>
        /// 是否影响盟友（用于决定是否绘制连接线）
        /// </summary>
        public bool affectAllies = false;

        /// <summary>
        /// 是否影响敌人
        /// </summary>
        public bool affectEnemies = false;

        /// <summary>
        /// 是否影响所有人
        /// </summary>
        public bool affectEveryone = false;

        /// <summary>
        /// 是否影响动物
        /// </summary>
        public bool affectAnimals = false;

        /// <summary>
        /// 范围圈颜色
        /// </summary>
        public Color radiusColor = new(0.5f, 0.8f, 1f, 0.3f);

        /// <summary>
        /// 连接线颜色
        /// </summary>
        public Color connectionLineColor = new(0.95f, 0.55f, 0.65f, 0.6f);

        /// <summary>
        /// 连接线宽度
        /// </summary>
        public float connectionLineWidth = 0.3f;

        /// <summary>
        /// 是否仅在征召时显示效果
        /// </summary>
        public bool onlyWhenDrafted = true;

        /// <summary>
        /// 是否绘制连接线（仅在effectRadius > 0时生效）
        /// </summary>
        public bool drawConnectionLines = true;
    }
}
