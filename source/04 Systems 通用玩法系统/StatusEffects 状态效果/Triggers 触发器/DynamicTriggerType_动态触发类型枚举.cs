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
    /// - 统一使用 ConditionChecker 桥接模式，复用 40+ 条件检测器
    /// - 所有触发条件都通过 ConditionCheckerRegistry 统一管理
    /// - 支持检测器组合、多条件逻辑（And/Or）、参数传递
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
    /// - PawnJobChecker：工作状态检测（是否有工作/是否被强制）
    /// - PawnSickChecker：生病状态检测
    /// - PawnNeedChecker：需求状态检测
    /// - PawnSpaceHabitatChecker：太空环境检测（Odyssey DLC，检测是否在轨道/真空环境）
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
    public enum QING_DynamicTriggerType
    {
        /// <summary>
        /// 禁用（不触发任何检测）
        /// </summary>
        None = 0,

        // ═════════════════════════════════════════════════
        // ConditionChecker桥接模式（复用40+检测器）
        // ═════════════════════════════════════════════════

        /// <summary>
        /// 桥接到ConditionCheckerRegistry的条件检测器
        /// 通过conditionCheckerId或conditionCheckerIds指定要使用的检测器
        /// </summary>
        ConditionChecker = 100
    }
}
