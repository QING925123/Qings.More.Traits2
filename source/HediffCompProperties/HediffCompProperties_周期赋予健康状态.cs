using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 赋予健康状态组件的属性定义
    /// 用于配置周期性赋予健康状态的参数
    /// </summary>
    public class HediffCompProperties_QING_GiveHediff : HediffCompProperties
    {
        public HediffCompProperties_QING_GiveHediff()
        {
            this.compClass = typeof(HediffComp_QING_GiveHediff);
        }

        /// <summary>
        /// 健康状态赋予配置列表
        /// 每个配置定义了一个周期性赋予的健康状态
        /// </summary>
        public List<HediffGiveConfig> hediffGiveConfigs = new List<HediffGiveConfig>();
    }

    /// <summary>
    /// 单个健康状态赋予的配置
    /// </summary>
    public class HediffGiveConfig
    {
        /// <summary>
        /// 要赋予的健康状态定义
        /// </summary>
        public HediffDef hediffDef;

        /// <summary>
        /// 要触发的灵感定义（如果设置，则忽略hediffDef）
        /// </summary>
        public InspirationDef inspirationDef;

        /// <summary>
        /// 触发间隔（以Tick为单位，60 Tick = 1秒）
        /// </summary>
        public int intervalTicks = 600;

        /// <summary>
        /// 赋予的健康状态持续时间（Tick）
        /// -1表示永久，0表示使用默认持续时间
        /// </summary>
        public int durationTicks = -1;

        /// <summary>
        /// 赋予时的严重度
        /// </summary>
        public float severity = 1.0f;

        /// <summary>
        /// 触发灵感的概率（0-1之间）
        /// </summary>
        public float inspirationChance = 1.0f;

        /// <summary>
        /// 目标身体部位（可选）
        /// </summary>
        public BodyPartDef targetBodyPart;

        /// <summary>
        /// 是否在赋予前移除旧的同名健康状态
        /// </summary>
        public bool removeOldHediff = true;

        /// <summary>
        /// 赋予时是否显示消息提示
        /// </summary>
        public bool showMessage = false;

        /// <summary>
        /// 自定义消息文本（翻译key）
        /// </summary>
        public string messageKey;

        /// <summary>
        /// 直接显示的消息文本（自然语言，优先于messageKey）
        /// </summary>
        public string messageText;

        /// <summary>
        /// 权重（用于随机选择）
        /// 数值越大，被选中的概率越高
        /// </summary>
        public float weight = 1.0f;

        /// <summary>
        /// 是否启用随机选择
        /// 启用后，将与相同间隔时间的其他配置共享计时器，到期时根据权重随机选择一个触发
        /// </summary>
        public bool useRandomSelection = false;
    }
}
