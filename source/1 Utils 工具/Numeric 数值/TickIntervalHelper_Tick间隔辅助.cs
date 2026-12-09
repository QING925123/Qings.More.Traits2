using System.Runtime.CompilerServices;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// Tick间隔辅助工具 — 统一所有 HediffComp 的计时方式
    ///
    /// 设计意图：
    /// 在 HediffComp Harmony 拦截实现前，作为温和的过渡方案。
    /// 所有 HediffComp 统一使用 Pawn.IsHashIntervalTick 替代手动计数器，
    /// 获得 RimWorld 内置的 hash-offset 错峰能力。
    ///
    /// 用法：
    /// 在 CompPostTick 中调用 TickIntervalHelper.ShouldExecute(pawn, 200)
    /// 替代原来的 tickCounter++ / tickCounter >= interval 模式。
    ///
    /// IsHashIntervalTick 的内部原理：
    /// (thingIDNumber ^ (GenTicks.TicksGame / interval)) % interval == 0
    /// 利用 pawn 的唯一 ID 做 hash，自然将不同 pawn 的执行分散到不同帧。
    /// </summary>
    internal static class TickIntervalHelper
    {
        /// <summary>
        /// 标准化间隔检查 — 替代手动 tickCounter++
        /// 内部使用 Pawn.IsHashIntervalTick，O(1) 位运算，天然错峰
        /// </summary>
        /// <param name="pawn">目标Pawn</param>
        /// <param name="intervalTicks">间隔Tick数</param>
        /// <returns>当前帧是否应该执行</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool ShouldExecute(Pawn pawn, int intervalTicks)
        {
            return pawn != null && pawn.IsHashIntervalTick(intervalTicks);
        }
    }
}
