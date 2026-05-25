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
        public List<DamageCounterHediffReward> hediffRewards = [];

        /// <summary>
        /// 触发效果时给予的特性列表
        /// </summary>
        public List<DamageCounterTraitReward> traitRewards = [];

        /// <summary>
        /// 触发效果时给予的物品列表
        /// </summary>
        public List<DamageCounterItemReward> itemRewards = [];

        /// <summary>
        /// 时间限制（游戏刻）
        /// </summary>
        public int timeLimitTicks = 0;

        /// <summary>
        /// 技能奖励列表
        /// </summary>
        public List<DamageCounterSkillReward> skillRewards = [];

        /// <summary>
        /// 基因奖励列表
        /// </summary>
        public List<DamageCounterGeneReward> geneRewards = [];

        /// <summary>
        /// 多层计数器配置
        /// </summary>
        public List<DamageCounterNextStage> nextStages = [];

        /// <summary>
        /// 随机基因奖励列表
        /// </summary>
        public List<DamageCounterRandomGeneReward> randomGeneRewards = [];

        /// <summary>
        /// 移除特性奖励列表
        /// </summary>
        public List<DamageCounterRemoveTraitReward> removeTraitRewards = [];

        /// <summary>
        /// 触发事件列表
        /// </summary>
        public List<DamageCounterTriggerEvent> triggerEvents = [];

        /// <summary>
        /// 触发天气列表
        /// </summary>
        public List<DamageCounterTriggerWeather> triggerWeathers = [];

        /// <summary>
        /// 武器升级奖励列表
        /// 达到计数阈值时升级Pawn手中的武器品质
        /// </summary>
        public List<DamageCounterWeaponUpgradeReward> weaponUpgradeRewards = [];

        #region 击杀目标过滤配置（仅对Kill类型生效）

        /// <summary>
        /// 目标类型独立开关（推荐使用）
        /// 通过独立的布尔值控制是否计算各类目标的击杀
        /// </summary>

        /// <summary>
        /// 是否计算人类的击杀（默认true）
        /// true = 击杀人类/殖民者/敌人等计入
        /// false = 不计算人类
        /// </summary>
        public bool countHumans = true;

        /// <summary>
        /// 是否计算所有动物的击杀（包括普通动物+机械动物）（默认false）
        /// true = 击杀牛、鸡、阿尔法兽、机械公牛、机械犀牛等所有动物都计入
        /// false = 不计算任何动物（与原版血淬锻造一致）
        /// 
        /// 注意：此选项同时影响普通动物和机械动物
        /// 如果需要排除特定动物种类，请使用黑名单(killTargetBlacklist)
        /// </summary>
        public bool countAnimals = false;

        /// <summary>
        /// 是否计算纯机械族的击杀（非动物的机械单位）（默认true）
        /// true = 击杀Scyther、Centipede等纯机械族计入
        /// false = 不计算纯机械族
        /// 
        /// 注意：此选项只影响非动物的机械单位
        /// 机械动物（如机械公牛）受countAnimals控制
        /// </summary>
        public bool countMechanoids = true;

        /// <summary>
        /// 高级过滤：击杀目标白名单（可选）
        /// 如果配置了，只有列表中的ThingDef会被计入击杀数
        /// 白名单优先级高于类型开关
        /// 
        /// 示例：
        /// &lt;killTargetWhitelist&gt;
        ///     &lt;li&gt;Human&lt;/li&gt;  <!-- 只计算人类 -->
        /// &lt;/killTargetWhitelist&gt;
        /// </summary>
        public List<ThingDef> killTargetWhitelist;

        /// <summary>
        /// 高级过滤：击杀目标黑名单（可选）
        /// 列表中的ThingDef不会被计入击杀数
        /// 黑名单优先级最高（绝对拦截）
        /// 
        /// 示例：
        /// &lt;killTargetBlacklist&gt;
        ///     &lt;li&gt;Cow&lt;/li&gt;  <!-- 排除牛 -->
        ///     &lt;li&gt;Chicken&lt;/li&gt;  <!-- 排除鸡 -->
        /// &lt;/killTargetBlacklist&gt;
        /// </summary>
        public List<ThingDef> killTargetBlacklist;

        #endregion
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
        public List<GeneDef> genePool = [];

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

    /// <summary>
    /// 武器升级奖励配置
    /// 用于在达到计数阈值时升级Pawn手中的武器品质
    /// 
    /// 设计理念：
    /// - 所有消息字段均为可选，提供灵活的自定义能力
    /// - 支持直接在XML中写入消息文本（推荐）
    /// - 如果不配置消息，将使用默认的通用消息
    /// - 支持为不同场景（血淬锻造、工匠之魂等）定制不同的提示文案
    /// </summary>
    public class DamageCounterWeaponUpgradeReward
    {
        /// <summary>
        /// 目标装备位置
        /// Primary = 主手武器
        /// Secondary = 副手武器
        /// </summary>
        public WeaponSlot targetSlot = WeaponSlot.Primary;

        /// <summary>
        /// 品质提升等级（默认+1）
        /// 例如：1 = 提升1个品质等级（普通→优良）
        /// </summary>
        public int qualityLevels = 1;

        /// <summary>
        /// 最大品质上限（可选，默认为Legendary）
        /// null = 使用QualityCategory.Legendary作为上限
        /// </summary>
        public QualityCategory? maxQuality;

        #region 自定义消息配置（可选，直接在XML中写文本）
        
        /// <summary>
        /// 武器升级成功时的自定义消息文本（直接写文本，支持参数替换）
        /// 可用参数：{PAWN}=Pawn名称, {WEAPON}=武器名称, {OLD_QUALITY}=旧品质, {NEW_QUALITY}=新品质, {SLOT}=槽位名称
        /// 如果为空，则使用默认消息："PAWN将SLOT武器WEAPON的品质从OLD_QUALITY提升至NEW_QUALITY"
        /// 
        /// 示例：
        /// &lt;successMessage&gt;{PAWN}的战刃饮饱了鲜血，武器进化了！&lt;/successMessage&gt;
        /// </summary>
        public string successMessage;

        /// <summary>
        /// 未装备武器时的自定义消息文本（直接写文本，支持参数替换）
        /// 可用参数：{PAWN}=Pawn名称, {SLOT}=槽位名称
        /// 如果为空，则使用默认消息："PAWN的SLOT没有装备武器"
        /// </summary>
        public string noWeaponMessage;

        /// <summary>
        /// 武器无法升级时的自定义消息文本（直接写文本）
        /// 可用参数：{0}=武器名称
        /// 如果为空，则使用默认消息："0无法提升品质"
        /// </summary>
        public string cannotImproveMessage;

        /// <summary>
        /// 武器已达最大品质时的自定义消息文本（直接写文本）
        /// 可用参数：{0}=武器名称, {1}=当前品质标签
        /// 如果为空，则使用默认消息："0已达到最高品质(1)"
        /// </summary>
        public string maxQualityMessage;

        #endregion
    }

    /// <summary>
    /// 武器槽位枚举
    /// </summary>
    public enum WeaponSlot
    {
        /// <summary>
        /// 主手武器
        /// </summary>
        Primary,

        /// <summary>
        /// 副手武器
        /// </summary>
        Secondary
    }
}
