using RimWorld;
using Verse;
using System;
using System.Collections.Generic;

namespace QING_Traits
{
    /// <summary>
    /// 事件系统 - 用于处理游戏中的各种事件
    /// 替代原来的Qing_EventSystem
    /// </summary>
    public static class EventSystem
    {
        /// <summary>
        /// 心情偏移计算事件
        /// 当Pawn的心情偏移被计算时触发
        /// 返回值：如果返回非null，则使用返回的值作为新的心情偏移
        /// </summary>
        public static event Func<Pawn, Thought, float, float?> OnMoodOffsetCalculated;

        /// <summary>
        /// 触发心情偏移计算事件
        /// </summary>
        public static float? TriggerMoodOffsetCalculated(Pawn pawn, Thought thought, float moodOffset)
        {
            if (OnMoodOffsetCalculated != null)
            {
                foreach (var handler in OnMoodOffsetCalculated.GetInvocationList())
                {
                    try
                    {
                        var result = handler.DynamicInvoke(pawn, thought, moodOffset) as float?;
                        if (result.HasValue)
                        {
                            return result;
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Error($"[QING_EventSystem] 心情偏移计算事件处理失败: {ex}");
                    }
                }
            }
            return null;
        }
    }
}