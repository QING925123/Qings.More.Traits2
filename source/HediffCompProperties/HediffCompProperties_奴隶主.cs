using RimWorld;
using Verse;
using UnityEngine;

namespace QING_Traits
{
    /// <summary>
    /// 奴隶主宰者组件属性
    /// </summary>
    public class HediffCompProperties_SlaveMasterDominance : HediffCompProperties
    {
        /// <summary>
        /// 检查间隔的游戏刻数（5000刻 ≈ 8.33游戏小时）
        /// </summary>
        public int checkIntervalTicks = 5000;

        /// <summary>
        /// 每个阶段提供的加成百分比
        /// </summary>
        public float bonusPerStage = 0.15f; // 15%

        /// <summary>
        /// 最大等级
        /// </summary>
        public int maxStage = 5;

        public HediffCompProperties_SlaveMasterDominance()
        {
            this.compClass = typeof(HediffComp_SlaveMasterDominance);
        }
    }
}