using Verse;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 苦难点事件监听器基类
    /// 提供通用的监听器实现
    /// </summary>
    public abstract class SufferingEventListenerBase : ISufferingEventListener
    {
        /// <summary>
        /// 事件唯一标识符
        /// </summary>
        public abstract string EventId { get; }

        /// <summary>
        /// 事件类型
        /// </summary>
        public abstract SufferingRecordType EventType { get; }

        /// <summary>
        /// 基础苦难点值
        /// </summary>
        public abstract int BaseSufferingPoints { get; }

        /// <summary>
        /// 是否启用此监听器
        /// </summary>
        public virtual bool IsEnabled { get; set; } = true;

        /// <summary>
        /// 检查是否应该触发此事件
        /// </summary>
        /// <param name="context">事件上下文</param>
        /// <returns>是否应该触发</returns>
        protected virtual bool ShouldTrigger(SufferingEventContext context)
        {
            if (!IsEnabled)
            {
                return false;
            }

            if (Current.Game?.storyteller?.def?.defName != "QING_Storyteller_QingMing")
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// 计算实际苦难点值
        /// 子类可以重写此方法来实现自定义的计算逻辑
        /// </summary>
        /// <param name="context">事件上下文</param>
        /// <returns>实际苦难点值</returns>
        protected virtual int CalculateActualPoints(SufferingEventContext context)
        {
            return BaseSufferingPoints;
        }

        /// <summary>
        /// 处理事件
        /// </summary>
        /// <param name="context">事件上下文</param>
        /// <returns>实际苦难点值（0表示不触发）</returns>
        public int HandleEvent(SufferingEventContext context)
        {
            if (!ShouldTrigger(context))
            {
                return 0;
            }

            int actualPoints = CalculateActualPoints(context);

            if (actualPoints != 0)
            {
                GameComponent_QingMing.AddEventSufferingPoints(
                    actualPoints,
                    $"QING_Suffering_Reason_{EventId}",
                    context.Pawn,
                    EventType,
                    context.DetailedReason
                );
            }

            return actualPoints;
        }
    }
}
