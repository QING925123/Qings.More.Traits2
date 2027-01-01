using System;
using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 尸体复苏延时队列管理器
    ///
    /// 【用途】通用奖励 CorpseRise 配置了 corpseRiseDelayTicks &gt; 0 时，
    /// 死亡不会立刻复苏，而是把「谁、按什么参数、什么时候站起来」记进这里，
    /// 由统一 Tick 调度器（60t 频段）到点后统一执行。
    ///
    /// 【为何必须做成 GameComponent】
    /// 1. 请求要跨 Tick 存活，普通静态字段在存档/读档后会丢失；
    /// 2. 尸体必须真实地躺在地上一段时间（玩家看得见），因此不能同步执行；
    /// 3. 项目约定：所有 Tick 驱动逻辑统一走 GameComponent_UnifiedTickScheduler，
    ///    不新增 GameComponentTick 入口，避免性能分散。
    ///
    /// 【零冲突】到点执行时统一走 QING_TraitRewardExecutor.DoCorpseRiseCore，
    /// 该方法内部会检查 corpse.InnerPawn == null —— 尸体若已被其它效果（复活、分裂、
    /// 第三方 Mod 的蹒跚者）消耗，则自动放弃，不会出现「凭空复活」。
    ///
    /// 【关键陷阱 · 严禁回退】永远不要用 pawn.Destroyed 判断「角色是否还有效」。
    /// 原版 Thing.Destroyed == (mapIndexOrState == -2 || mapIndexOrState == -3)，
    /// 而 Pawn.Kill 的时序是：SetDead → 生成尸体并落图 → base.Kill()
    /// （Thing.Kill → Destroy(KillFinalize)，把 mapIndexOrState 置为 -2）
    /// → 最后才调用 health.hediffSet.Notify_PawnDied（本组件的触发点）。
    /// 因此每个死亡角色的 pawn.Destroyed 恒为 true（它作为尸体/世界角色仍然有效）。
    /// 一旦用它做过滤，所有延时复苏请求都会在死亡后的第一个 60t 检查点被误删，
    /// 表现即为「复活 / 复活为蹒跚者完全没效果，且无任何报错」。
    /// 角色是否还能复苏，一律交给 corpse / corpse.InnerPawn 判断。
    /// </summary>
    public class GameComponent_QINGCorpseRiseManager : GameComponent
    {
        internal enum RequestIdentity
        {
            Legacy,
            Unrestricted,
            Bound
        }

        /// <summary>
        /// 单条待复苏请求（可存档记录）
        /// </summary>
        public class CorpseRiseRequest : IExposable
        {
            /// <summary>待复苏的角色（存档用引用，读档后自动重连）</summary>
            public Pawn pawn;

            /// <summary>复苏参数快照（配置拷贝，避免读档后依赖 DefDatabase 重新解析）</summary>
            public CorpseRiseParams parms;

            /// <summary>到期 Tick（绝对时间，非剩余时间）</summary>
            public int riseAtTick;

            internal RequestIdentity identity;
            internal Corpse originalCorpse;
            internal Hediff sourceHediff;

            // 旧版内置的延迟蹒跚者奖励仅尸变之躯使用，旧请求缺少尸体引用。
            internal bool IsLegacyShambler => identity == RequestIdentity.Legacy
                && parms?.mode == CorpseRiseMode.Shambler;

            public void ExposeData()
            {
                Scribe_References.Look(ref pawn, "pawn");
                Scribe_Deep.Look(ref parms, "parms");
                Scribe_Values.Look(ref riseAtTick, "riseAtTick", 0);
                Scribe_Values.Look(ref identity, "identity", RequestIdentity.Legacy);
                Scribe_References.Look(ref originalCorpse, "originalCorpse");
                Scribe_References.Look(ref sourceHediff, "sourceHediff");
            }
        }

        /// <summary>待处理请求列表（绝对到期 Tick + 每 60t 检查一次）</summary>
        private List<CorpseRiseRequest> pendingRequests = [];

        /// <summary>单个请求的最长等待时间：超过则丢弃，避免尸体永远躺在地上占内存</summary>
        private const int RequestTimeoutTicks = 60000;

        public GameComponent_QINGCorpseRiseManager(Game game) { }

        /// <summary>
        /// 登记一条延时复苏请求（由通用奖励执行器调用）
        /// </summary>
        /// <param name="pawn">死亡的（即将复苏的）角色</param>
        /// <param name="parms">复苏参数</param>
        /// <param name="delayTicks">延时 tick 数（60t ≈ 1 秒游戏时间）</param>
        public static void Enqueue(Pawn pawn, CorpseRiseParams parms, int delayTicks)
        {
            if (pawn == null || parms == null) return;

            GameComponent_QINGCorpseRiseManager component = Current.Game?.GetComponent<GameComponent_QINGCorpseRiseManager>();
            if (component == null)
            {
                // 极端情况（无游戏实例）：退化为立即执行，保证功能不丢
                QING_TraitRewardExecutor.DoCorpseRise(pawn, parms);
                return;
            }

            component.pendingRequests.Add(new CorpseRiseRequest
            {
                pawn = pawn,
                parms = parms,
                identity = RequestIdentity.Unrestricted,
                riseAtTick = GenTicks.TicksGame + (delayTicks > 0 ? delayTicks : 0)
            });
        }

        internal static void EnqueueBound(Pawn pawn, TraitRewardConfig reward, Hediff source)
        {
            var component = Current.Game?.GetComponent<GameComponent_QINGCorpseRiseManager>();
            Corpse corpse = pawn.Dead ? pawn.Corpse : null;
            if (component == null || corpse == null || corpse.Destroyed || corpse.InnerPawn != pawn)
                return;

            foreach (var request in component.pendingRequests)
                if (request?.originalCorpse == corpse && request.sourceHediff == source)
                    return;

            component.pendingRequests.Add(new CorpseRiseRequest
            {
                pawn = pawn,
                parms = CorpseRiseParams.FromConfig(reward),
                riseAtTick = GenTicks.TicksGame + reward.corpseRiseDelayTicks,
                identity = RequestIdentity.Bound,
                originalCorpse = corpse,
                sourceHediff = source
            });
        }

        /// <summary>
        /// 统一 Tick 调度器入口（60t 一次，由 GameComponent_UnifiedTickScheduler 调用）
        /// </summary>
        public static void DoTick()
        {
            Current.Game?.GetComponent<GameComponent_QINGCorpseRiseManager>()?.TickInternal();
        }

        /// <summary>
        /// 处理到点的复苏请求（倒序遍历，便于安全移除）
        /// </summary>
        private void TickInternal()
        {
            cutoff = GenTicks.TicksGame;
            cursor = pendingRequests.Count - 1;
            ContinueDue();
        }

        // 倒序游标跳过已重试的请求和本轮追加项。按剩余刻数限制单刻尝试次数。
        private int cutoff;
        private int cursor = -1;
        internal bool HasContinuation => cursor >= 0;
        internal void ContinueDue()
        {
            if (cursor < 0) return;
            int attempts = 0, invalidRun = 0;
            int now = GenTicks.TicksGame;
            int remaining = System.Math.Max(1, 60 - (now - cutoff));
            int budget = 1 + cursor / remaining;
            while (cursor >= 0 && attempts < budget)
            {
                int i = cursor--;
                CorpseRiseRequest request = pendingRequests[i];
                // 不检查 pawn.Destroyed：被 Kill 的角色仍然可以借尸复苏。
                Pawn pawn = request?.pawn;
                Corpse corpse = pawn != null && pawn.Dead ? pawn.Corpse : null;
                bool bound = request?.identity == RequestIdentity.Bound;
                var source = request?.sourceHediff;
                if (corpse == null || corpse.Destroyed || corpse.InnerPawn != pawn || request.parms == null
                    || request.IsLegacyShambler
                    || (bound && (corpse != request.originalCorpse || source == null
                        || pawn.health.hediffSet?.hediffs.Contains(source) != true
                        || source.TryGetComp<HediffComp_TraitSource>()?.HasActiveSource() == false)))
                {
                    ++invalidRun;
                    continue;
                }

                // 一串无效请求只移动一次尾部。进入任何复苏回调前先提交，回调追加的项目留给下一轮。
                if (invalidRun > 0)
                {
                    RemoveInvalid(i + 1, invalidRun);
                    invalidRun = 0;
                }

                // ② 未到点：继续等
                if (cutoff < request.riseAtTick) continue;

                // ③ 到点执行：成功即移除；失败则保留重试，但超过上限就丢弃
                PerfMonitor.Add(PerfCounter.RiseDue);
                PerfMonitor.Maximum(PerfCounter.RisePeak, ++attempts);
                if (cutoff - request.riseAtTick > RequestTimeoutTicks)
                {
                    PerfMonitor.Add(PerfCounter.RiseTimeout);
                    pendingRequests.RemoveAt(i);
                    continue;
                }

                bool handled;
                var manager = bound ? source.TryGetComp<HediffComp_DeathEffectManager>() : null;
                var trait = manager?.FindSourceTrait(pawn);
                try
                {
                    handled = QING_TraitRewardExecutor.DoCorpseRiseCore(pawn, request.parms, corpse, bound);
                }
                catch (Exception ex) when (bound)
                {
                    // 原版回调异常后不可安全重放，避免下一轮对已部分转化的尸体再次执行。
                    LogUtil.Error($"[CorpseRise] 转化失败，取消请求：{ex}");
                    pendingRequests.RemoveAt(i);
                    continue;
                }

                if (!handled)
                {
                    PerfMonitor.Add(PerfCounter.RiseRetry);
                    continue;
                }

                pendingRequests.RemoveAt(i);
                manager?.FinishDeferredRise(pawn, trait);
            }
            if (invalidRun > 0) RemoveInvalid(cursor + 1, invalidRun);
        }

        private void RemoveInvalid(int start, int count)
        {
            pendingRequests.RemoveRange(start, count);
            PerfMonitor.Add(PerfCounter.RiseInvalid, count);
        }

        /// <summary>
        /// 存档读写
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref cursor, "riseCursor", -1);
            Scribe_Values.Look(ref cutoff, "riseCutoff", 0);
            Scribe_Collections.Look(ref pendingRequests, "pendingRequests", LookMode.Deep);

            // 读档后列表可能为 null（老存档没有这个字段），补一个空表
            pendingRequests ??= [];

            // 加载阶段先做一次快速清理，避免无效请求堆积。
            // 【重要】只丢空引用；不可用 pawn.Destroyed 过滤（原因见类注释：
            // 死亡角色 Destroyed 恒为 true，会把有效请求在读档瞬间全部清空）。
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                cursor = System.Math.Min(cursor, pendingRequests.Count - 1);
                int kept = 0, originalCursor = cursor;
                for (int i = 0; i < pendingRequests.Count; i++)
                {
                    var request = pendingRequests[i];
                    if (request?.pawn == null || request.IsLegacyShambler)
                    {
                        if (request?.IsLegacyShambler == true && Qing_Mod.Settings?.ShowDebugLog == true)
                            LogUtil.Message("[CorpseRise] 取消旧版蹒跚者请求，存档中没有原尸体标识。");
                        if (i <= originalCursor) --cursor;
                        continue;
                    }
                    if (kept != i) pendingRequests[kept] = request;
                    ++kept;
                }
                if (kept < pendingRequests.Count) pendingRequests.RemoveRange(kept, pendingRequests.Count - kept);
            }
        }
    }
}
