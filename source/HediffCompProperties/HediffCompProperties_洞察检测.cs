using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 组件：洞察特性检测金属怪形感染
    /// 在左上角给予提示，每天每个感染者只能提示一次
    /// </summary>
    public class HediffCompProperties_InsightDetection : HediffCompProperties
    {
        public HediffCompProperties_InsightDetection()
        {
            this.compClass = typeof(HediffComp_InsightDetection);
        }
    }
}