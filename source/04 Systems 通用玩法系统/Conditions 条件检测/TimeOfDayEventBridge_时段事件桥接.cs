using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 时段事件桥接器
    /// 负责监控游戏内时段变化（白天/夜晚切换）并分发事件
    /// 
    /// 核心设计：
    /// - 从"每Tick全量检测"优化为"低频监控 + 事件驱动"
    /// - 每60Tick检查一次时段状态变化（约1秒）
    /// - 仅在时段切换瞬间触发事件，平时零开销
    /// - 缓存上次状态避免重复计算和事件触发
    /// 
    /// 性能优势：
    /// - 检测频率：从每Tick(60次/秒) → 每60Tick(1次/秒)，降低60倍
    /// - 触发频率：从29,700次(15人×1980Tick) → 预计<100次(每天仅2次切换)
    /// - CPU占用：预计从12.11%降至接近0%
    /// 
    /// 使用方式：
    /// // 注册检测器（通常在Initialize时完成）
    /// TimeOfDayEventBridge.Register(checker);
    /// 
    /// // 在GameComponent中调用（每60Tick一次）
    /// TimeOfDayEventBridge.MonitorTick();
    /// </summary>
    internal static class TimeOfDayEventBridge
    {
        #region 单例状态

        /// <summary>
        /// 所有注册的时段检测器列表
        /// </summary>
        private static readonly List<PawnTimeOfDayChecker> registeredCheckers = [];

        /// <summary>
        /// 上次检测的时段状态（缓存）
        /// null表示尚未初始化或无地图
        /// </summary>
        private static bool? lastWasDaytime = null;

        /// <summary>
        /// 上次检测的DayPercent值（用于精确比较）
        /// </summary>
        private static float lastDayPercent = -1f;

        /// <summary>
        /// 统计信息
        /// </summary>
        private static int totalMonitorCalls = 0;
        private static int totalEventsFired = 0;

        #endregion

        #region 配置常量

        /// <summary>
        /// 监控间隔（Tick数）
        /// 60 Tick ≈ 1秒（实时时间），足够捕捉06:00/18:00的切换点
        /// 即使错过精确时刻，最多延迟1秒触发，完全可接受
        /// </summary>
        public const int MONITOR_INTERVAL_TICKS = 60;

        /// <summary>
        /// 白天时段起始百分比（06:00 = 6/24 = 0.25）
        /// </summary>
        public const float DAYTIME_START_PERCENT = 0.25f;

        /// <summary>
        /// 白天时段结束百分比（18:00 = 18/24 = 0.75）
        /// </summary>
        public const float DAYTIME_END_PERCENT = 0.75f;

        #endregion

        #region 注册/注销

        /// <summary>
        /// 注册时段检测器
        /// </summary>
        /// <param name="checker">要注册的检测器</param>
        /// <returns>是否注册成功</returns>
        public static bool Register(PawnTimeOfDayChecker checker)
        {
            if (checker == null)
                return false;

            if (registeredCheckers.Contains(checker))
                return false;

            registeredCheckers.Add(checker);
            return true;
        }

        /// <summary>
        /// 注销时段检测器
        /// </summary>
        /// <param name="checker">要注销的检测器</param>
        /// <returns>是否注销成功</returns>
        public static bool Unregister(PawnTimeOfDayChecker checker)
        {
            if (checker == null)
                return false;

            return registeredCheckers.Remove(checker);
        }

        /// <summary>
        /// 清除所有注册的检测器
        /// 通常用于测试或重置
        /// </summary>
        public static void ClearAll()
        {
            registeredCheckers.Clear();
            ResetState();
        }

        /// <summary>
        /// 重置内部状态（缓存等）
        /// 在新游戏加载或切换地图时调用
        /// </summary>
        public static void ResetState()
        {
            lastWasDaytime = null;
            lastDayPercent = -1f;
            totalMonitorCalls = 0;
            totalEventsFired = 0;
        }

        #endregion

        #region 监控逻辑

        /// <summary>
        /// 监控时段变化（由GameComponent定期调用）
        /// 应该每MONITOR_INTERVAL_TICKS调用一次
        /// 
        /// 性能特征：
        /// - 正常情况：1次浮点比较 + 1次布尔比较 ≈ 0.001ms
        /// - 切换瞬间：遍历所有Pawn执行检测（但每天仅2次）
        /// - 无地图/无检测器：立即返回，零开销
        /// </summary>
        public static void MonitorTick()
        {
            totalMonitorCalls++;

            // 快速路径1：没有注册的检测器
            if (registeredCheckers.Count == 0)
                return;

            // 快速路径2：当前没有有效的地图
            if (Current.Game == null || Find.TickManager == null)
                return;

            // 获取当前地图（优先使用玩家主地图）
            Map map = Find.AnyPlayerHomeMap;
            if (map == null)
                return;

            // 计算当前时段状态
            float currentDayPercent = GenLocalDate.DayPercent(map);
            bool currentIsDaytime = IsDaytime(currentDayPercent);

            // 快速路径3：状态未变化（最常见的情况）
            if (lastWasDaytime.HasValue && currentIsDaytime == lastWasDaytime.Value)
            {
                // 更新缓存的DayPercent（用于调试）
                lastDayPercent = currentDayPercent;
                return;  // ← 这里就结束了！零开销！
            }

            // 状态发生变化：触发时段切换事件
            bool previousWasDaytime = lastWasDaytime ?? !currentIsDaytime;
            lastWasDaytime = currentIsDaytime;
            lastDayPercent = currentDayPercent;

            // 分发事件给所有注册的检测器
            FireTimeOfDayChangedEvent(currentIsDaytime, previousWasDaytime, currentDayPercent);
        }

        /// <summary>
        /// 触发时段变化事件
        /// 遍历所有已注册的检测器并对所有目标Pawn执行检测
        /// </summary>
        /// <param name="map">当前地图</param>
        /// <param name="isNowDaytime">现在是否为白天</param>
        /// <param name="wasDaytime">之前是否为白天</param>
        /// <param name="dayPercent">当前时间百分比</param>
        private static void FireTimeOfDayChangedEvent(bool isNowDaytime, bool wasDaytime, float dayPercent)
        {
            totalEventsFired++;

            foreach (var checker in registeredCheckers.ToList())
            {
                try
                {
                    if (!checker.IsEnabled)
                        continue;

                    // 对该检测器的目标Pawn执行检测
                    var targetPawns = checker.GetTargetPawns();
                    
                    foreach (var pawn in targetPawns)
                    {
                        if (pawn?.Map == null)
                            continue;

                        var context = new ConditionCheckContext(pawn);
                        
                        // 设置额外的上下文信息（供检测器使用）
                        context.SetExtraData("TimeOfDay_IsNowDaytime", isNowDaytime);
                        context.SetExtraData("TimeOfDay_PreviousWasDaytime", wasDaytime);
                        context.SetExtraData("TimeOfDay_DayPercent", dayPercent);

                        // 执行检测
                        bool result = checker.Check(context);

                        if (result)
                        {
                            checker.OnConditionMet(context);
                        }
                        else
                        {
                            checker.OnConditionNotMet(context);
                        }
                    }
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"[TimeOfDayEventBridge] 检测器 '{checker.CheckerId}' 处理时段事件时出错: {ex}");
                }
            }
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 判断给定的时间百分比是否为白天
        /// 使用标准定义：06:00-18:00（0.25-0.75）为白天
        /// </summary>
        /// <param name="dayPercent">GenLocalDate.DayPercent()的返回值</param>
        /// <returns>是否为白天</returns>
        public static bool IsDaytime(float dayPercent)
        {
            return dayPercent >= DAYTIME_START_PERCENT && dayPercent <= DAYTIME_END_PERCENT;
        }

        /// <summary>
        /// 获取当前是否为白天（便捷方法）
        /// 如果无法获取地图信息则返回null
        /// </summary>
        public static bool? GetCurrentIsDaytime()
        {
            if (Current.Game == null)
                return null;

            Map map = Find.AnyPlayerHomeMap;
            if (map == null)
                return null;

            return IsDaytime(GenLocalDate.DayPercent(map));
        }

        #endregion

        #region 查询方法

        /// <summary>
        /// 获取所有注册的检测器
        /// </summary>
        public static List<PawnTimeOfDayChecker> GetAllCheckers()
        {
            return [.. registeredCheckers];
        }

        /// <summary>
        /// 获取注册的检测器数量
        /// </summary>
        public static int Count => registeredCheckers.Count;

        /// <summary>
        /// 检查是否有已注册的检测器
        /// </summary>
        public static bool HasAnyCheckers => registeredCheckers.Count > 0;

        #endregion

        #region 调试和监控

        /// <summary>
        /// 获取统计信息
        /// 用于性能分析和调试
        /// </summary>
        public static string GetStatistics()
        {
            float eventRate = totalMonitorCalls > 0 ? (float)totalEventsFired / totalMonitorCalls * 100 : 0;
            
            return $"[TimeOfDayEventBridge] 统计:\n" +
                   $"  总监控调用次数: {totalMonitorCalls}\n" +
                   $"  总事件触发次数: {totalEventsFired}\n" +
                   $"  事件触发率: {eventRate:F2}%\n" +
                   $"  注册检测器数量: {registeredCheckers.Count}\n" +
                   $"  当前缓存状态: {(lastWasDaytime.HasValue ? (lastWasDaytime.Value ? "白天" : "夜晚") : "未初始化")}\n" +
                   $"  上次DayPercent: {lastDayPercent:F4}";
        }

        /// <summary>
        /// 重置统计计数器
        /// </summary>
        public static void ResetStatistics()
        {
            totalMonitorCalls = 0;
            totalEventsFired = 0;
        }

        /// <summary>
        /// 是否启用详细日志（默认关闭以避免性能影响）
        /// </summary>
        public static bool EnableDebugLogging { get; set; } = false;

        internal static void DebugLog(string message)
        {
            if (EnableDebugLogging)
            {
                LogUtil.Message($"[TimeOfDayEventBridge:DEBUG] {message}");
            }
        }

        #endregion
    }
}
