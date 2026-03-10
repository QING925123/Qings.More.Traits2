using RimWorld;
using Verse;
using System.Collections.Generic;
using UnityEngine;

namespace QING_Traits
{
    /// <summary>
    /// 匠师同盟组件属性
    /// </summary>
    public class HediffCompProperties_CraftsmanAlliance : HediffCompProperties
    {
        /// <summary>
        /// 需要检查的匠师特性列表
        /// </summary>
        public List<string> craftsmanTraits =
        [
            "QING_YJZS",  // 营建之术
            "QING_CSCJ",  // 粗手粗脚
            "QING_DQRZ",  // 大巧若拙
            "QING_CYFS",  // 潮涌范式
            "QING_JYFS"   // 集约范式
        ];

        /// <summary>
        /// 检查间隔的游戏刻数（5000刻 ≈ 8.33游戏小时）
        /// </summary>
        public int checkIntervalTicks = 5000;

        public HediffCompProperties_CraftsmanAlliance()
        {
            this.compClass = typeof(HediffComp_CraftsmanAlliance);
        }
    }
}