using System.Collections.Generic;
using UnityEngine;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 事件计数器组件的属性定义
    /// 用于配置健康状态在达到指定次数后触发效果
    /// </summary>
    public class HediffCompProperties_QING_EventCounter : HediffCompProperties
    {
        public HediffCompProperties_QING_EventCounter()
        {
            this.compClass = typeof(HediffComp_QING_EventCounter);
        }

        /// <summary>
        /// 计数类型
        /// Damage = 受击次数
        /// Kill = 击杀次数
        /// Eat = 吃饭次数
        /// Sick = 生病次数
        /// </summary>
        public CounterType counterType = CounterType.Damage;

        /// <summary>
        /// 最大计数
        /// 达到此次数后触发效果
        /// </summary>
        public int maxCount = 5;

        /// <summary>
        /// 是否在计数时显示消息提示
        /// </summary>
        public bool showMessage = false;

        /// <summary>
        /// 计数归零时的消息文本（翻译key）
        /// </summary>
        public string removedMessageKey;

        /// <summary>
        /// 每次计数时的消息文本（翻译key）
        /// </summary>
        public string countMessageKey;

        /// <summary>
        /// 触发效果后是否移除健康状态
        /// true = 触发效果后移除（默认）
        /// false = 触发效果后重新计数
        /// </summary>
        public bool removeOnTrigger = true;

        /// <summary>
        /// 触发效果时给予的健康状态列表
        /// </summary>
        public List<DamageCounterHediffReward> hediffRewards = new List<DamageCounterHediffReward>();

        /// <summary>
        /// 触发效果时给予的特性列表
        /// </summary>
        public List<DamageCounterTraitReward> traitRewards = new List<DamageCounterTraitReward>();

        /// <summary>
        /// 触发效果时给予的物品列表
        /// </summary>
        public List<DamageCounterItemReward> itemRewards = new List<DamageCounterItemReward>();
    }

    /// <summary>
    /// 计数类型枚举
    /// </summary>
    public enum CounterType
    {
        /// <summary>
        /// 受击次数
        /// </summary>
        Damage,

        /// <summary>
        /// 击杀次数
        /// </summary>
        Kill,

        /// <summary>
        /// 吃饭次数
        /// </summary>
        Eat,

        /// <summary>
        /// 生病次数
        /// </summary>
        Sick
    }

    /// <summary>
    /// 健康状态奖励配置
    /// </summary>
    public class DamageCounterHediffReward
    {
        /// <summary>
        /// 要给予的健康状态定义
        /// </summary>
        public HediffDef hediffDef;

        /// <summary>
        /// 健康状态的严重度
        /// </summary>
        public float severity = 1.0f;

        /// <summary>
        /// 目标身体部位（可选）
        /// </summary>
        public BodyPartDef targetBodyPart;

        /// <summary>
        /// 健康状态持续时间（Tick）
        /// -1表示永久，0表示使用默认持续时间
        /// </summary>
        public int durationTicks = -1;

        /// <summary>
        /// 是否移除旧的同名健康状态
        /// </summary>
        public bool removeOldHediff = true;
    }

    /// <summary>
    /// 特性奖励配置
    /// </summary>
    public class DamageCounterTraitReward
    {
        /// <summary>
        /// 要给予的特性定义
        /// </summary>
        public TraitDef traitDef;

        /// <summary>
        /// 特性的等级（通常为0或1）
        /// </summary>
        public int degree = 0;
    }

    /// <summary>
    /// 物品奖励配置
    /// </summary>
    public class DamageCounterItemReward
    {
        /// <summary>
        /// 要给予的物品定义
        /// </summary>
        public ThingDef itemDef;

        /// <summary>
        /// 物品数量
        /// </summary>
        public int count = 1;

        /// <summary>
        /// 物品品质（可选）
        /// </summary>
        public QualityCategory? quality;

        /// <summary>
        /// 物品耐久度（可选）
        /// </summary>
        public int? hitPoints;
    }
}
