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
        // 多阶段模式配置
        // 启用后CalculatedStageIndex返回0~(stageCount-1)而非仅0/1
        // 适用于需要多于2个状态的场景（如四季、心情等级等）
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 是否启用多阶段模式
        /// true时检测器应返回int索引而非bool，直接映射到Stage
        /// false时保持原有二阶段逻辑（conditionMet → Stage 0/1）
        /// </summary>
        public bool multiStageMode = false;

        /// <summary>
        /// 多阶段模式下的最大阶段数
        /// 仅在 multiStageMode=true 时有效
        /// 例如：season检测器设为4（春/夏/秋/冬）
        /// </summary>
        public int stageCount = 2;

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
