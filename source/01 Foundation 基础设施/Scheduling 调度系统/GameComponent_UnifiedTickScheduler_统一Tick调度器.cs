using System;
using System.Collections.Generic;
using Verse;
using QING_Traits.Components;
using QING_Traits.ConditionCheckers;
using QING_Traits.EventSystem;

namespace QING_Traits
{
    /// <summary>
    /// 统一Tick调度器 — 全项目唯一的 GameComponentTick 入口
    ///
    /// 核心设计：
    /// 1. 所有周期性任务通过 Register(interval, action) 注册到此调度器
    /// 2. 调度器按间隔分组，使用 GenTicks.IsTickInterval 判断是否触发
    /// 3. 桶内不设 IsBucketFrame 筛选 —— per-Pawn 的逻辑在回调内部用 IsHashIntervalTick 错峰
    /// 4. per-Game 的逻辑（如缓存清理）不需要错峰，直接执行
    ///
    /// 注册时机：
    /// - 在 StartedNewGame / LoadedGame 中完成所有注册（此时其他 GameComponent 已就绪）
    /// - 不使用 [StaticConstructorOnStartup]，因为那时 Game 可能未初始化
    ///
    /// 性能优化（v2 — 桶数组）：
    /// - 注册完成后将字典转换为扁平数组，消除 foreach 字典枚举器的 GC 分配
    /// - 每帧用 for 循环遍历数组，零分配
    /// </summary>
    public class GameComponent_UnifiedTickScheduler : GameComponent
    {
        /// <summary>
        /// 按间隔分组的回调注册表（注册阶段使用）
        /// </summary>
        private readonly Dictionary<int, List<PendingTask>> tickGroups = [];

        /// <summary>
        /// 扁平化的任务数组（Tick阶段使用，零分配遍历）
        /// 注册完成后由 BuildBuckets 填充
        /// </summary>
        private TickTask[] _tasks = [];
        private GameComponent_QINGBoltStrikeManager boltManager;
        private GameComponent_QINGCorpseRiseManager riseManager;

        /// <summary>
        /// 是否已完成初始化注册
        /// </summary>
        private bool registrationsDone = false;

        /// <summary>
        /// 桶数组是否已固化（BuildBuckets 之后为 true）
        /// 用于把「初始化后仍调用 Register」这种静默失败变成显式警告
        /// </summary>
        private bool bucketsBuilt = false;

        /// <summary>
        /// 注册阶段的待编译任务。PhaseOffset 为 -1 表示未指定相位，构建时自动均分。
        /// </summary>
        private struct PendingTask
        {
            public Action Action;
            public PerfModule SampleModule;
            public int PhaseOffset;
        }

        /// <summary>
        /// 运行期任务：只比较 NextTick，到点才执行，不再每 tick 对每个间隔做取模。
        /// </summary>
        private struct TickTask
        {
            public Action Action;
            public PerfModule SampleModule;
            public int Interval;
            public int NextTick;
        }

        #region 构造函数

        public GameComponent_UnifiedTickScheduler()
        {
        }

        public GameComponent_UnifiedTickScheduler(Game _)
        {
        }

        #endregion

        #region 公开注册接口

        /// <summary>
        /// 注册一个周期性回调任务
        /// </summary>
        /// <param name="intervalTicks">触发间隔（游戏Tick数），如60=1秒, 250=约4秒, 2500=约42秒, 60000=1游戏天</param>
        /// <param name="action">要执行的回调</param>
        /// <param name="phaseOffsetTicks">
        /// 相位偏移（0 ~ intervalTicks-1）。同间隔的多个任务会错开到不同游戏刻执行，
        /// 避免同一 tick 集中爆发；传 -1（默认）时在同间隔内自动均分。
        /// </param>
        public static void Register(int intervalTicks, Action action, int phaseOffsetTicks = -1)
            => Register(intervalTicks, action, phaseOffsetTicks, PerfModule.Count);

