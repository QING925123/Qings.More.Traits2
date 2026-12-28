using System.Collections.Generic;
using System.Linq;
using System.Threading;
using QING_Traits.EventSystem;
using QING_Traits;
using Verse;

namespace QING_Traits.EventBus
{
    /// <summary>
    /// 计数器语义事件 —— 「某个殖民者身上发生了一次可计数的事件」。
    ///
    /// 【设计意图（波次四 事件派发规范化）】
    /// 在这之前，13 个事件计数器补丁各自在方法体里手写「遍历 hediff → 找计数器组件 → 递增」，
    /// 同一份模板被抄了 11 遍。本事件把「识别语义」与「处理语义」拆开：
    /// 补丁只判断「发生了什么」（例如「有人吃了一口饭」），事件对象承载这一事实，
    /// 由 <see cref="PawnCounterEventHandler"/> 统一执行真正的计数动作。
    ///
    /// 【为什么不是一个 CounterType 一个事件类】
    /// 16 种计数器共享完全相同的处理逻辑（遍历 → 类型匹配 → 递增），
    /// 拆成 16 个事件类只会制造 16 份等价代码。用「一个事件 + 类型字段」表达，
    /// 新增计数器种类时只改数据、不改结构。
    ///
    /// 【⚠️ 关键约束：本事件绝不能走事件去重缓存】
    /// <c>Qing_EventManager.TriggerEvent</c> 会在 600 tick（10 秒）内把相同去重键的事件视为重复并丢弃，
    /// 而计数器事件**每一次都必须计入**（同一 tick 内连着吃两口饭就该计两次）。
    /// 因此派发方必须使用 <c>TriggerEventImmediately</c>（统一入口为
    /// <see cref="Qing_EventDispatch.NotifyCounter"/>）。
    /// 为防误用，<see cref="GetDeduplicationKey"/> 特意拼入了自增序号，
    /// 即便有人错用 <c>TriggerEvent</c> 也不会被去重吞掉计数。
    /// </summary>
    public class PawnCounterEvent : IGameEvent
    {
        /// <summary>
        /// 全局自增序号 —— 保证同一 tick 内发生的多次同类计数事件也拥有互不相同的去重键。
        /// 使用 <see cref="Interlocked"/> 递增，即使在非预期的高并发场景下也不会重号。
        /// </summary>
        private static long sequenceCounter;

        /// <summary>
        /// 构造一次计数事件。
        /// </summary>
        /// <param name="pawn">发生事件的殖民者（计数器持有者）</param>
        /// <param name="counterType">事件对应的计数器类型</param>
        /// <param name="delta">本次递增的数值，默认 1（Damage 类可能传入实际伤害值）</param>
        /// <param name="victim">击杀类事件的目标，仅 <see cref="CounterType.Kill"/> 需要，用于白名单/黑名单过滤</param>
        public PawnCounterEvent(Pawn pawn, CounterType counterType, float delta = 1f, Pawn victim = null)
        {
            Pawn = pawn;
            CounterType = counterType;
            Delta = delta;
            Victim = victim;
        }

        /// <summary>发生事件的殖民者（计数器持有者）</summary>
        public Pawn Pawn { get; }

        /// <summary>本次事件对应的计数器类型</summary>
        public CounterType CounterType { get; }

        /// <summary>本次递增的数值</summary>
        public float Delta { get; }

        /// <summary>击杀类事件的目标（其他类型为 null）</summary>
        public Pawn Victim { get; }

        /// <summary>
        /// 去重键 —— 实现 <see cref="IGameEvent"/> 接口所必需。
        /// 拼入 tick 与自增序号，使每次调用都得到唯一值：
        /// 这样即使被错误地送进 <c>TriggerEvent</c> 的去重缓存，也不会丢失任何一次计数。
        /// </summary>
        public EventKey GetDeduplicationKey()
        {
            long seq = Interlocked.Increment(ref sequenceCounter);
            return new EventKey(EventKey.KindPawnCounter, Pawn?.ThingID, $"{CounterType}_{GenTicks.TicksGame}_{seq}");
        }
    }

