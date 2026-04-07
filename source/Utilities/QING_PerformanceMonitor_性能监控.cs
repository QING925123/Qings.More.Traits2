using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// QING_Traits 轻量级性能监控系统
    /// 
    /// 设计目标：
    /// 1. 受 Dubs Performance Analyzer 启发，提供方法级性能追踪
    /// 2. 使用环形缓冲区存储历史数据，内存占用恒定
    /// 3. Release模式下零开销（条件编译）
    /// 4. 支持using语句自动计时，代码侵入性极低
    /// 
    /// 使用示例：
    /// // 在方法中使用
    /// public override void Tick(Pawn pawn, Trait trait)
    /// {
    ///     using (QING_PerformanceMonitor.StartTiming("毒舌.Tick"))
    ///     {
    ///         // 原有逻辑...
    ///     }
    /// }
    /// 
    /// // 获取统计数据
    /// double avgMs = QING_PerformanceMonitor.GetAverageTime("毒舌.Tick");
    /// double maxMs = QING_PerformanceMonitor.GetMaxTime("毒舌.Tick");
    /// </summary>
    public static class QING_PerformanceMonitor
    {
        #region 配置常量

        /// <summary>
        /// 环形缓冲区大小 - 存储600个采样点（约10秒 @ 60fps）
        /// </summary>
        private const int BUFFER_SIZE = 600;

        /// <summary>
        /// 默认统计样本数（最近1秒的数据）
        /// </summary>
        private const int DEFAULT_SAMPLE_COUNT = 60;

        #endregion

        #region 内部数据结构

        /// <summary>
        /// 性能记录条目
        /// </summary>
        private struct PerfRecord
        {
            public string ModuleName;      // 模块/方法名称
            public double Milliseconds;    // 执行耗时（毫秒）
            public int Tick;               // 记录时的游戏刻
        }

        #endregion

        #region 私有字段

        /// <summary>
        /// 环形缓冲区
        /// </summary>
        private static readonly PerfRecord[] buffer = new PerfRecord[BUFFER_SIZE];

        /// <summary>
        /// 当前写入位置索引
        /// </summary>
        private static int currentIndex = 0;

        /// <summary>
        /// 性能监控是否启用（可通过设置动态控制）
        /// </summary>
        private static bool isEnabled = false;

        #endregion

        #region 公共接口 - 控制开关

        /// <summary>
        /// 获取或设置性能监控是否启用
        /// 注意：在Release构建中始终返回false
        /// </summary>
        public static bool IsEnabled
        {
#if DEBUG
            get => isEnabled;
            set => isEnabled = value;
#else
            get => false;
            set { } // Release模式下忽略设置
#endif
        }

        #endregion

        #region 公共接口 - 计时方法

        /// <summary>
        /// 开始计时 - 返回可释放的计时作用域
        /// 使用using语句确保自动记录时间
        /// 
        /// 示例：
        /// using (QING_PerformanceMonitor.StartTiming("模块名.方法名"))
        /// {
        ///     // 要监控的代码...
        /// }
        /// </summary>
        /// <param name="moduleName">模块或方法名称（建议格式："特性名.事件类型"）</param>
        /// <returns>计时作用域对象，Dispose时自动记录时间</returns>
#if DEBUG
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static IDisposable StartTiming(string moduleName)
        {
            if (!isEnabled || string.IsNullOrEmpty(moduleName))
                return null;

            return new TimingScope(moduleName);
        }
#else
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static IDisposable StartTiming(string moduleName)
        {
            return null; // Release模式不监控
        }
#endif

        /// <summary>
        /// 手动记录一次耗时（用于无法使用using的场景）
        /// </summary>
        /// <param name="moduleName">模块名称</param>
        /// <param name="milliseconds">耗时（毫秒）</param>
#if DEBUG
        public static void RecordTime(string moduleName, double milliseconds)
        {
            if (!isEnabled || string.IsNullOrEmpty(moduleName))
                return;

            Record(moduleName, milliseconds);
        }
#else
        public static void RecordTime(string moduleName, double milliseconds)
        {
            // Release模式空操作
        }
#endif

        #endregion

        #region 公共接口 - 统计查询

        /// <summary>
        /// 获取指定模块的平均耗时（毫秒）
        /// </summary>
        /// <param name="moduleName">模块名称</param>
        /// <param name="sampleCount">采样数量（默认60，约1秒）</param>
        /// <returns>平均耗时（毫秒），如果没有数据则返回0</returns>
        public static double GetAverageTime(string moduleName, int sampleCount = DEFAULT_SAMPLE_COUNT)
        {
#if DEBUG
            if (!isEnabled || string.IsNullOrEmpty(moduleName))
                return 0;

            double total = 0;
            int count = 0;

            for (int i = 0; i < sampleCount && count < sampleCount; i++)
            {
                int idx = (currentIndex - 1 - i + BUFFER_SIZE) % BUFFER_SIZE;
                if (idx >= 0 && idx < BUFFER_SIZE && buffer[idx].ModuleName == moduleName)
                {
                    total += buffer[idx].Milliseconds;
                    count++;
                }
            }

            return count > 0 ? total / count : 0;
#else
            return 0;
#endif
        }

        /// <summary>
        /// 获取指定模块的最大耗时（毫秒）
        /// </summary>
        /// <param name="moduleName">模块名称</param>
        /// <param name="sampleCount">采样数量</param>
        /// <returns>最大耗时</returns>
        public static double GetMaxTime(string moduleName, int sampleCount = DEFAULT_SAMPLE_COUNT)
        {
#if DEBUG
            if (!isEnabled || string.IsNullOrEmpty(moduleName))
                return 0;

            double max = 0;

            for (int i = 0; i < sampleCount; i++)
            {
                int idx = (currentIndex - 1 - i + BUFFER_SIZE) % BUFFER_SIZE;
                if (idx >= 0 && idx < BUFFER_SIZE && buffer[idx].ModuleName == moduleName)
                {
                    if (buffer[idx].Milliseconds > max)
                        max = buffer[idx].Milliseconds;
                }
            }

            return max;
#else
            return 0;
#endif
        }

        /// <summary>
        /// 获取指定模块的最小耗时（毫秒）
        /// </summary>
        public static double GetMinTime(string moduleName, int sampleCount = DEFAULT_SAMPLE_COUNT)
        {
#if DEBUG
            if (!isEnabled || string.IsNullOrEmpty(moduleName))
                return 0;

            double min = double.MaxValue;
            bool found = false;

            for (int i = 0; i < sampleCount; i++)
            {
                int idx = (currentIndex - 1 - i + BUFFER_SIZE) % BUFFER_SIZE;
                if (idx >= 0 && idx < BUFFER_SIZE && buffer[idx].ModuleName == moduleName)
                {
                    if (buffer[idx].Milliseconds < min)
                        min = buffer[idx].Milliseconds;
                    found = true;
                }
            }

            return found ? min : 0;
#else
            return 0;
#endif
        }

        /// <summary>
        /// 获取指定模块的总调用次数（在采样窗口内）
        /// </summary>
        public static int GetCallCount(string moduleName, int sampleCount = DEFAULT_SAMPLE_COUNT)
        {
#if DEBUG
            if (!isEnabled || string.IsNullOrEmpty(moduleName))
                return 0;

            int count = 0;

            for (int i = 0; i < sampleCount; i++)
            {
                int idx = (currentIndex - 1 - i + BUFFER_SIZE) % BUFFER_SIZE;
                if (idx >= 0 && idx < BUFFER_SIZE && buffer[idx].ModuleName == moduleName)
                {
                    count++;
                }
            }

            return count;
#else
            return 0;
#endif
        }

        /// <summary>
        /// 获取所有已记录的模块名称列表
        /// </summary>
        /// <returns>模块名称集合</returns>
        public static HashSet<string> GetTrackedModules()
        {
#if DEBUG
            var modules = new HashSet<string>();

            for (int i = 0; i < BUFFER_SIZE; i++)
            {
                if (!string.IsNullOrEmpty(buffer[i].ModuleName))
                {
                    modules.Add(buffer[i].ModuleName);
                }
            }

            return modules;
#else
            return [];
#endif
        }

        #endregion

        #region 公共接口 - 调试工具

        /// <summary>
        /// 获取性能报告字符串（用于调试日志）
        /// </summary>
        /// <param name="topN">显示耗时最高的前N个模块</param>
        /// <returns>格式化的性能报告</returns>
        public static string GeneratePerformanceReport(int topN = 10)
        {
#if DEBUG
            if (!isEnabled)
                return "[QING_PerfMon] 性能监控未启用";

            var moduleStats = new Dictionary<string, (double Total, int Count)>();

            // 统计所有模块数据（使用最近1秒的样本）
            for (int i = 0; i < DEFAULT_SAMPLE_COUNT; i++)
            {
                int idx = (currentIndex - 1 - i + BUFFER_SIZE) % BUFFER_SIZE;
                if (idx >= 0 && idx < BUFFER_SIZE && !string.IsNullOrEmpty(buffer[idx].ModuleName))
                {
                    var name = buffer[idx].ModuleName;
                    if (!moduleStats.TryGetValue(name, out var stats))
                    {
                        stats = (0, 0);
                    }
                    moduleStats[name] = (stats.Total + buffer[idx].Milliseconds, stats.Count + 1);
                }
            }

            // 按总耗时排序
            var sorted = moduleStats.OrderByDescending(x => x.Value.Total).Take(topN).ToList();

            // 生成报告
            var report = new System.Text.StringBuilder();
            report.AppendLine("=== QING_Traits Performance Report ===");
            report.AppendLine(string.Format("{0,-40} {1,10} {2,10} {3,8} {4,10}", "Module", "Avg(ms)", "Max(ms)", "Calls", "Total(ms)"));
            report.AppendLine(new string('=', 80));

            foreach (var kvp in sorted)
            {
                string name = kvp.Key;
                var stats = kvp.Value;
                double avg = stats.Count > 0 ? stats.Total / stats.Count : 0;
                double max = GetMaxTime(name);

                report.AppendLine($"{name,-40} {avg,10:F3} {max,10:F3} {stats.Count,8} {stats.Total,10:F3}");
            }

            report.AppendLine(new string('=', 80));
            report.AppendLine($"缓冲区位置: {currentIndex}/{BUFFER_SIZE}");

            return report.ToString();
#else
            return "[QING_PerfMon] Release模式下不可用";
#endif
        }

        /// <summary>
        /// 清空所有性能数据
        /// </summary>
        public static void Clear()
        {
#if DEBUG
            Array.Clear(buffer, 0, BUFFER_SIZE);
            currentIndex = 0;
#endif
        }

        #endregion

        #region 私有实现

#if DEBUG

        /// <summary>
        /// 记录一条性能数据到环形缓冲区
        /// </summary>
        private static void Record(string moduleName, double milliseconds)
        {
            ref var record = ref buffer[currentIndex];
            record.ModuleName = moduleName;
            record.Milliseconds = milliseconds;
            record.Tick = GenTicks.TicksGame;

            // 移动到下一个位置（循环）
            currentIndex = (currentIndex + 1) % BUFFER_SIZE;
        }

        /// <summary>
        /// 计时作用域 - 实现IDisposable以支持using语句
        /// </summary>
        private class TimingScope : IDisposable
        {
            private readonly string name;
            private readonly Stopwatch stopwatch;
            private readonly int startTick;
            private bool disposed = false;

            public TimingScope(string moduleName)
            {
                name = moduleName;
                stopwatch = Stopwatch.StartNew();
                startTick = GenTicks.TicksGame;
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;

                stopwatch.Stop();
                Record(name, stopwatch.Elapsed.TotalMilliseconds);
            }
        }

#endif

        #endregion
    }
}