        internal static void Register(int intervalTicks, Action action, int phaseOffsetTicks, PerfModule sampleModule)
        {
            if (intervalTicks <= 0 || action == null) return;

            var scheduler = Current.Game?.GetComponent<GameComponent_UnifiedTickScheduler>();
            if (scheduler == null) return;

            // 【防御】BuildBuckets 之后调度只读扁平数组，此时再写入字典不会被 tick 看到。
            // 旧实现默默接受、什么都不发生，调用方（尤其后续新增的子系统）会误以为注册成功。
            // 现改为明确拒绝并打警告：注册契约是「必须在 StartedNewGame/LoadedGame 的
            // PerformRegistrations 阶段完成」，超出时机的调用是真 bug，必须暴露出来。
            if (scheduler.bucketsBuilt)
            {
                LogUtil.Warning(
                    $"[UnifiedTickScheduler] 拒绝后期注册：间隔 {intervalTicks}t 的任务 "
                    + $"({action.Method.DeclaringType?.Name}.{action.Method.Name}) 在桶数组固化后才注册，"
                    + "不会被执行。请把它挪进 PerformRegistrations()。");
                return;
            }

            if (!scheduler.tickGroups.TryGetValue(intervalTicks, out var list))
            {
                list = [];
                scheduler.tickGroups[intervalTicks] = list;
            }

            // 显式相位归一到 [0, intervalTicks)；-1 保留给自动均分。
            int normalizedPhase = phaseOffsetTicks < 0
                ? -1
                : ((phaseOffsetTicks % intervalTicks) + intervalTicks) % intervalTicks;
            list.Add(new PendingTask { Action = action, PhaseOffset = normalizedPhase, SampleModule = sampleModule });
        }

        #endregion

        #region 生命周期

        public override void StartedNewGame()
        {
            base.StartedNewGame();
            PerformRegistrations();
        }

        public override void LoadedGame()
        {
            base.LoadedGame();
            PerformRegistrations();
        }

