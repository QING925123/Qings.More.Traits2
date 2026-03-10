using RimWorld;
using Verse;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace QING_Traits
{
    /// <summary>
    /// 帝国通缉犯共鸣组件属性
    /// </summary>
    public class HediffCompProperties_EmpireFugitiveResonance : HediffCompProperties
    {
        /// <summary>
        /// 需要检查的帝国通缉犯特性列表
        /// </summary>
        public List<string> fugitiveTraits =  // 进一步简化 IDE0028
        [
            "QING_DGTJF_JS",  // 帝国通缉犯（匠师）
            "QING_DGTJF_QS",  // 帝国通缉犯（骑士）
            "QING_DGTJF_JY",  // 帝国通缉犯（军医）
            "QING_DGTJF_NC",  // 帝国通缉犯（弄臣）
            "QING_DGTJF_NM"   // 帝国通缉犯（农民）
        ];

        /// <summary>
        /// 检查间隔的游戏刻数（5000刻 ≈ 8.33游戏小时）
        /// </summary>
        public int checkIntervalTicks = 5000;

        public HediffCompProperties_EmpireFugitiveResonance()
        {
            compClass = typeof(HediffComp_EmpireFugitiveResonance);
        }
    }
}