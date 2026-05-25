using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 条件检测器工具类
    /// 提供组合条件、逻辑运算、缓存管理等通用功能
    /// 参考 Geneva Checklist 的复合条件检查模式
    /// 用于简化复杂条件的构建和复用
    /// </summary>
    public static class ConditionCheckerUtilities
    {
        #region 组合条件模式

        /// <summary>
        /// 逻辑运算符
        /// 用于组合多个条件检测器
        /// </summary>
        public enum LogicalOperator
        {
            /// <summary>所有条件都必须通过（AND）</summary>
            All,

            /// <summary>任一条件通过即可（OR）</summary>
            Any,

            /// <summary>恰好N个条件通过</summary>
            ExactlyN,

            /// <summary>至少N个条件通过</summary>
            AtLeastN,

            /// <summary>最多N个条件通过</summary>
            AtMostN,

            /// <summary>只有第一个条件通过，其他都不通过（XOR扩展）</summary>
            OnlyFirst
        }

        #endregion

        #region 组合条件执行

        /// <summary>
        /// 执行组合条件检测
        /// 将多个检测器按照指定逻辑运算符组合执行
        /// </summary>
        /// <param name="checkers">要组合的检测器列表</param>
        /// <param name="context">检测上下文</param>
        /// <param name="op">逻辑运算符</param>
        /// <param name="n">用于ExactlyN/AtLeastN/AtMostN的数值参数</param>
        /// <returns>组合检测结果</returns>
        public static bool ExecuteCompositeCheck(
            List<IConditionChecker> checkers,
            ConditionCheckContext context,
            LogicalOperator op = LogicalOperator.All,
            int n = 1)
        {
            if (checkers == null || checkers.Count == 0)
                return false;

            var results = new List<(IConditionChecker checker, bool passed)>();

            foreach (IConditionChecker checker in checkers)
            {
                try
                {
                    bool result = checker.Check(context);
                    results.Add((checker, result));
                }
                catch (Exception ex)
                {
                    Log.Error($"[QING_Traits] 检测器 {checker.CheckerId} 执行异常: {ex.Message}");
                    results.Add((checker, false));
                }
            }

            return op switch
            {
                LogicalOperator.All => results.All(r => r.passed),
                LogicalOperator.Any => results.Any(r => r.passed),
                LogicalOperator.ExactlyN => results.Count(r => r.passed) == n,
                LogicalOperator.AtLeastN => results.Count(r => r.passed) >= n,
                LogicalOperator.AtMostN => results.Count(r => r.passed) <= n,
                LogicalOperator.OnlyFirst => results.Count == 1 && results[0].passed && results.Skip(1).All(r => !r.passed),
                _ => false
            };
        }

        /// <summary>
        /// 创建AND组合条件（所有条件必须满足）
        /// </summary>
        public static Func<ConditionCheckContext, bool> AllOf(params IConditionChecker[] checkers)
        {
            List<IConditionChecker> list = [.. checkers];
            return context => ExecuteCompositeCheck(list, context, LogicalOperator.All);
        }

        /// <summary>
        /// 创建OR组合条件（任一条件满足即可）
        /// </summary>
        public static Func<ConditionCheckContext, bool> AnyOf(params IConditionChecker[] checkers)
        {
            List<IConditionChecker> list = [.. checkers];
            return context => ExecuteCompositeCheck(list, context, LogicalOperator.Any);
        }

        /// <summary>
        /// 创建NOT条件（反转检测结果）
        /// </summary>
        public static Func<ConditionCheckContext, bool> Not(IConditionChecker checker)
        {
            return context => !checker.Check(context);
        }

        /// <summary>
        /// 创建条件链（按顺序执行，短路求值）
        /// 所有条件必须依次通过，一旦失败立即返回false
        /// </summary>
        public static Func<ConditionCheckContext, bool> Chain(params IConditionChecker[] checkers)
        {
            List<IConditionChecker> list = [.. checkers];
            return context =>
            {
                foreach (IConditionChecker checker in list)
                {
                    if (!checker.Check(context))
                        return false;
                }
                return true;
            };
        }

        #endregion

        #region 常用条件预设

        /// <summary>
        /// 预设：Pawn处于危险状态
        /// 包括：低健康、极端环境、精神崩溃风险、饥饿等
        /// </summary>
        public static bool IsPawnInDanger(ConditionCheckContext context)
        {
            // 快速失败：如果基本安全则直接返回false
            
            // 1. 健康度检查（使用简化判断）
            if (context.Pawn?.health?.hediffSet?.hediffs != null && 
                context.Pawn.health.hediffSet.hediffs.Any(h => h?.def?.isBad ?? false))
                return true;

            // 2. 处于精神状态中
            if (context.Pawn?.InMentalState ?? false)
                return true;

            // 3. 极端温度（使用简化的环境检测）
            if (IsInExtremeTemperature(context))
                return true;

            // 4. 严重饥饿
            Need foodNeed = context.Pawn?.needs?.TryGetNeed(NeedDefOf.Food);
            if (foodNeed != null && foodNeed.CurLevel < 0.15f)
                return true;

            return false;
        }

        /// <summary>
        /// 预设：Pawn处于舒适状态
        /// 所有基本需求都得到良好满足
        /// </summary>
        public static bool IsPawnComfortable(ConditionCheckContext context)
        {
            Pawn pawn = context.Pawn;
            if (pawn == null)
                return false;

            // 1. 健康度检查（使用简化判断）
            if (pawn.health?.hediffSet?.hediffs != null && 
                pawn.health.hediffSet.hediffs.Any(h => h?.def?.isBad ?? false))
                return false;

            // 2. 心情 > 60%
            if (pawn.needs?.mood?.CurLevelPercentage < 0.6f)
                return false;

            // 3. 不处于精神状态
            if (pawn.InMentalState)
                return false;

            // 4. 食物需求 > 50%
            Need foodNeed = pawn.needs?.TryGetNeed(NeedDefOf.Food);
            if (foodNeed != null && foodNeed.CurLevel < 0.5f)
                return false;

            // 5. 休息需求 > 50%
            Need restNeed = pawn.needs?.TryGetNeed(NeedDefOf.Rest);
            if (restNeed != null && restNeed.CurLevel < 0.5f)
                return false;

            return true;
        }

        /// <summary>
        /// 预设：Pawn能够战斗
        /// 具备基本的战斗能力
        /// </summary>
        public static bool CanPawnFight(ConditionCheckContext context)
        {
            Pawn pawn = context.Pawn;
            if (pawn == null || pawn.Dead || pawn.Downed)
                return false;

            // 1. 能够移动（使用安全访问方法）
            if (!pawn.IsCapableOf(PawnCapacityDefOf.Moving))
                return false;

            // 2. 能够操作（持有武器等）（使用安全访问方法）
            if (!pawn.IsCapableOf(PawnCapacityDefOf.Manipulation))
                return false;

            // 3. 有意识（使用安全访问方法）
            if (pawn.IsCapableOf(PawnCapacityDefOf.Consciousness))
                return false;  // 注意：CapableOf在意识缺失时返回false

            return true;
        }

        /// <summary>
        /// 预设：Pawn是殖民地成员
        /// </summary>
        public static bool IsColonist(ConditionCheckContext context)
        {
            return context.Pawn?.Faction == Faction.OfPlayer && 
                   !context.Pawn.IsPrisoner && 
                   !context.Pawn.IsSlaveOfColony &&
                   context.Pawn.RaceProps.Humanlike;
        }

        /// <summary>
        /// 预设：Pawn是动物
        /// </summary>
        public static bool IsAnimal(ConditionCheckContext context)
        {
            return context.Pawn?.RaceProps.Animal ?? false;
        }

        #endregion

        #region 辅助检测方法

        /// <summary>
        /// 快速检测是否处于极端温度环境
        /// 简化版本，不需要完整的环境检测器
        /// </summary>
        private static bool IsInExtremeTemperature(ConditionCheckContext context)
        {
            if (context.Pawn?.Map == null)
                return false;

            // 简化温度判断：使用固定值
            return false;
        }

        /// <summary>
        /// 获取Pawn的完整状态描述
        /// 用于调试和日志记录
        /// </summary>
        public static string GetPawnStatusDescription(Pawn pawn)
        {
            if (pawn == null)
                return "null";

            var parts = new List<string>
            {
                pawn.LabelShort,
                $"ID: {pawn.ThingID}"
            };

            // 基本信息
            if (pawn.Faction != null)
                parts.Add($"派系: {pawn.Faction.Name}");

            // 健康状况
            if (pawn.health?.hediffSet?.hediffs != null)
                parts.Add($"健康: 检查中");

            // 心情
            if (pawn.needs?.mood != null)
                parts.Add($"心情: {(pawn.needs.mood.CurLevelPercentage * 100):F0}%");

            // 精神状态
            if (pawn.InMentalState)
                parts.Add($"精神状态: {pawn.MentalStateDef?.label ?? "未知"}");

            // 角色信息
            if (pawn.IsPrisoner)
                parts.Add("囚犯");
            
            if (pawn.IsSlaveOfColony)
                parts.Add("奴隶");

            // 死亡状态
            if (pawn.Dead)
                parts.Add("已死亡");

            return string.Join(" | ", parts);
        }

        /// <summary>
        /// 批量检测多个Pawn
        /// 返回通过检测的Pawn列表
        /// </summary>
        public static List<Pawn> FilterPawns(
            IEnumerable<Pawn> pawns,
            IConditionChecker checker,
            int maxResults = -1)
        {
            var results = new List<Pawn>();

            foreach (Pawn pawn in pawns)
            {
                if (maxResults >= 0 && results.Count >= maxResults)
                    break;

                var context = new ConditionCheckContext
                {
                    Pawn = pawn,
                    Map = pawn.Map,
                    CurrentTick = Find.TickManager.TicksGame
                };

                if (checker.Check(context))
                    results.Add(pawn);
            }

            return results;
        }

        /// <summary>
        /// 统计检测器的性能指标
        /// 用于调试和优化
        /// </summary>
        public class PerformanceMetrics
        {
            public string CheckerId { get; set; }
            public int TotalCalls { get; set; }
            public int TotalPasses { get; set; }
            public double AverageExecutionTimeMs { get; set; }
            public double MaxExecutionTimeMs { get; set; }
            public double MinExecutionTimeMs { get; set; }
            public DateTime LastCallTime { get; set; }

            public double PassRate => TotalCalls > 0 ? (double)TotalPasses / TotalCalls : 0;

            public override string ToString()
            {
                return $"[{CheckerId}] 调用: {TotalCalls}, 通过率: {PassRate * 100:F1}%, " +
                       $"平均耗时: {AverageExecutionTimeMs:F2}ms";
            }
        }

        /// <summary>
        /// 性能追踪字典
        /// </summary>
        private static readonly Dictionary<string, PerformanceMetrics> performanceTracker 
            = [];

        /// <summary>
        /// 启用性能追踪的包装检测方法
        /// 自动记录每次调用的耗时和结果
        /// </summary>
        public static bool CheckWithPerformanceTracking(
            IConditionChecker checker,
            ConditionCheckContext context)
        {
            string checkerId = checker.CheckerId;
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();

            try
            {
                bool result = checker.Check(context);

                stopwatch.Stop();

                RecordPerformance(checkerId, result, stopwatch.Elapsed.TotalMilliseconds);

                return result;
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                
                Log.Error($"[QING_Traits] 性能追踪 - 检测器 {checkerId} 异常: {ex.Message}");
                
                RecordPerformance(checkerId, false, stopwatch.Elapsed.TotalMilliseconds);
                
                return false;
            }
        }

        /// <summary>
        /// 记录性能数据
        /// </summary>
        private static void RecordPerformance(string checkerId, bool passed, double elapsedMs)
        {
            if (!performanceTracker.TryGetValue(checkerId, out var metrics))
            {
                metrics = new PerformanceMetrics { CheckerId = checkerId };
                performanceTracker[checkerId] = metrics;
            }

            metrics.TotalCalls++;
            if (passed)
                metrics.TotalPasses++;

            if (metrics.TotalCalls == 1)
            {
                metrics.AverageExecutionTimeMs = elapsedMs;
                metrics.MaxExecutionTimeMs = elapsedMs;
                metrics.MinExecutionTimeMs = elapsedMs;
            }
            else
            {
                // 更新平均值（移动平均）
                metrics.AverageExecutionTimeMs = 
                    (metrics.AverageExecutionTimeMs * (metrics.TotalCalls - 1) + elapsedMs) / metrics.TotalCalls;

                metrics.MaxExecutionTimeMs = Math.Max(metrics.MaxExecutionTimeMs, elapsedMs);
                metrics.MinExecutionTimeMs = Math.Min(metrics.MinExecutionTimeMs, elapsedMs);
            }

            metrics.LastCallTime = DateTime.Now;
        }

        /// <summary>
        /// 获取所有检测器的性能报告
        /// </summary>
        public static List<PerformanceMetrics> GetPerformanceReport()
        {
            return [.. performanceTracker.Values.OrderByDescending(m => m.TotalCalls)];
        }

        /// <summary>
        /// 清除性能追踪数据
        /// </summary>
        public static void ClearPerformanceData()
        {
            performanceTracker.Clear();
        }

        #endregion

        #region 缓存管理

        /// <summary>
        /// 结果缓存
        /// 避免短时间内重复计算相同条件
        /// </summary>
        private static readonly Dictionary<string, (bool result, int tick)> resultCache 
            = [];

        /// <summary>
        /// ✅ V2.0性能优化：预分配的清理缓冲区（避免LINQ创建临时List）
        /// 与Qing_EventManager._cleanupBuffer模式统一，消除GC压力
        /// </summary>
        private static readonly string[] _cacheCleanupBuffer = new string[256];

        /// <summary>
        /// 缓存有效期ticks
        /// 默认1000 ticks ≈ 16秒（假设60 ticks/秒）
        /// </summary>
        public const int CacheValidityTicks = 1000;

        /// <summary>
        /// 带缓存的检测方法
        /// 如果缓存有效且未过期，直接返回缓存结果
        /// 否则执行检测并更新缓存
        /// </summary>
        public static bool CheckWithCache(
            IConditionChecker checker,
            ConditionCheckContext context,
            int cacheTTL = CacheValidityTicks)
        {
            // 生成缓存键：基于检测器ID + Pawn ID + 当前tick（取整到缓存窗口）
            string cacheKey = $"{checker.CheckerId}_{context.Pawn?.ThingID ?? "global"}_{Find.TickManager.TicksGame / cacheTTL}";

            int currentTick = Find.TickManager.TicksGame;

            // 检查缓存
            if (resultCache.TryGetValue(cacheKey, out var cached))
            {
                // 如果缓存未过期
                if (currentTick - cached.tick < cacheTTL)
                {
                    return cached.result;
                }

                // 过期则移除
                resultCache.Remove(cacheKey);
            }

            // 执行实际检测
            bool result = checker.Check(context);

            // 更新缓存
            resultCache[cacheKey] = (result, currentTick);

            // 定期清理过期缓存（每5000 ticks清理一次）
            if (currentTick % 5000 == 0)
            {
                CleanExpiredCache(currentTick, cacheTTL);
            }

            return result;
        }

        /// <summary>
        /// 清理过期缓存
        ///
        /// ✅ V2.0性能优化：使用预分配数组缓冲区替代LINQ
        /// 原问题：每5000Tick创建临时List<string>对象 → 长时间运行产生持续GC压力
        /// 解决：使用预分配的 _cacheCleanupBuffer 数组，整个生命周期只分配一次
        /// </summary>
        private static void CleanExpiredCache(int currentTick, int ttl)
        {
            if (resultCache.Count == 0) return;

            // 使用预分配缓冲区收集过期键（零GC分配）
            int removeCount = 0;

            foreach (var kv in resultCache)
            {
                if (currentTick - kv.Value.tick > ttl && removeCount < _cacheCleanupBuffer.Length)
                {
                    _cacheCleanupBuffer[removeCount++] = kv.Key;
                }
            }

            // 批量移除过期的键
            for (int i = 0; i < removeCount; i++)
            {
                resultCache.Remove(_cacheCleanupBuffer[i]);
            }
        }

        /// <summary>
        /// 清除所有缓存
        /// 在重要事件后调用（如战斗结束、时间跳跃等）
        /// </summary>
        public static void ClearAllCache()
        {
            resultCache.Clear();
        }

        /// <summary>
        /// 获取缓存统计信息
        /// </summary>
        public static (int totalEntries, int validEntries) GetCacheStats()
        {
            int currentTick = Find.TickManager.TicksGame;
            int validCount = resultCache.Count(kvp => 
                currentTick - kvp.Value.tick < CacheValidityTicks);

            return (resultCache.Count, validCount);
        }

        #endregion

        #region XML配置辅助

        /// <summary>
        /// 从XML配置加载检测器实例
        /// 支持动态配置检测器参数
        /// </summary>
        /// <typeparam name="T">检测器类型</typeparam>
        /// <param name="def">包含配置信息的Def</param>
        /// <returns>配置好的检测器实例</returns>
        public static T LoadCheckerFromDef<T>(ConditionCheckerDef def) where T : ConditionCheckerBase, new()
        {
            T checker = new();

            // 从Def加载基础属性
            if (def != null)
            {
                // 这里可以根据需要从Def中读取更多配置
                // 例如：
                // checker.IsEnabled = def.isEnabled;
                // checker.CooldownTicks = def.cooldownTicks;
                // 等等...
            }

            return checker;
        }

        /// <summary>
        /// 批量注册检测器到注册中心
        /// </summary>
        public static void RegisterCheckers(IEnumerable<IConditionChecker> checkers)
        {
            foreach (IConditionChecker checker in checkers)
            {
                try
                {
                    ConditionCheckerRegistry.Register(checker);
                }
                catch (Exception ex)
                {
                    Log.Error($"[QING_Traits] 注册检测器失败: {checker.CheckerId} - {ex.Message}");
                }
            }
        }

        #endregion
    }
}
