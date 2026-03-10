using Verse;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace QING_Traits
{
    // 殉爆状态的属性定义 - 改为英文类名
    public class HediffCompProperties_XunBao : HediffCompProperties
    {
        // 使用英文字段名
        public float ExplosionRadius = 4.5f;
        public int ExplosionDamage = 100;
        public SoundDef ExplosionSound;
        public float FireChance = 0.5f;

        public HediffCompProperties_XunBao()
        {
            this.compClass = typeof(HediffComp_XunBao);
        }
    }
}