    /// <summary>
    /// 计数器事件处理器 —— 事件总线上的唯一计数执行者。
    ///
    /// 由 <c>Qing_EventManager.FinalizeInit</c> 注册，接收 <see cref="PawnCounterEvent"/> 并执行计数。
    /// 具体的遍历逻辑放在静态方法 <see cref="ApplyCounter"/> 中，
    /// 这样事件总线的降级路径（总线未就绪时）可以直接复用同一份逻辑，不会出现两套行为。
    /// </summary>
    public class PawnCounterEventHandler : IEventHandler
    {
        /// <summary>
        /// 事件入口：把计数事件转换成一次实际的计数器递增。
        /// </summary>
        public void HandleEvent(IGameEvent gameEvent)
        {
            // 总线会把事件派发给所有注册过的处理器，因此必须自行甄别类型
            if (gameEvent is not PawnCounterEvent counterEvent)
                return;

            ApplyCounter(counterEvent.Pawn, counterEvent.CounterType, counterEvent.Delta, counterEvent.Victim);
        }

        /// <summary>仅在配置了相应成果计数器时检查持有者，避免常规制作扫描角色。</summary>
        internal static bool HasResultCounter(Pawn pawn, CounterType type)
        {
            if (pawn?.health?.hediffSet == null) return false;
            foreach (var counter in Qing_EventCounterCache.GetCounters(pawn))
            {
                var props = counter?.Props;
                if (props?.counterType != type) continue;
                if (type == CounterType.Craft ? props.craftResult != null : props.tradeResult != null) return true;
            }
            return false;
        }

        internal static void ApplyResult(Pawn pawn, CounterType type, in CraftOutcome craft, TradeLine[] trade)
        {
            if (pawn?.health?.hediffSet == null) return;
            foreach (var counter in Qing_EventCounterCache.GetCounters(pawn))
            {
                var props = counter?.Props;
                if (props?.counterType != type || props.craftResult != null && props.tradeResult != null) continue;
                int units = type == CounterType.Craft
                    ? props.craftResult?.Units(craft) ?? 0
                    : props.tradeResult?.Units(trade) ?? 0;
                if (units > 0) counter.AdvanceCounter(1, units);
            }
        }

        /// <summary>
        /// 对指定殖民者施加一次计数器递增（从原 11 处补丁方法体提取的统一实现）。
        ///
        /// 行为与改造前逐条保持一致：
        /// 遍历该 Pawn 身上所有事件计数器组件，找出 counterType 匹配的那些，
        /// 击杀类额外做目标过滤，最后逐个调用 <c>OnEventTriggered</c>。
        ///
        /// 【性能改造（计数器查找缓存）】
        /// 原实现每次都要 SafeGetHediffs().ToList() 复制一份 hediff 快照，
        /// 再对每个 hediff 调一次 TryGetComp（其内部还要遍历该 hediff 的 comps）。
        /// 现在改由 <see cref="Qing_EventCounterCache"/> 提供计数器列表：
        /// 复杂度从 O(hediff 数 × comp 数) 降到 O(计数器数)，同时省掉每次的 List 分配。
        /// </summary>
        /// <param name="pawn">计数器持有者</param>
        /// <param name="counterType">要匹配的计数器类型</param>
        /// <param name="delta">递增数值</param>
        /// <param name="victim">击杀目标（仅 Kill 类型使用）</param>
        internal static void ApplyCounter(Pawn pawn, CounterType counterType, float delta, Pawn victim = null)
        {
            // 防御性空值检查：Pawn 可能已死亡/被销毁，或健康状态尚未初始化
            if (pawn?.health?.hediffSet == null)
                return;

            // 缓存返回的是一份独立列表，与 hediffSet.hediffs 不共享引用，
            // 因此计数器触发奖励并增删 hediff 时不会影响本次遍历
            // —— 这正是原实现先 ToList() 快照要达到的效果，此处由缓存天然满足。
            List<HediffComp_QING_EventCounter> counters = Qing_EventCounterCache.GetCounters(pawn);

            for (int i = 0; i < counters.Count; i++)
            {
                HediffComp_QING_EventCounter counterComp = counters[i];
                if (counterComp?.Props == null)
                    continue;

                // 类型不匹配的计数器直接跳过（同一 Pawn 身上可以挂多个不同种类的计数器）
                if (counterComp.Props.counterType != counterType)
                    continue;

                // 成果计数由 ApplyResult 处理，避免制作工作结束或普通成交再次推进。
                if (counterComp.Props.craftResult != null || counterComp.Props.tradeResult != null) continue;

                // 击杀类计数需要额外的目标过滤（白名单 / 黑名单 / 人类-动物-机械体开关）
                if (counterType == CounterType.Kill && victim != null && !counterComp.IsValidKillTarget(victim))
                    continue;

                counterComp.OnEventTriggered(delta);
            }
        }
    }
}
