using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 机械师网络羁绊组件属性
    /// </summary>
    public class HediffCompProperties_MechanistNetworkResonance : HediffCompProperties
    {
        /// <summary>
        /// 机械师网络特性列表
        /// </summary>
        public static readonly string[] MECHANIST_NETWORK_TRAITS =
        [
            "QING_CDYS", // 巢都意识
            "QING_FKHX", // 分控核心
            "QING_CZHX", // 超载核心
            "QING_YSXY", // 要塞协议
            "QING_WWTX"  // 物我同心
        ];

        /// <summary>
        /// 检查间隔的游戏刻数（5000刻 ≈ 8.33游戏小时）
        /// </summary>
        public int checkIntervalTicks = 5000;

        public HediffCompProperties_MechanistNetworkResonance()
        {
            this.compClass = typeof(HediffComp_MechanistNetworkResonance);
        }
    }
}