        /// <summary>
        /// 在此完成所有子系统的注册
        /// 此时其他 GameComponent 已通过 StartedNewGame/LoadedGame 完成初始化
        /// </summary>
        private void PerformRegistrations()
        {
            if (registrationsDone) return;
            registrationsDone = true;

            // 采样只属于本局；新建游戏或读档后不沿用上一局的时间轴和开关。
            PerfMonitor.Enabled = false;
            PerfMonitor.Reset();

            // === 1t 频段（每 tick）===
            // 落雷排程器：队列为空时只做一次 Count 判断就返回，正常状态下无开销。
            // 必须走这里注册，因为 BuildBuckets() 在本方法末尾把字典固化成数组，
            // 之后外部再调 Register 不会被纳入调度。
            Register(1, GameComponent_QINGBoltStrikeManager.DoTick, -1, PerfModule.BoltTick);

            // === 15t 频段（0.25 秒）===
            // 影武者：维护虚影与静置力场的过期、闪烁和光环。只在选中角色的 Gizmo、落地与受击入口之外
            // 做一次轻量遍历；没有影武者时字典为空，直接返回。
            Register(15, GameComponent_QING_YWZManager.DoTick, 5);

            // 常规事件每 45 刻处理。生成期大队列独立分三段推进。
            Register(EventBus.Qing_EventBatchProcessor.BatchInterval, QING_Traits.EventBus.Qing_EventManager.DoTick, -1, PerfModule.EventBatch);

            // === 60t 频段（约1秒）===
            // TraitWorker 统一 Tick 分发（保留原 GameComponent_TraitWorkerTicker 的逻辑，但通过注册接入）
            // 同频段任务按 12t 间隔错峰，避免 5 个 60t 任务集中在同一 tick。
            Register(60, GameComponent_TraitWorkerTicker.DoTick, 0);
            // HediffExtension 环境缓存更新
            Register(60, GameComponent_HediffExtension.DoTick, 12);
            // ConditionChecker 的 EveryTick 检测（如有）和时段监控
            Register(60, GameComponent_ConditionChecker.DoTick60, 24, PerfModule.ConditionTick);
            // 尸体复苏延时队列（通用奖励 CorpseRise 的 corpseRiseDelayTicks &gt; 0 场景）
            Register(60, GameComponent_QINGCorpseRiseManager.DoTick, 36, PerfModule.CorpseRise);
            // 嗜读者阅读习惯（原 GameComponentTick 每 tick 取模，改由 60t 调度器精确驱动）
            Register(60, GameComponent_SDZ_Habit.DoTick, 48);

            // === 250t 频段（约4秒）===
            // 组件只自检自身。两张移动表独立错峰清理，避免每个持有者都扫描全表。
            Register(250, QING_HoverRegistry.PruneStaleEntries, 17);
            Register(250, QING_WaterStridingRegistry.PruneStaleEntries, 211);
            // 元气·活力光环
            Register(250, GameComponent_YQ_元气管理器.DoTick, 47, PerfModule.Vitality);
            Register(250, GameComponent_Tsundere.Sample, 131);
            // 相位 166 每天与复苏检查相遇 40 次。去重窗口由写入时的刻数决定，回收可错开一刻。
            Register(250, QING_Traits.EventBus.Qing_EventManager.DoCleanupCache, 167, PerfModule.EventCacheCleanup);

            // === 360t 频段（约6秒）===
            // 情绪辐振状态更新（原 UpdateInterval = 360）
            Register(360, GameComponent_QXFZManager.DoTick, -1, PerfModule.Emotion);

            // === 500t 频段（约8秒）===
            // 创伤应激管理器
            // 错开每 500 刻的创伤检查，避免与每 tick 的落雷检查叠在整数百刻上。
            Register(GameComponent_CSYJManager.CheckTicks, GameComponent_CSYJManager.DoTick, 137, PerfModule.Trauma);
            // 灵感触发器（per-config间隔内部自行判断）
            Register(500, GameComponent_InspirationTracker.DoTick, 250, PerfModule.Inspiration);

            // === 2000t 频段（约33秒）===
            // 角色标记的惰性清理：原先重写 GameComponentTick，每 tick 做一次
            // 「now - lastCleanupTick >= 2000」的减法比较才返回，实际每 2000t 才真正剔除一次。
            // 改为按 2000t 精确调度后，tick 路径上不再有任何比较开销。
            Register(2000, GameComponent_PawnMark.DoTick, 317, PerfModule.PawnMarkCleanup);
            // 触类旁通经验池的惰性清理：剔除空引用 / 已销毁 Pawn / 已摘掉该特性的角色。
            // 摘特性到池子消失之间最多 33 秒的窗口（见 GameComponent_QING_CLPTManager 类注释）。
            Register(2000, GameComponent_QING_CLPTManager.DoTick, 1000, PerfModule.ExperienceCleanup);

            // === 2500t 频段（约42秒，1游戏小时）===
            // 执念管理器
            Register(2500, GameComponent_BJ_执念管理器.DoTick, 709, PerfModule.ObsessionTick);
            // 条件检测器：冷却记录和受伤记录的定期清理
            // 【修复】此前 DoTick2500() 从未被注册，导致下列静态字典无界增长（内存泄漏）：
            //   - ConditionCheckerBase.cooldownRecords（每次 IsInCooldown 写入）
            //   - PawnRecentlyDamagedChecker.lastDamageRecords（每次受伤写入）
            Register(2500, GameComponent_ConditionChecker.DoTick2500, 1250, PerfModule.ConditionCleanup);

            // 1250 与灵感检查重合。结果只在写入当刻有效，延后清理不延长可读期。
            // 冷却和受伤记录会影响玩法，保持原相位。结果缓存仍由内部的每日门槛限频。
            Register(2500, ConditionCheckerBase.CleanupResultCache, 1253, PerfModule.ResultPrune);

            // === 5000t 频段（约8.3游戏小时）===
            // 羁绊系统全局扫描缓存（P0性能优化：所有羁绊共享一份扫描结果，从M×N²降为N）
            GlobalBondScanCache.RegisterToScheduler();
            // 注：RegisterToScheduler 内部已自行执行 Register(5000t, ...)
            // BondStageState 的清理不在这里做 —— 它已登记进 CacheRegistry（CacheScope.GameState，
            // ClearPriority 115），由 ClearAllCaches 统一覆盖，见 BondStageState.CacheManagerImpl

            // === 60000t 频段（1游戏天）===
            // 事件触发冷却原本每 60000 刻落在 40000，会与多个较小周期重叠；将其错开。
            // 两个清理任务分别位于 20000t / 40173t，与 0 点的 Daily 检测分离。
            Register(60000, PeriodicEventCooldownUtility.CleanupExpiredEntries, 20000, PerfModule.PeriodicCooldownCleanup);
            Register(60000, EventTriggerStateUtility.CleanupExpiredCooldowns, 40173, PerfModule.TriggerCooldownCleanup);
            // 【修复】Daily / Monthly / Quarterly 三档条件检测此前从未被注册。
            // GameComponent_ConditionChecker.DoTickDaily() 一直处于定义但无人调用的状态，
            // 导致 36 个内置检测器里 27 个 CheckFrequency.Daily 的检测器全部是死代码。
            // 该方法内部自带 60000 / 900000 / 3600000 三道间隔判断，故注册到最小公倍数
            // 频段 60000t 即可让三档各自按设计间隔触发。
            Register(60000, GameComponent_ConditionChecker.DoTickDaily, 0, PerfModule.ConditionDaily);

            if (Qing_Mod.Settings.ShowDebugLog)
            {
                LogUtil.Message($"[UnifiedTickScheduler] 注册完成，共 {tickGroups.Count} 个频段");
            }

            // 将字典转换为扁平数组，消除后续Tick阶段的GC分配
            BuildBuckets();
        }

