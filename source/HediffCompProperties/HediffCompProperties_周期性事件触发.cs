using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 周期性事件触发组件的属性定义
    /// 用于配置周期性触发各种事件的参数
    /// 支持三种条件类型：天气(Weather)、游戏条件(GameCondition)、事件(Incident)
    /// </summary>
    public class HediffCompProperties_QING_PeriodicEvent : HediffCompProperties
    {
        public HediffCompProperties_QING_PeriodicEvent()
        {
            this.compClass = typeof(HediffComp_QING_PeriodicEvent);
        }

        /// <summary>
        /// 事件触发配置列表
        /// 每个配置定义了一个周期性触发的事件
        /// </summary>
        public List<PeriodicEventConfig> eventConfigs = new List<PeriodicEventConfig>();
    }

    /// <summary>
    /// 单个事件触发的配置
    /// </summary>
    public class PeriodicEventConfig
    {
        /// <summary>
        /// 事件类型
        /// </summary>
        public PeriodicEventType eventType = PeriodicEventType.GenerateQuest;

        /// <summary>
        /// 触发间隔（以Tick为单位，60 Tick = 1秒）
        /// </summary>
        public int intervalTicks = 60000; // 默认1天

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

        // ========== 事件相关配置 ==========
        
        /// <summary>
        /// 要触发的特定事件定义（IncidentDef）
        /// 如果设置，将尝试执行此特定事件而不是随机任务
        /// </summary>
        public IncidentDef incidentDef;

        /// <summary>
        /// 事件触发点数
        /// </summary>
        public float incidentPoints = 1000f;

        /// <summary>
        /// 是否生成随机任务（当incidentDef未设置时使用）
        /// </summary>
        public bool generateRandomQuest = false;

        /// <summary>
        /// 随机任务点数
        /// </summary>
        public float questPoints = 1000f;

        // ========== 消息相关配置 ==========
        
        /// <summary>
        /// 状态面板显示的文本
        /// 直接在XML中配置的文本，用于状态面板显示
        /// 例如："你的桀骜不驯引来了袭击："
        /// </summary>
        public string displayText;

        /// <summary>
        /// 事件触发时是否显示消息
        /// </summary>
        public bool showMessage = false;

        /// <summary>
        /// 事件触发时显示的消息文本
        /// 可以是直接的文本，也可以是翻译键
        /// 支持 {PAWN} 占位符
        /// </summary>
        public string messageText;

        /// <summary>
        /// 消息类型
        /// </summary>
        public MessageTypeDef messageType = null; // null表示使用默认的NeutralEvent

        // ========== 触发条件配置 ==========
        
        /// <summary>
        /// 要求的天气条件
        /// 如果设置，只有当前天气匹配时才会触发
        /// </summary>
        public WeatherDef requiredWeather;

        /// <summary>
        /// 要求的游戏条件列表
        /// 如果设置，只有所有指定的游戏条件都激活时才会触发
        /// </summary>
        public List<GameConditionDef> requiredGameConditions = new List<GameConditionDef>();

        /// <summary>
        /// 是否要求在室外
        /// </summary>
        public bool requireOutdoor = false;

        /// <summary>
        /// 是否要求在室内
        /// </summary>
        public bool requireIndoor = false;

        /// <summary>
        /// 是否要求在白天
        /// </summary>
        public bool requireDaytime = false;

        /// <summary>
        /// 是否要求在夜晚
        /// </summary>
        public bool requireNighttime = false;
    }

    /// <summary>
    /// 周期性事件类型
    /// </summary>
    public enum PeriodicEventType
    {
        /// <summary>
        /// 生成任务或触发事件
        /// </summary>
        GenerateQuest,
        
        /// <summary>
        /// 触发特定事件（Incident）
        /// </summary>
        TriggerIncident,
        
        /// <summary>
        /// 发送消息
        /// </summary>
        SendMessage
    }
}
