using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 交叉火力网组件属性
    /// </summary>
    public class HediffCompProperties_CrossfireNetwork : HediffCompProperties
    {
        /// <summary>
        /// 铅火风暴特性名称
        /// </summary>
        public static readonly string LEAD_FIRESTORM_TRAIT = "QING_QHFB";

        /// <summary>
        /// 激活一级网络所需的人数
        /// </summary>
        public int minForStage1 = 3;

        /// <summary>
        /// 激活二级网络所需的人数
        /// </summary>
        public int minForStage2 = 6;

        /// <summary>
        /// 激活三级网络所需的人数
        /// </summary>
        public int minForStage3 = 9;

        /// <summary>
        /// 最大人数限制（用于计算百分比）
        /// </summary>
        public int maxForFull = 9;

        /// <summary>
        /// 检查间隔的游戏刻数（5000刻 ≈ 8.33游戏小时）
        /// </summary>
        public int checkIntervalTicks = 5000;

        public HediffCompProperties_CrossfireNetwork()
        {
            this.compClass = typeof(HediffComp_CrossfireNetwork);
        }
    }
}