        /// <summary>
        /// 将注册表字典转换为扁平数组
        /// 后续 GameComponentTick 中直接 for 循环遍历数组，零GC分配
        /// </summary>
        private void BuildBuckets()
        {
            int totalCount = 0;
            foreach (var kv in tickGroups)
            {
                totalCount += kv.Value.Count;
            }

            var tasks = new List<TickTask>(totalCount);
            int now = GenTicks.TicksGame;

            foreach (var kv in tickGroups)
            {
                int interval = kv.Key;
                List<PendingTask> pending = kv.Value;

                // 统计未指定相位的任务数量，让它们均匀铺满整个间隔
                int autoCount = 0;
                for (int i = 0; i < pending.Count; i++)
                {
                    if (pending[i].PhaseOffset < 0) autoCount++;
                }

                int autoIndex = 0;
                for (int i = 0; i < pending.Count; i++)
                {
                    PendingTask p = pending[i];
                    if (p.Action == null) continue;

                    int phase = p.PhaseOffset >= 0
                        ? p.PhaseOffset
                        : (int)((long)autoIndex++ * interval / autoCount);

                    // 首次触发对齐到 tick % interval == phase，而不是从注册时刻机械累加，
                    // 这样错峰位置稳定，不受读档时刻影响。
                    int remainder = now % interval;
                    int delta = phase - remainder;
                    if (delta < 0) delta += interval;

                    tasks.Add(new TickTask
                    {
                        Action = p.Action,
                        SampleModule = p.SampleModule,
                        Interval = interval,
                        NextTick = now + delta
                    });
                }
            }

            _tasks = tasks.ToArray();

            // 固化完成：此后 Register 一律拒绝并告警（见 Register 内的防御分支）
            bucketsBuilt = true;
        }

        #endregion

        #region 核心调度

        public override void GameComponentTick()
        {
            int taskCount = _tasks.Length;
            if (taskCount == 0) return;

            int now = GenTicks.TicksGame;
            using var sample = PerfMonitor.Measure(PerfModule.Scheduler);
            if ((riseManager ??= Current.Game?.GetComponent<GameComponent_QINGCorpseRiseManager>())?.HasContinuation == true)
            {
                using var slice = PerfMonitor.Measure(PerfModule.CorpseRise);
                try { riseManager.ContinueDue(); }
                catch (Exception ex) { LogUtil.Error($"[QING] 复苏续批异常 {ex}"); }
            }

            int callbacks = 0;
            // 遍历扁平任务数组，零GC分配；未到点的任务只做一次整数比较。
            for (int i = 0; i < taskCount; i++)
            {
                ref TickTask task = ref _tasks[i];
                if (now < task.NextTick) continue;
                if (task.SampleModule == PerfModule.BoltTick &&
                    (boltManager ??= Current.Game?.GetComponent<GameComponent_QINGBoltStrikeManager>()) is { HasTasks: false })
                {
                    task.NextTick = now + 1;
                    continue;
                }

                callbacks++;
                try
                {
                    using var callbackSample = PerfMonitor.Measure(task.SampleModule);
                    task.Action.Invoke();
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"[UnifiedTickScheduler] 间隔{task.Interval}t的任务执行异常: {ex}");
                }

                // 推进到下一个未来刻度。若游戏时间一次跨过多个周期（如读档/长时间卡顿），
                // 只补执行一次并直接对齐到未来，避免积压任务在同一 tick 连环爆发。
                int next = task.NextTick + task.Interval;
                if (next <= now)
                {
                    int missedPeriods = (now - next) / task.Interval + 1;
                    next += missedPeriods * task.Interval;
                }
                task.NextTick = next;
            }
            if (callbacks != 0)
            {
                PerfMonitor.Add(PerfCounter.SchedulerTasks, callbacks);
                PerfMonitor.RecordPeak(PerfCounter.SchedulerTaskPeak, callbacks);
            }
            if (EventBus.Qing_EventManager.CanAdvance)
            {
                try { EventBus.Qing_EventManager.Advance(); }
                catch (Exception ex) { LogUtil.Error($"[UnifiedTickScheduler] 提前分发异常 {ex}"); }
            }
        }

        #endregion
    }
}
