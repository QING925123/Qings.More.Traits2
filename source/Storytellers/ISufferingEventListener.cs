using System.Collections.Generic;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 苦难点事件监听器接口
    /// 定义事件监听器的通用行为
    /// </summary>
    public interface ISufferingEventListener
    {
        /// <summary>
        /// 事件唯一标识符
        /// </summary>
        string EventId { get; }

        /// <summary>
        /// 事件类型
        /// </summary>
        SufferingRecordType EventType { get; }

        /// <summary>
        /// 基础苦难点值
        /// </summary>
        int BaseSufferingPoints { get; }

        /// <summary>
        /// 是否启用此监听器
        /// </summary>
        bool IsEnabled { get; set; }

        /// <summary>
        /// 处理事件
        /// </summary>
        /// <param name="context">事件上下文</param>
        /// <returns>实际苦难点值（0表示不触发）</returns>
        int HandleEvent(SufferingEventContext context);
    }
}
