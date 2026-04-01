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

        /// <summary>
        /// 时间限制（游戏刻）
        /// </summary>
        public int timeLimitTicks = 0;

        /// <summary>
        /// 技能奖励列表
        /// </summary>
        public List<DamageCounterSkillReward> skillRewards = new List<DamageCounterSkillReward>();

        /// <summary>
        /// 基因奖励列表
        /// </summary>
        public List<DamageCounterGeneReward> geneRewards = new List<DamageCounterGeneReward>();

        /// <summary>
        /// 多层计数器配置
        /// </summary>
        public List<DamageCounterNextStage> nextStages = new List<DamageCounterNextStage>();

        /// <summary>
        /// 随机基因奖励列表
        /// </summary>
        public List<DamageCounterRandomGeneReward> randomGeneRewards = new List<DamageCounterRandomGeneReward>();

        /// <summary>
        /// 移除特性奖励列表
        /// </summary>
        public List<DamageCounterRemoveTraitReward> removeTraitRewards = new List<DamageCounterRemoveTraitReward>();

        /// <summary>
        /// 触发事件列表
        /// </summary>
        public List<DamageCounterTriggerEvent> triggerEvents = new List<DamageCounterTriggerEvent>();

        /// <summary>
        /// 触发天气列表
        /// </summary>
        public List<DamageCounterTriggerWeather> triggerWeathers = new List<DamageCounterTriggerWeather>();
    }

    /// <summary>
    /// 技能奖励配置
    /// </summary>
    public class DamageCounterSkillReward
    {
        /// <summary>
        /// 技能定义
        /// </summary>
        public SkillDef skillDef;

        /// <summary>
        /// 技能等级
        /// </summary>
        public int level = 1;

        /// <summary>
        /// 技能经验
        /// </summary>
        public int experience = 0;
    }

    /// <summary>
    /// 基因奖励配置
    /// </summary>
    public class DamageCounterGeneReward
    {
        /// <summary>
        /// 基因定义
        /// </summary>
        public GeneDef geneDef;
    }

    /// <summary>
    /// 多层计数器配置
    /// </summary>
    public class DamageCounterNextStage
    {
        /// <summary>
        /// 下一阶段健康状态
        /// </summary>
        public HediffDef nextHediffDef;

        /// <summary>
        /// 触发条件
        /// </summary>
        public int triggerCount = 1;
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
        Sick,

        /// <summary>
        /// 治疗次数
        /// </summary>
        Heal,

        /// <summary>
        /// 建造次数
        /// </summary>
        Build,

        /// <summary>
        /// 社交次数
        /// </summary>
        Social,

        /// <summary>
        /// 采集次数
        /// </summary>
        Harvest,

        /// <summary>
        /// 研究次数
        /// </summary>
        Research,

        /// <summary>
        /// 睡眠次数
        /// </summary>
        Sleep,

        /// <summary>
        /// 工作次数
        /// </summary>
        Work,

        /// <summary>
        /// 交易次数
        /// </summary>
        Trade,

        /// <summary>
        /// 制作次数
        /// </summary>
        Craft,

        /// <summary>
        /// 采矿次数
        /// </summary>
        Mine,

        /// <summary>
        /// 修理次数
        /// </summary>
        Repair,

        /// <summary>
        /// 烹饪次数
        /// </summary>
        Cook,

        /// <summary>
        /// 屠宰次数
        /// </summary>
        Butcher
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

    /// <summary>
    /// 随机基因奖励配置
    /// </summary>
    public class DamageCounterRandomGeneReward
    {
        /// <summary>
        /// 基因池列表
        /// </summary>
        public List<GeneDef> genePool = new List<GeneDef>();

        /// <summary>
        /// 是否从所有可用基因中随机选择（默认为false）
        /// 如果为true，则忽略genePool，从DefDatabase<GeneDef>.AllDefs中随机选择
        /// </summary>
        public bool randomFromAll = false;

        /// <summary>
        /// 随机选择数量（默认为1）
        /// </summary>.
        public int count = 1;
    }

    /// <summary>
    /// 移除特性奖励配置
    /// </summary>
    public class DamageCounterRemoveTraitReward
    {
        /// <summary>
        /// 要移除的特性定义
        /// </summary>
        public TraitDef traitDef;

        /// <summary>
        /// 特性的等级（通常为0或1）
        /// </summary>
        public int degree = 0;
    }

    /// <summary>
    /// 触发事件配置
    /// </summary>
    public class DamageCounterTriggerEvent
    {
        /// <summary>
        /// 事件定义
        /// </summary>
        public IncidentDef incidentDef;

        /// <summary>
        /// 事件参数（可选）
        /// </summary>
        public IncidentParms parms;
    }

    /// <summary>
    /// 触发天气配置
    /// </summary>
    public class DamageCounterTriggerWeather
    {
        /// <summary>
        /// 天气定义
        /// </summary>
        public WeatherDef weatherDef;

        /// <summary>
        /// 持续时间（游戏刻，默认为60000刻，约25游戏小时）
        /// </summary>
        public int durationTicks = 60000;
    }
}
