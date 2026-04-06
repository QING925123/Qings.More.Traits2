using Verse;
using System;
using System.Collections.Generic;

namespace QING_Traits.CacheSystem
{
    /// <summary>
    /// 事件管理器 - 用于管理特性相关的事件，避免重复触发
    /// </summary>
    public static class EventManager
    {
        /// <summary>
        /// 事件触发记录：事件类型 -> Pawn -> 最后触发时间
        /// 用于避免短时间内重复触发相同事件
        /// </summary>
        private static readonly Dictionary<string, Dictionary<Pawn, int>> eventTriggerRecords = [];

        /// <summary>
        /// 事件触发间隔（帧数）
        /// 用于控制事件触发频率
        /// </summary>
        private const int EVENT_TRIGGER_INTERVAL = 60; // 每1秒触发一次

        /// <summary>
        /// 检查事件是否可以触发
        /// 用于避免短时间内重复触发相同事件
        /// </summary>
        /// <param name="eventType">事件类型</param>
        /// <param name="pawn">Pawn</param>
        /// <returns>是否可以触发</returns>
        public static bool CanTriggerEvent(string eventType, Pawn pawn)
        {
            if (pawn == null)
                return false;

            int currentTick = Find.TickManager.TicksGame;

            // 检查事件类型是否存在
            if (!eventTriggerRecords.TryGetValue(eventType, out var pawnRecords))
            {
                pawnRecords = [];
                eventTriggerRecords[eventType] = pawnRecords;
            }

            // 检查Pawn是否存在记录
            if (pawnRecords.TryGetValue(pawn, out var lastTriggerTick))
            {
                // 检查是否超过触发间隔
                if (currentTick - lastTriggerTick < EVENT_TRIGGER_INTERVAL)
                {
                    return false;
                }
            }

            // 更新触发时间
            pawnRecords[pawn] = currentTick;
            return true;
        }

        /// <summary>
        /// 触发事件
        /// 用于触发特性相关的事件，并避免重复触发
        /// </summary>
        /// <param name="eventType">事件类型</param>
        /// <param name="pawn">Pawn</param>
        /// <param name="action">事件处理函数</param>
        /// <returns>是否触发成功</returns>
        public static bool TriggerEvent(string eventType, Pawn pawn, Action action)
        {
            if (!CanTriggerEvent(eventType, pawn))
                return false;

            // 执行事件处理函数
            action?.Invoke();
            return true;
        }

        /// <summary>
        /// 清理事件触发记录
        /// 用于清理无效的Pawn记录
        /// </summary>
        public static void CleanupEventRecords()
        {
            // 清理无效的Pawn记录
            foreach (var eventType in eventTriggerRecords.Keys)
            {
                var pawnRecords = eventTriggerRecords[eventType];
                var invalidPawns = new List<Pawn>();

                foreach (var pawn in pawnRecords.Keys)
                {
                    if (!IsPawnValid(pawn))
                    {
                        invalidPawns.Add(pawn);
                    }
                }

                foreach (var pawn in invalidPawns)
                {
                    pawnRecords.Remove(pawn);
                }
            }
        }

        /// <summary>
        /// 检查Pawn是否有效
        /// </summary>
        /// <param name="pawn">Pawn</param>
        /// <returns>是否有效</returns>
        private static bool IsPawnValid(Pawn pawn)
        {
            return pawn != null && !pawn.Dead && pawn.Spawned && pawn.Map != null;
        }

        /// <summary>
        /// 清理所有事件触发记录
        /// 用于游戏初始化或特殊情况
        /// </summary>
        public static void ClearAllEventRecords()
        {
            eventTriggerRecords.Clear();
        }
    }
}
