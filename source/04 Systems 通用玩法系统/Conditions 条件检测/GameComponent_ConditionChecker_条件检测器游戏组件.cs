using System.Collections.Generic;
using Verse;
using System.Linq;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 条件检测器游戏组件
    /// 负责定时触发检测和管理检测器生命周期
    /// </summary>
    public class GameComponent_ConditionChecker : GameComponent
    {
        public GameComponent_ConditionChecker()
        {
        }

        public GameComponent_ConditionChecker(Game _)
        {
        }

        /// <summary>
        /// 单例实例
        /// </summary>
        public static GameComponent_ConditionChecker Instance
        {
            get
            {
                if (Current.Game == null)
                    return null;
                return Current.Game.GetComponent<GameComponent_ConditionChecker>();
            }
        }

        /// <summary>
        /// 上次每日检测时间
        /// </summary>
        private int lastDailyCheckTick = 0;

        /// <summary>
        /// 上次每月检测时间
        /// </summary>
        private int lastMonthlyCheckTick = 0;

        /// <summary>
        /// 上次每季度检测时间
        /// </summary>
        private int lastQuarterlyCheckTick = 0;

        /// <summary>
        /// 自定义检测器上次检测时间：CheckerId -> LastTick
        /// </summary>
        private Dictionary<string, int> customCheckTicks = [];

        /// <summary>
        /// 上次时段监控时间
        /// </summary>
        private int lastTimeOfDayMonitorTick = 0;

        /// <summary>
        /// 上次输出 EveryTick 性能警告的时间。
        /// 调度器相位错峰后不能再依赖 TicksGame % 60000 == 0，改用差值计时。
        /// </summary>
        private int lastHighFrequencyWarningTick = 0;

        /// <summary>
        /// 检测结果缓存（用于调试）
        /// 性能优化：使用Queue<T>替代List<T>
        /// - Enqueue/Dequeue: O(1) 操作
        /// - 原List.RemoveAt(0): O(n) 需要移动所有后续元素
        /// </summary>
        private readonly Queue<CheckResult> recentResults = new(MaxCachedResults);

        /// <summary>
        /// 最大缓存结果数量
        /// </summary>
        private const int MaxCachedResults = 100;

        /// <summary>
        /// 游戏开始时初始化
        /// </summary>
        public override void StartedNewGame()
        {
            base.StartedNewGame();
            Initialize();
        }

        /// <summary>
        /// 加载存档时初始化
        /// </summary>
        public override void LoadedGame()
        {
            base.LoadedGame();
            Initialize();
        }

        /// <summary>
        /// 初始化
        /// </summary>
        private void Initialize()
        {
            ConditionCheckerRegistry.Initialize();
            lastDailyCheckTick = Find.TickManager.TicksGame;
            lastMonthlyCheckTick = Find.TickManager.TicksGame;
            lastQuarterlyCheckTick = Find.TickManager.TicksGame;
            lastTimeOfDayMonitorTick = Find.TickManager.TicksGame;
            // 初始化时视为刚满一个警告周期，首次检测到 EveryTick 检测器即可立即提示。
            lastHighFrequencyWarningTick = Find.TickManager.TicksGame - 60000;
            customCheckTicks.Clear();
            recentResults.Clear();

            // 注册默认的时段检测器到事件桥接器
            var timeOfDayChecker = ConditionCheckerRegistry.GetChecker<PawnTimeOfDayChecker>("PawnTimeOfDay");
            if (timeOfDayChecker != null)
            {
                TimeOfDayEventBridge.Register(timeOfDayChecker);
                TimeOfDayEventBridge.ResetState();  // 重置缓存状态
            }
        }

        #region 统一调度器入口

        /// <summary>
        /// 由 UnifiedTickScheduler 每60tick调用
        /// 负责：EveryTick检测器 + 自定义间隔检测器 + 时段监控
        /// </summary>
        public static void DoTick60()
        {
            var instance = Instance;
            if (instance == null) return;

            int currentTick = Find.TickManager.TicksGame;

            // 高频检测（EveryTick 语义，实际每60t执行一次）
            // 重命名为 HighFrequency 以反映真实调用频率
            instance.CheckHighFrequency();

            // 自定义间隔检测器（内部自行判断间隔）
            instance.CheckCustom(currentTick);

            // 时段变化监控
            instance.MonitorTimeOfDay(currentTick);
        }

        /// <summary>
        /// 由 UnifiedTickScheduler 每2500tick（约1游戏小时）调用
        /// 负责：冷却与受伤记录清理。只读一刻的结果缓存由调度器另行错峰清理。
        /// </summary>
        public static void DoTick2500()
        {
            ConditionCheckerRegistry.CleanupCooldownRecords();
            PawnRecentlyDamagedChecker.CleanupExpiredRecords();
        }

        /// <summary>
        /// 由 UnifiedTickScheduler 每60000tick（约1游戏天）调用
        /// 负责：Daily/Monthly/Quarterly 条件检测
        /// </summary>
        public static void DoTickDaily()
        {
            var instance = Instance;
            if (instance == null) return;

            int currentTick = Find.TickManager.TicksGame;

            instance.CheckDaily(currentTick);
            instance.CheckMonthly(currentTick);
            instance.CheckQuarterly(currentTick);
        }

        #endregion

        /// <summary>
        /// 高频检测（每60tick执行一次，对应原 EveryTick 语义）
        /// ⚠️ 实际调用频率为60t一次，非真正的"每Tick"
        /// </summary>
        private void CheckHighFrequency()
        {
            var checkers = ConditionCheckerRegistry.GetCheckersByFrequency(CheckFrequency.EveryTick);
            if (checkers.Count == 0)
                return;

            // ✅ 性能防护：定期输出警告日志
            // 每1游戏日（60000 Tick）最多一次；用差值判断，兼容调度器错峰执行。
            int now = Find.TickManager.TicksGame;
            if (now - lastHighFrequencyWarningTick >= 60000)
            {
                lastHighFrequencyWarningTick = now;
                LogUtil.Warning(
                    $"[QING_Traits Performance] 检测到 {checkers.Count} 个EveryTick频率的条件检测器！\n" +
                    "这些检测器会每60Tick对所有Pawn执行检测（实际为每60tick一次），可能严重影响游戏性能。\n" +
                    "建议：\n" +
                    "1. 改用 EventDriven 频率（事件驱动，零开销）\n" +
                    "2. 或改用 Custom 频率并设置合理的检测间隔\n" +
                    "3. 确认是否真的需要每Tick检测\n\n" +
                    $"当前EveryTick检测器列表: {string.Join(", ", checkers.Select(c => c.CheckerId))}"
                );
            }

            foreach (var checker in checkers)
            {
                if (!checker.IsEnabled)
                    continue;

                RunBatch(null, checker.CheckerId);
            }
        }

        /// <summary>
        /// 时段变化监控
        /// 每60Tick检查一次时段状态变化（约1秒实时时间）
        /// 仅在切换瞬间触发事件，平时零开销
        /// </summary>
        private void MonitorTimeOfDay(int currentTick)
        {
            if (currentTick - lastTimeOfDayMonitorTick < TimeOfDayEventBridge.MONITOR_INTERVAL_TICKS)
                return;

            lastTimeOfDayMonitorTick = currentTick;
            TimeOfDayEventBridge.MonitorTick();
        }

        /// <summary>
        /// 每日检测
        /// </summary>
        private void CheckDaily(int currentTick)
        {
            // 60000 ticks = 1游戏日
            if (currentTick - lastDailyCheckTick < 60000)
                return;

            lastDailyCheckTick = currentTick;

            RunBatch(CheckFrequency.Daily, null);
        }

        /// <summary>
        /// 每月检测
        /// </summary>
        private void CheckMonthly(int currentTick)
        {
            // 900000 ticks = 15游戏日
            if (currentTick - lastMonthlyCheckTick < 900000)
                return;

            lastMonthlyCheckTick = currentTick;

            RunBatch(CheckFrequency.Monthly, null);
        }

        /// <summary>
        /// 每季度检测
        /// </summary>
        private void CheckQuarterly(int currentTick)
        {
            // 3600000 ticks = 60游戏日
            if (currentTick - lastQuarterlyCheckTick < 3600000)
                return;

            lastQuarterlyCheckTick = currentTick;

            RunBatch(CheckFrequency.Quarterly, null);
        }

        /// <summary>
        /// 自定义间隔检测
        /// </summary>
        private void CheckCustom(int currentTick)
        {
            var checkers = ConditionCheckerRegistry.GetCheckersByFrequency(CheckFrequency.Custom);
            if (checkers.Count == 0)
                return;

            foreach (var checker in checkers)
            {
                if (!checker.IsEnabled)
                    continue;

                // 获取上次检测时间
                if (!customCheckTicks.TryGetValue(checker.CheckerId, out int lastTick))
                {
                    lastTick = currentTick;
                    customCheckTicks[checker.CheckerId] = lastTick;
                }

                // 检查是否到达检测间隔
                if (currentTick - lastTick >= checker.CustomInterval)
                {
                    customCheckTicks[checker.CheckerId] = currentTick;

                    RunBatch(null, checker.CheckerId);
                }
            }
        }

        private List<CheckResult> freeResults;

        // 回调可嵌套触发另一批检测。完成整批后才写入历史队列，异常时不发布部分结果。
        private void RunBatch(CheckFrequency? frequency, string checkerId)
        {
            var results = freeResults ?? new List<CheckResult>();
            freeResults = null;
            try
            {
                ConditionCheckerRegistry.CollectBatch(frequency, checkerId, results);
                CacheResults(results);
            }
            finally
            {
                results.Clear();
                if (results.Capacity <= 8192) freeResults = results;
            }
        }

        /// <summary>
        /// 缓存检测结果
        /// 使用Queue实现O(1)的入队和出队操作
        /// </summary>
        private void CacheResults(List<CheckResult> results)
        {
            if (results == null || results.Count == 0)
                return;

            foreach (var result in results)
            {
                // 如果队列已满，移除最旧的记录（O(1)操作）
                if (recentResults.Count >= MaxCachedResults)
                {
                    recentResults.Dequeue();
                }

                // 添加新记录到队列尾部（O(1)操作）
                recentResults.Enqueue(result);
            }
        }

        /// <summary>
        /// 获取最近的检测结果
        /// 返回最新的count条记录（从队列末尾向前取）
        /// </summary>
        public List<CheckResult> GetRecentResults(int count = 20)
        {
            // 如果请求的数量大于等于队列中的数量，直接返回全部
            if (recentResults.Count <= count)
                return [.. recentResults];

            // 使用Skip跳过前面的旧记录，只保留最新的count条
            return [.. recentResults.Skip(recentResults.Count - count)];
        }

        /// <summary>
        /// 清空结果缓存
        /// </summary>
        public void ClearResults()
        {
            recentResults.Clear();
        }

        /// <summary>
        /// 保存和加载数据
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();

            Scribe_Values.Look(ref lastDailyCheckTick, "lastDailyCheckTick", 0);
            Scribe_Values.Look(ref lastMonthlyCheckTick, "lastMonthlyCheckTick", 0);
            Scribe_Values.Look(ref lastQuarterlyCheckTick, "lastQuarterlyCheckTick", 0);
            Scribe_Collections.Look(ref customCheckTicks, "customCheckTicks", LookMode.Value, LookMode.Value);
        }
    }
}
