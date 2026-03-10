using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 简化医疗组件属性类 - 用于配置自动治疗功能
    /// </summary>
    public class HediffCompProperties_QING_SimpleHealing : HediffCompProperties
    {
        /// <summary>
        /// 是否治疗伤口
        /// </summary>
        public bool healWounds = true;

        /// <summary>
        /// 治疗伤口的时间间隔（tick）
        /// </summary>
        public int healWoundsInterval = 60;

        /// <summary>
        /// 每次治疗伤口的严重程度减少值（基础值）
        /// </summary>
        public float healWoundsAmount = 0.1f;

        /// <summary>
        /// 是否按顺序治疗伤口（true=每次只治疗一个伤口，false=同时治疗所有伤口）
        /// </summary>
        public bool healWoundsSequential = false;

        /// <summary>
        /// 伤口黑名单（不治疗的伤口类型）
        /// </summary>
        public List<HediffDef> woundBlacklist = [];

        /// <summary>
        /// 是否处理伤口护理
        /// </summary>
        public bool tendWounds = false;

        /// <summary>
        /// 伤口护理的质量
        /// </summary>
        public float tendQuality = 1.0f;

        /// <summary>
        /// 是否重新生长缺失的身体部位
        /// </summary>
        public bool regrowParts = false;

        /// <summary>
        /// 重新生长身体部位的时间间隔（tick）
        /// </summary>
        public int regrowPartsInterval = 300;

        /// <summary>
        /// 健康检查的时间间隔（tick）
        /// </summary>
        public int healthCheckInterval = 250;

        /// <summary>
        /// 最小严重程度阈值（只有超过此阈值的状态才会被治疗）
        /// </summary>
        public float minSeverityThreshold = 0.1f;

        public HediffCompProperties_QING_SimpleHealing()
        {
            this.compClass = typeof(HediffComp_QING_SimpleHealing);
        }
    }
}