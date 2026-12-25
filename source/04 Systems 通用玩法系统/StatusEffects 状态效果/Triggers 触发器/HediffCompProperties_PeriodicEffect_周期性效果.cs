using System.Collections.Generic;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 周期性效果组件属性
    /// 统一整合三个旧组件：周期事件触发 / 周期赋予健康状态 / 通用生产。
    /// 所有周期性可触发的效果统一走通用奖励系统（TraitRewardConfig + QING_TraitRewardExecutor），
    /// 支持多模式配置：独立计时 + 随机选择组（按权重随机）。
    /// </summary>
    public class HediffCompProperties_QING_PeriodicEffect : HediffCompProperties
    {
        public HediffCompProperties_QING_PeriodicEffect()
        {
            compClass = typeof(HediffComp_QING_PeriodicEffect);
        }

        /// <summary>
        /// 效果配置列表（多模式：独立计时 / 随机选择组）
        /// </summary>
        public List<PeriodicEffectConfig> effectConfigs = [];
    }

    /// <summary>
    /// 单个周期性效果的配置
    /// </summary>
    public class PeriodicEffectConfig
    {
        // ===== 计时基础 =====

        /// <summary>
        /// 触发间隔（以Tick为单位，60 Tick = 1秒，默认 60000 = 1游戏天）
        /// </summary>
        public int intervalTicks = 60000;

        /// <summary>
        /// 是否启用随机选择模式
        /// 启用后，将与相同间隔时间的其他配置共享计时器，到期时根据权重随机选择一个触发
        /// </summary>
        public bool useRandomSelection = false;

        /// <summary>
        /// 随机选择时的权重，数值越大被选中的概率越高
        /// </summary>
        public float weight = 1.0f;

        // ===== 通用奖励（核心：接入 QING_TraitRewardExecutor）=====

        /// <summary>
        /// 触发时执行的通用奖励列表
        /// 支持 Hediff / Mood / SpawnItem / Incident / Inspiration / Honor 等全部奖励类型
        /// </summary>
        public List<TraitRewardConfig> rewards = [];

        // ===== 环境触发条件（来自周期事件触发组件）=====

        /// <summary>
        /// 要求的天气条件，仅当前天气匹配时触发
        /// </summary>
        public WeatherDef requiredWeather;

        /// <summary>
        /// 要求的游戏条件列表，仅所有指定条件都激活时触发
        /// </summary>
        public List<GameConditionDef> requiredGameConditions = [];

        /// <summary>
        /// 是否要求在室外
        /// </summary>
        public bool requireOutdoor = false;

        /// <summary>
        /// 是否要求在室内
        /// </summary>
        public bool requireIndoor = false;

        /// <summary>
        /// 是否要求在白天（6:00 ~ 18:00）
        /// </summary>
        public bool requireDaytime = false;

        /// <summary>
        /// 是否要求在夜晚
        /// </summary>
        public bool requireNighttime = false;

        /// <summary>
        /// 是否要求站在水地形上（需要 Pawn 已生成且在地图内）
        /// 与 requireDryTerrain 同时配置时二者互斥，永远不会触发
        /// </summary>
        public bool requireWaterTerrain = false;

        /// <summary>
        /// 是否要求站在干燥地形上（非水地形）
        /// </summary>
        public bool requireDryTerrain = false;

        /// <summary>
        /// 水域深度过滤条件（仅 requireWaterTerrain = true 时生效）
        ///   - AnyWater   ：任意水域
        ///   - ShallowOnly：仅浅水
        ///   - DeepOnly   ：仅深水
        /// </summary>
        public WaterDepthFilter waterDepthFilter = WaterDepthFilter.AnyWater;

        // ===== 身份触发条件（来自通用生产组件）=====

        /// <summary>
        /// Pawn身份条件要求，默认 Always 总是触发
        /// </summary>
        public PawnConditionRequirement pawnCondition = PawnConditionRequirement.Always;

        // ===== 消息通知 =====

        /// <summary>
        /// 触发时是否显示消息
        /// </summary>
        public bool showMessage = false;

        /// <summary>
        /// 触发时显示的消息原文（支持 {PAWN} 占位符，与 messageKey 二选一，此字段优先）
        /// </summary>
        public string messageText;

        /// <summary>
        /// 触发时显示的消息翻译key（支持 {PAWN} 命名参数）
        /// </summary>
        public string messageKey;

        /// <summary>
        /// 消息类型，null 表示使用默认 NeutralEvent
        /// </summary>
        public MessageTypeDef messageType;

        // ===== 提前预警 =====

        /// <summary>
        /// 提前预警时间（tick）。大于 0 时，剩余时间降到该值会发送一次预警消息；0 表示不预警。
        /// 例：intervalTicks = 480000（8 游戏天）+ warningLeadTicks = 60000（1 游戏天）→ 触发前 1 天发出提示。
        /// 每轮计时只预警一次，触发后自动复位，进入下一轮。
        /// </summary>
        public int warningLeadTicks = 0;

        /// <summary>
        /// 预警消息翻译key（支持 {0} 占位符，填入剩余时间）
        /// </summary>
        public string warningKey;

        /// <summary>
        /// 预警消息原文（支持 {PAWN} / {0} 占位符；与 warningKey 二选一，此字段优先）
        /// </summary>
        public string warningText;

        /// <summary>
        /// 预警消息类型，null 表示使用 ThreatBig（原版红色警报样式）
        /// </summary>
        public MessageTypeDef warningType;

        // ===== 面板显示 =====

        /// <summary>
        /// 状态面板显示的文本（当 rewards 为空或无需摘要时使用）
        /// </summary>
        public string displayText;
    }

    /// <summary>
    /// Pawn身份条件要求（整合自通用生产组件的 ProductionCondition）
    /// </summary>
    public enum PawnConditionRequirement
    {
        /// <summary>总是触发</summary>
        Always,

        /// <summary>仅殖民者</summary>
        ColonistOnly,

        /// <summary>仅玩家派系</summary>
        PlayerFactionOnly,

        /// <summary>非囚犯</summary>
        NotPrisoner
    }
}
