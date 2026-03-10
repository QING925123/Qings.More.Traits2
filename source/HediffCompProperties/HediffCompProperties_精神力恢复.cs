using System;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    // 精神力恢复组件的属性定义
    public class CompProperties_QING_PsychicRegen : HediffCompProperties
    {
        public CompProperties_QING_PsychicRegen()
        {
            // 通过类型名称设置组件类，避免循环引用
            this.compClass = System.Type.GetType("QING_Traits.HediffComp_QING_PsychicRegen");
        }

        // 精神力恢复间隔（以帧为单位），默认60帧（1秒）
        public int regenIntervalTicks = 60;

        // 每次恢复的精神力百分比，默认1%（0.01）
        public float psyfocusGainPerInterval = 0.01f;

        // 是否只在精神力低于阈值时恢复，默认false（始终恢复）
        public bool onlyRegenBelowThreshold = false;

        // 精神力恢复阈值，当onlyRegenBelowThreshold为true时生效，默认0.5（50%）
        public float regenThreshold = 0.5f;
    }
}