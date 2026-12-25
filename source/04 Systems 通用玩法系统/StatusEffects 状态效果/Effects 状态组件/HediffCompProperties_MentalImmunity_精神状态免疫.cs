using System.Collections.Generic;
using UnityEngine;
using Verse;
using Verse.AI;

namespace QING_Traits
{
    // ====================================================================
    //  精神状态免疫模式枚举
    //  用途：定义免疫系统的两种工作模式
    // ====================================================================

    /// <summary>
    /// 精神状态免疫工作模式
    /// All - 免疫全部精神状态
    /// Blacklist - 仅免疫名单中的精神状态
    /// </summary>
    public enum QING_MentalImmunityMode
    {
        /// <summary>默认模式：免疫全部精神状态</summary>
        All,
        /// <summary>黑名单模式：仅对名单内的状态免疫</summary>
        Blacklist
    }

    // ====================================================================
    //  精神状态免疫组件属性
    //  用途：XML配置 → C#代码的桥梁，声明式配置免疫规则
    //  复用方式：任何HediffDef的comps中添加此comp即可赋予精神状态免疫能力
    // ====================================================================

    /// <summary>
    /// 精神状态免疫Hediff组件属性
    /// 挂载在Hediff上后，该Hediff存在期间Pawn将获得对应的精神状态免疫效果
    /// 支持两种模式：全部免疫 / 黑名单(仅列出的)
    /// </summary>
    public class HediffCompProperties_MentalImmunity : HediffCompProperties
    {
        /// <summary>
        /// 构造函数：绑定对应的组件实现类
        /// </summary>
        public HediffCompProperties_MentalImmunity()
        {
            this.compClass = typeof(HediffComp_MentalImmunity);
        }

        // ----------------------------------------------------------------
        //  模式配置
        // ----------------------------------------------------------------

        /// <summary>免疫工作模式，默认为All（免疫全部）</summary>
        public QING_MentalImmunityMode immunityMode = QING_MentalImmunityMode.All;

        // ----------------------------------------------------------------
        //  精神状态列表配置
        // ----------------------------------------------------------------

        /// <summary>
        /// 精神状态列表：
        /// Blacklist模式 → 仅免疫列表中的状态
        /// All模式下此字段无效
        /// </summary>
        public List<MentalStateDef> mentalStates;

        // ----------------------------------------------------------------
        //  内部缓存（HashSet用于O(1)查找）
        // ----------------------------------------------------------------

        /// <summary>精神状态列表的HashSet缓存，延迟初始化</summary>
        private HashSet<MentalStateDef> _mentalStatesSet;

        /// <summary>
        /// 获取精神状态的HashSet缓存
        /// 首次访问时从List构建，后续直接返回缓存
        /// </summary>
        public HashSet<MentalStateDef> MentalStatesSet
        {
            get
            {
                // 延迟初始化：仅在首次访问且原始列表非空时构建
                if (this._mentalStatesSet == null && this.mentalStates != null)
                {
                    this._mentalStatesSet = [];
                    foreach (MentalStateDef stateDef in this.mentalStates)
                    {
                        // 防御性检查：跳过null条目
                        if (stateDef != null)
                        {
                            this._mentalStatesSet.Add(stateDef);
                        }
                    }
                }
                return this._mentalStatesSet ?? [];
            }
        }

        // ----------------------------------------------------------------
        //  特效与显示配置
        // ----------------------------------------------------------------

        /// <summary>是否显示免疫飘字特效，默认开启</summary>
        public bool showImmunityMote = true;

        /// <summary>飘字颜色（RGB归一化），默认绿色</summary>
        public Color moteColor = new(0.2f, 1.0f, 0.3f);

        /// <summary>飘字持续时间（秒），默认3.5秒</summary>
        public float moteDuration = 3.5f;
    }
}
