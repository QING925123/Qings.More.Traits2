using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace QING_Traits
{
    /// <summary>
    /// 晶化护盾效果组件属性
    /// </summary>
    public class HediffCompProperties_CrystalShield : HediffCompProperties
    {
        /// <summary>
        /// 晶化值最大值
        /// </summary>
        public float crystalEnergyMax = 100f;

        public HediffCompProperties_CrystalShield()
        {
            this.compClass = typeof(HediffComp_CrystalShield);
        }
    }
}