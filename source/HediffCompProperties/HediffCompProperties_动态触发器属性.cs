using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 条件检测器参数键值对
    /// 用于向ConditionChecker传递自定义参数
    /// </summary>
    public class QING_CheckerParameter
    {
        public string key;
        public string value;
    }

    /// <summary>
    /// 动态触发器组件的配置属性类
    /// 从XML中读取所有配置参数，实现纯XML配置驱动
    ///
    /// 设计原则：
    /// - 纯属性处理器配置：只定义触发条件和时间参数
    /// - 无UI相关字段：作为健康状态存在，不需要显示控制
    /// - 无生命周期字段：Hediff的赋予/移除由外部框架管理
    ///
    /// XML使用示例（最简配置）：
    /// <comps>
    ///     <li Class="QING_Traits.QING_HediffCompProperties_DynamicTrigger">
    ///         <triggerType>PlayerForced</triggerType>
    ///         <effectDurationTicks>2500</effectDurationTicks>
    ///     </li>
    /// </comps>
    ///
    /// XML使用示例（桥接ConditionChecker）：
    /// <comps>
    ///     <li Class="QING_Traits.QING_HediffCompProperties_DynamicTrigger">
    ///         <triggerType>ConditionChecker</triggerType>
    ///         <conditionCheckerId>PawnTimeOfDay</conditionCheckerId>
    ///         <checkerParameters>
    ///             <li key="startHour" value="23"/>
    ///             <li key="endHour" value="5"/>
    ///         </checkerParameters>
    ///         <effectDurationTicks>900</effectDurationTicks>
    ///     </li>
    /// </comps>
    /// </summary>
    public class QING_HediffCompProperties_DynamicTrigger : HediffCompProperties
    {
        // ═══════════════════════════════════════════════════════════
        // 触发条件配置
        // ═══════════════════════════════════════════════════════════

        public QING_DynamicTriggerType triggerType = QING_DynamicTriggerType.None;

        public bool invertCondition = false;

        // ═══════════════════════════════════════════════════════════
        // ConditionChecker桥接配置（triggerType=ConditionChecker时使用）
        // ═══════════════════════════════════════════════════════════

        public string conditionCheckerId = "";
        public List<string> conditionCheckerIds;
        public QING_ConditionLogic conditionLogic = QING_ConditionLogic.And;
        public List<QING_CheckerParameter> checkerParameters;

        // ═══════════════════════════════════════════════════════════
        // 时间控制参数
        // ═══════════════════════════════════════════════════════════

        public int effectDurationTicks = 2500;
        public int cooldownTicks = 0;

        // ═══════════════════════════════════════════════════════════
        // 过滤条件（可选的额外限制）
        // ═══════════════════════════════════════════════════════════

        public bool requireDrafted = false;
        public bool requireNotDrafted = false;

        public QING_HediffCompProperties_DynamicTrigger()
        {
            compClass = typeof(QING_HediffComp_DynamicTrigger);
        }
    }
}
