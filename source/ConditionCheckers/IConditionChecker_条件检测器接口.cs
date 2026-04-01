using System.Collections.Generic;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 检测频率枚举
    /// 定义条件检测器的触发时机
    /// </summary>
    public enum CheckFrequency
    {
        /// <summary>
        /// 每刻检测（性能敏感，慎用）
        /// </summary>
        EveryTick,

        /// <summary>
        /// 每日检测（60000 ticks，约1游戏日）
        /// </summary>
        Daily,

        /// <summary>
        /// 每月检测（900000 ticks，约15游戏日）
        /// </summary>
        Monthly,

        /// <summary>
        /// 每季度检测（3600000 ticks，约60游戏日）
        /// </summary>
        Quarterly,

        /// <summary>
        /// 事件驱动（仅在被调用时检测）
        /// </summary>
        EventDriven,

        /// <summary>
        /// 自定义间隔
        /// </summary>
        Custom
    }

    /// <summary>
    /// 条件检测器接口
    /// 定义所有条件检测器的通用行为
    /// 可被特性系统、苦难点系统、Hediff系统等调用
    /// </summary>
    public interface IConditionChecker
    {
        /// <summary>
        /// 检测器唯一标识符
        /// </summary>
        string CheckerId { get; }

        /// <summary>
        /// 检测器显示名称
        /// </summary>
        string Label { get; }

        /// <summary>
        /// 检测器描述
        /// </summary>
        string Description { get; }

        /// <summary>
        /// 检测频率
        /// </summary>
        CheckFrequency Frequency { get; }

        /// <summary>
        /// 自定义检测间隔（仅当Frequency为Custom时有效）
        /// 单位：ticks
        /// </summary>
        int CustomInterval { get; }

        /// <summary>
        /// 是否启用此检测器
        /// </summary>
        bool IsEnabled { get; set; }

        /// <summary>
        /// 冷却时间（ticks）
        /// 避免同一Pawn短时间内重复触发
        /// </summary>
        int CooldownTicks { get; }

        /// <summary>
        /// 执行条件检测
        /// </summary>
        /// <param name="context">检测上下文</param>
        /// <returns>条件是否满足</returns>
        bool Check(ConditionCheckContext context);

        /// <summary>
        /// 条件满足时的回调
        /// </summary>
        /// <param name="context">检测上下文</param>
        void OnConditionMet(ConditionCheckContext context);

        /// <summary>
        /// 条件不满足时的回调（可选）
        /// </summary>
        /// <param name="context">检测上下文</param>
        void OnConditionNotMet(ConditionCheckContext context);

        /// <summary>
        /// 获取所有需要检测的Pawn
        /// </summary>
        /// <returns>Pawn列表</returns>
        IEnumerable<Pawn> GetTargetPawns();
    }
}
