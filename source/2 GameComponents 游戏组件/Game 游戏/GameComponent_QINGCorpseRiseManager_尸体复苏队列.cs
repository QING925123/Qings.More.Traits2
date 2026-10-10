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
    /// 【零冲突】到点执行时统一走 QING_TraitRewardExecutor.DoCorpseRise，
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

            public void ExposeData()
            {
                Scribe_References.Look(ref pawn, "pawn");
                Scribe_Deep.Look(ref parms, "parms");
                Scribe_Values.Look(ref riseAtTick, "riseAtTick", 0);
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
                riseAtTick = GenTicks.TicksGame + (delayTicks > 0 ? delayTicks : 0)
            });

            if (Qing_Mod.Settings?.ShowDebugLog == true)
                LogUtil.Message($"[CorpseRise] 已登记延时复苏：{pawn.LabelShort}，{delayTicks}t 后（≈{delayTicks / 60f:F1}秒）");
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
            if (pendingRequests.Count == 0) return;

            int now = GenTicks.TicksGame;
            for (int i = pendingRequests.Count - 1; i >= 0; i--)
            {
                CorpseRiseRequest request = pendingRequests[i];
                if (request == null)
                {
                    pendingRequests.RemoveAt(i);
                    continue;
                }

                // ① 失效清理：角色引用为空 / 已经复活（不再 Dead）→ 直接移除
                // 【重要】此处绝不能判定 request.pawn.Destroyed！
                // 死亡角色在 Thing 语义下 Destroyed 恒为 true（见类注释），
                // 用它过滤会把每一条待复苏请求在第一个 60t 检查点误删。
                // 角色是否还有效，交给下面的「尸体是唯一资源」检查来判断。
                if (request.pawn == null || !request.pawn.Dead)
                {
                    pendingRequests.RemoveAt(i);
                    continue;
                }

                Corpse corpse = request.pawn.Corpse;
                if (corpse == null || corpse.Destroyed || corpse.InnerPawn == null)
                {
                    // 尸体已被其它效果消耗（零冲突：谁先动手谁生效）
                    pendingRequests.RemoveAt(i);
                    continue;
                }

                // ② 未到点：继续等
                if (now < request.riseAtTick) continue;

                // ③ 到点执行：成功即移除；失败则保留重试，但超过上限就丢弃
                bool handled = QING_TraitRewardExecutor.DoCorpseRise(request.pawn, request.parms);
                if (handled || now - request.riseAtTick > RequestTimeoutTicks)
                {
                    pendingRequests.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// 存档读写
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref pendingRequests, "pendingRequests", LookMode.Deep);

            // 读档后列表可能为 null（老存档没有这个字段），补一个空表
            pendingRequests ??= [];

            // 加载阶段先做一次快速清理，避免无效请求堆积。
            // 【重要】只丢空引用；不可用 pawn.Destroyed 过滤（原因见类注释：
            // 死亡角色 Destroyed 恒为 true，会把有效请求在读档瞬间全部清空）。
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                pendingRequests.RemoveAll(r => r == null || r.pawn == null);
            }
        }
    }
}
