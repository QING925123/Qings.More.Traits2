using System.Collections.Generic;

namespace QING_Traits
{
    /// <summary>
    /// 动态触发器条件逻辑类型
    /// 控制多个条件检测器之间的逻辑关系
    /// </summary>
    public enum QING_ConditionLogic
    {
        /// <summary>
        /// AND逻辑：所有条件都必须满足（默认）
        /// </summary>
        And,

        /// <summary>
        /// OR逻辑：满足任一条件即可
        /// </summary>
        Or
    }

    /// <summary>
    /// 动态触发器的条件类型枚举
    ///
    /// 设计思路：
    /// - 内置快速检测：覆盖最常用的5种场景，无需实例化Checker对象，性能最优
    /// - ConditionChecker桥接：复用已有的40+条件检测器，覆盖所有高级场景
    ///
    /// 两种模式的选择原则：
    /// - 如果是简单的单条件判断（如"是否强制工作"），使用内置快速检测
    /// - 如果需要复杂条件（如"夜间+下雨+心情低落"），使用ConditionChecker桥接
    /// </summary>
    public enum QING_DynamicTriggerType
    {
        /// <summary>
        /// 禁用（不触发任何检测）
        /// </summary>
        None = 0,

        // ═════════════════════════════════════════════════
        // 内置快速检测（无需注册Checker，性能最优）
        // ═════════════════════════════════════════════════

        /// <summary>
        /// 被玩家强制工作（playerForced == true 且未征召）
        /// 适用：温吞（被强制时减速）、叛逆（被强制时磨洋工）
        /// </summary>
        PlayerForced = 10,

        /// <summary>
        /// 非强制工作（PlayerForced的反转）
        /// 适用：顺从（被强制时正常，自主工作时加成）
        /// </summary>
        NotPlayerForced = 11,

        /// <summary>
        /// 有工作任务（CurJob != null）
        /// 适用：工作狂（有工作时正常）
        /// </summary>
        HasJob = 12,

        /// <summary>
        /// 无工作/闲置（CurJob == null）
        /// 适用：懒汉（闲置时焦虑）、工作狂（闲置时焦虑减速）
        /// </summary>
        NoJob = 13,

        /// <summary>
        /// 征召状态（pawn.Drafted == true）
        /// 适用：战斗相关特性
        /// </summary>
        Drafted = 14,

        /// <summary>
        /// 非征召状态（!pawn.Drafted）
        /// 适用：和平主义者（征召时无法战斗）
        /// </summary>
        NotDrafted = 15,

        // ═════════════════════════════════════════════════
        // ConditionChecker桥接模式（复用40+检测器）
        // ═════════════════════════════════════════════════

        /// <summary>
        /// 桥接到ConditionCheckerRegistry的条件检测器
        /// 通过conditionCheckerId或conditionCheckerIds指定要使用的检测器
        ///
        /// 可用的检测器包括但不限于：
        /// - PawnTimeOfDayChecker：时段检测（夜间/白天/自定义时段）
        /// - PawnWeatherChecker：天气检测（下雨/晴天/特定天气）
        /// - PawnDraftChecker：征召状态检测
        /// - PawnCombatChecker：战斗状态检测
        /// - PawnMoodChecker：心情值检测
        /// - PawnLightChecker：明暗检测
        /// - PawnTemperatureChecker：温度检测
        /// - PawnRoomChecker：房间环境检测
        /// - PawnLocationChecker：位置检测（室内/室外）
        /// - PawnSickChecker：生病状态检测
        /// - PawnNeedChecker：需求状态检测
        /// - 以及其他30+种检测器...
        ///
        /// 使用示例（XML）：
        /// <triggerType>ConditionChecker</triggerType>
        /// <conditionCheckerId>PawnTimeOfDay</conditionCheckerId>
        /// <checkerParameters>
        ///     <li key="startHour" value="23"/>
        ///     <li key="endHour" value="5"/>
        /// </li>
        /// </checkerParameters>
        /// </summary>
        ConditionChecker = 100
    }
}
