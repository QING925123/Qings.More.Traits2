using QING_Traits;
using Verse;

namespace QING_Traits.EventBus
{
    /// <summary>
    /// 事件派发助手 —— 补丁层进入事件总线的统一入口。
    ///
    /// 【设计意图（波次四 事件派发规范化）】
    /// 补丁方法体不应该知道「事件总线长什么样」，只应该表达「发生了什么语义」。
    /// 本类把这些语义包装成最短的一行调用，并承担两件补丁不该操心的事：
    ///
    /// 1. **选择正确的派发通道**：计数类事件一律走 <c>TriggerEventImmediately</c>，
    ///    绕开 600 tick 去重缓存（详见 <see cref="PawnCounterEvent"/> 的说明）。
    /// 2. **提供降级路径**：<c>Qing_EventManager.Instance</c> 为 null（游戏尚未进入 Playing、
    ///    或组件未初始化）时，直接执行本地计数，绝不让功能因为总线未就绪而集体失效。
    ///
    /// 【总线与分线的边界（本项目正式约定）】
    /// - 通知型事件（无需改写原版行为，只关心「发生了」）→ 走本助手 → <c>Qing_EventManager</c> 语义事件总线
    /// - 拦截型事件（需要改写原版返回值 / 短路执行 / 改写 IL）→ 走分线
    ///   <c>PatchManager_Event_事件管理.Qing_EventSystem</c> 的静态委托
    ///   原因：<c>IEventHandler.HandleEvent</c> 无返回值，装不下 <c>Func&lt;..., T?&gt;</c> 的语义
    /// </summary>
    internal static class Qing_EventDispatch
    {
        /// <summary>
        /// 通知一次计数器事件（进食、击杀、建造、交易……）。
        ///
        /// 调用方只需一行：<c>Qing_EventDispatch.NotifyCounter(pawn, CounterType.Eat);</c>
        /// </summary>
        /// <param name="pawn">计数器持有者</param>
        /// <param name="counterType">计数器类型</param>
        /// <param name="delta">递增数值，默认 1</param>
        /// <param name="victim">击杀类事件的目标，仅 <see cref="CounterType.Kill"/> 需要</param>
        public static void NotifyCounter(Pawn pawn, CounterType counterType, float delta = 1f, Pawn victim = null)
        {
            if (pawn == null)
                return;

            // 性能优化：PawnCounterEvent 在总线上唯一的监听者就是 PawnCounterEventHandler，
            // 而它只是转调静态方法 ApplyCounter。此前每次计数都要 new 一个事件对象、
            // 走一遍 TriggerEventImmediately 的字典查找与分派，纯属绕路。
            // 直接调用同一份逻辑，行为与总线路径完全一致（且不依赖总线是否就绪）。
            PawnCounterEventHandler.ApplyCounter(pawn, counterType, delta, victim);
        }
    }
}
