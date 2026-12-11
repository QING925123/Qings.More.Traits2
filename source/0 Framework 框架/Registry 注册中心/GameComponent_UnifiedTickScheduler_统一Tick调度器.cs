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
        private readonly Dictionary<int, List<Action>> tickGroups = [];

        /// <summary>
        /// 扁平化的桶数组（Tick阶段使用，零分配遍历）
        /// 注册完成后由 BuildBuckets 填充
        /// </summary>
        private TickBucket[] _buckets = [];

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
        /// 桶结构：间隔 + 该间隔的所有回调
        /// </summary>
        private struct TickBucket
        {
            public int Interval;
            public Action[] Actions;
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
        public static void Register(int intervalTicks, Action action)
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
            list.Add(action);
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

            // === 1t 频段（每 tick）===
            // 落雷排程器：队列为空时只做一次 Count 判断就返回，正常状态下无开销。
            // 必须走这里注册，因为 BuildBuckets() 在本方法末尾把字典固化成数组，
            // 之后外部再调 Register 不会被纳入调度。
            Register(1, GameComponent_QINGBoltStrikeManager.DoTick);

            // === 30t 频段（0.5 秒）===
            // 语义事件总线：原先由 Qing_EventManager.GameComponentTick 每 tick 驱动，
            // 而 Qing_EventBatchProcessor.ProcessBatch 内部自带 batchInterval=30 的门控，
            // 所以「每 tick 调用 + 内部 30t 门控」和「每 30t 精确调用」完全等价 ——
            // 后者省掉了 tick 路径上 29/30 次的空方法调用。
            // 注意：该类内原本还有 IsTickInterval(250) 的缓存清理，那是全局 tick 取模，
            // 挪到 30t 频段后会变成 750t 才命中一次，因此它被拆成独立的 DoCleanupCache 注册。
            Register(30, QING_Traits.EventBus.Qing_EventManager.DoTick);

            // === 60t 频段（约1秒）===
            // TraitWorker 统一 Tick 分发（保留原 GameComponent_TraitWorkerTicker 的逻辑，但通过注册接入）
            Register(60, GameComponent_TraitWorkerTicker.DoTick);
            // HediffExtension 环境缓存更新
            Register(60, GameComponent_HediffExtension.DoTick);
            // ConditionChecker 的 EveryTick 检测（如有）和时段监控
            Register(60, GameComponent_ConditionChecker.DoTick60);
            // 尸体复苏延时队列（通用奖励 CorpseRise 的 corpseRiseDelayTicks &gt; 0 场景）
            Register(60, GameComponent_QINGCorpseRiseManager.DoTick);

            // === 250t 频段（约4秒）===
            // 元气·活力光环
            Register(250, GameComponent_YQ_元气管理器.DoTick);
            // 任务追踪器：原本重写 WorldComponentTick，由 World.WorldTick 每 tick 驱动，
            // 是项目里唯一「每 tick 做 O(n) 遍历」的地方，且 questRecords 只增不减
            // （RecordQuest 的 duration 是 999 天，过期分支永不成立）。
            // 记录内容是「剩余 tick 数」，按 250 步长递减与原语义完全等价。
            Register(250, GameComponent_QuestTracker.DoTick);
            // 语义事件总线的缓存清理（原先混在 GameComponentTick 里用 IsTickInterval(250) 判断）
            Register(250, QING_Traits.EventBus.Qing_EventManager.DoCleanupCache);

            // === 360t 频段（约6秒）===
            // 情绪辐振状态更新（原 UpdateInterval = 360）
            Register(360, GameComponent_QXFZManager.DoTick);

            // === 500t 频段（约8秒）===
            // 创伤应激管理器
            Register(500, GameComponent_CSYJManager.DoTick);
            // 灵感触发器（per-config间隔内部自行判断）
            Register(500, GameComponent_InspirationTracker.DoTick);

            // === 2000t 频段（约33秒）===
            // 角色标记的惰性清理：原先重写 GameComponentTick，每 tick 做一次
            // 「now - lastCleanupTick >= 2000」的减法比较才返回，实际每 2000t 才真正剔除一次。
            // 改为按 2000t 精确调度后，tick 路径上不再有任何比较开销。
            Register(2000, GameComponent_PawnMark.DoTick);
            // 触类旁通经验池的惰性清理：剔除空引用 / 已销毁 Pawn / 已摘掉该特性的角色。
            // 摘特性到池子消失之间最多 33 秒的窗口（见 GameComponent_QING_CLPTManager 类注释）。
            Register(2000, GameComponent_QING_CLPTManager.DoTick);

            // === 2500t 频段（约42秒，1游戏小时）===
            // 执念管理器
            Register(2500, GameComponent_BJ_执念管理器.DoTick);
            // 条件检测器：冷却记录 / 受伤记录 / 结果缓存 的定期清理
            // 【修复】此前 DoTick2500() 从未被注册，导致下列静态字典无界增长（内存泄漏）：
            //   - ConditionCheckerBase.cooldownRecords（每次 IsInCooldown 写入）
            //   - PawnRecentlyDamagedChecker.lastDamageRecords（每次受伤写入）
            Register(2500, GameComponent_ConditionChecker.DoTick2500);

            // === 5000t 频段（约8.3游戏小时）===
            // 羁绊系统全局扫描缓存（P0性能优化：所有羁绊共享一份扫描结果，从M×N²降为N）
            GlobalBondScanCache.RegisterToScheduler();
            // 注：RegisterToScheduler 内部已自行执行 Register(5000t, ...)
            // BondStageState 的清理不在这里做 —— 它已登记进 CacheRegistry（CacheScope.GameState，
            // ClearPriority 115），由 ClearAllCaches 统一覆盖，见 BondStageState.CacheManagerImpl

            // === 60000t 频段（1游戏天）===
            // 冷却记录清理（PeriodicEventCooldown 过期条目清理）
            Register(60000, PeriodicEventCooldownUtility.CleanupExpiredEntries);
            // 事件触发框架：冷却记录清理（EventTriggerState 过期条目清理）
            Register(60000, EventTriggerStateUtility.CleanupExpiredCooldowns);
            // 【修复】Daily / Monthly / Quarterly 三档条件检测此前从未被注册。
            // GameComponent_ConditionChecker.DoTickDaily() 一直处于定义但无人调用的状态，
            // 导致 36 个内置检测器里 27 个 CheckFrequency.Daily 的检测器全部是死代码。
            // 该方法内部自带 60000 / 900000 / 3600000 三道间隔判断，故注册到最小公倍数
            // 频段 60000t 即可让三档各自按设计间隔触发。
            Register(60000, GameComponent_ConditionChecker.DoTickDaily);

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
            _buckets = new TickBucket[tickGroups.Count];
            int index = 0;
            foreach (var kv in tickGroups)
            {
                _buckets[index++] = new TickBucket
                {
                    Interval = kv.Key,
                    Actions = [.. kv.Value]
                };
            }

            // 固化完成：此后 Register 一律拒绝并告警（见 Register 内的防御分支）
            bucketsBuilt = true;
        }

        #endregion

        #region 核心调度

        public override void GameComponentTick()
        {
            int bucketCount = _buckets.Length;
            if (bucketCount == 0) return;

            // 遍历扁平桶数组，零GC分配
            for (int b = 0; b < bucketCount; b++)
            {
                int interval = _buckets[b].Interval;

                // 使用 GenTicks.IsTickInterval 判断该频段是否应该触发
                if (!GenTicks.IsTickInterval(interval)) continue;

                Action[] actions = _buckets[b].Actions;
                for (int i = 0; i < actions.Length; i++)
                {
                    try
                    {
                        actions[i]?.Invoke();
                    }
                    catch (Exception ex)
                    {
                        LogUtil.Error($"[UnifiedTickScheduler] 间隔{interval}t的任务执行异常: {ex}");
                    }
                }
            }
        }

        #endregion
    }
}
