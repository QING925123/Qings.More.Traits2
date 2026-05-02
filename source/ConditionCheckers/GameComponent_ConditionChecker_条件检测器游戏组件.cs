using System.Collections.Generic;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 条件检测器游戏组件
    /// 负责定时触发检测和管理检测器生命周期
    /// </summary>
    /// <remarks>
    /// 构造函数
    /// </remarks>
    /// <param name="game">游戏实例</param>
    /// <remarks>
    /// 构造函数
    /// </remarks>
    /// <param name="game">游戏实例</param>
    public class GameComponent_ConditionChecker : GameComponent
    {
        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="game">游戏实例</param>
        public GameComponent_ConditionChecker(Game game)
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
        /// 检测结果缓存（用于调试）
        /// </summary>
        private readonly List<CheckResult> recentResults = [];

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
            customCheckTicks.Clear();
            recentResults.Clear();
        }

        /// <summary>
        /// 每刻执行
        /// </summary>
        public override void GameComponentTick()
        {
            base.GameComponentTick();

            if (Current.Game == null || Find.TickManager == null)
                return;

            int currentTick = Find.TickManager.TicksGame;

            // 每刻检测（性能敏感，慎用）
            CheckEveryTick();

            // 每日检测（60000 ticks）
            CheckDaily(currentTick);

            // 每月检测（900000 ticks）
            CheckMonthly(currentTick);

            // 每季度检测（3600000 ticks）
            CheckQuarterly(currentTick);

            // 自定义间隔检测
            CheckCustom(currentTick);

            // 定期清理冷却记录和事件记录（每小时）
            if (currentTick % 2500 == 0)
            {
                ConditionCheckerRegistry.CleanupCooldownRecords();
                PawnRecentlyDamagedChecker.CleanupExpiredRecords();
            }
        }

        /// <summary>
        /// 每刻检测
        /// </summary>
        private void CheckEveryTick()
        {
            var checkers = ConditionCheckerRegistry.GetCheckersByFrequency(CheckFrequency.EveryTick);
            if (checkers.Count == 0)
                return;

            foreach (var checker in checkers)
            {
                if (!checker.IsEnabled)
                    continue;

                var results = ConditionCheckerRegistry.CheckForAllPawns(checker.CheckerId);
                CacheResults(results);
            }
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

            var results = ConditionCheckerRegistry.CheckAll(CheckFrequency.Daily);
            CacheResults(results);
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

            var results = ConditionCheckerRegistry.CheckAll(CheckFrequency.Monthly);
            CacheResults(results);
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

            var results = ConditionCheckerRegistry.CheckAll(CheckFrequency.Quarterly);
            CacheResults(results);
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

                    var results = ConditionCheckerRegistry.CheckForAllPawns(checker.CheckerId);
                    CacheResults(results);
                }
            }
        }

        /// <summary>
        /// 缓存检测结果
        /// </summary>
        private void CacheResults(List<CheckResult> results)
        {
            if (results == null || results.Count == 0)
                return;

            recentResults.AddRange(results);

            // 限制缓存数量
            while (recentResults.Count > MaxCachedResults)
            {
                recentResults.RemoveAt(0);
            }
        }

        /// <summary>
        /// 获取最近的检测结果
        /// </summary>
        public List<CheckResult> GetRecentResults(int count = 20)
        {
            if (recentResults.Count <= count)
                return [.. recentResults];

            int startIndex = recentResults.Count - count;
            return recentResults.GetRange(startIndex, count);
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
