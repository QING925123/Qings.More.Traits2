using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 自动修复装备组件属性
    /// </summary>
    public class HediffCompProperties_AutoRepair : HediffCompProperties
    {
        public HediffCompProperties_AutoRepair()
        {
            this.compClass = typeof(HediffComp_AutoRepair);
        }

        /// <summary>
        /// 是否修复武器
        /// </summary>
        public bool repairWeapons = true;

        /// <summary>
        /// 是否修复服装
        /// </summary>
        public bool repairApparel = true;

        /// <summary>
        /// 每天修复多少点耐久（百分比，0.01 = 1%）
        /// </summary>
        public float repairPerDay = 0.05f;
    }
}