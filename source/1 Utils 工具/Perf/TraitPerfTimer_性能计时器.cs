using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 开发者性能采样器 —— 只统计「哪里慢」，不做任何自动优化。
    ///
    /// ── 为什么需要它 ──
    /// 本项目历史上所有「性能优化」都是靠注释与推断做的（例如
    /// <c>HediffComp_InsightDetection</c> 的同帧全图扫描、<c>Patch_特性排序</c> 的
    /// 每帧 OrderBy），但从来没有真实数据支撑「值不值得改」。
    /// 盲改的代价是：改错了没人知道，改对了也证明不了。
    ///
    /// ── 三条硬性约束 ──
    /// 1) **只在开发者模式计时**。<see cref="Enabled"/> 直接读 <c>Prefs.DevMode</c>，
    ///    关闭时 <see cref="Measure"/> 只做一次静态字段读取 + 返回 default(struct)，
    ///    开销在纳秒级，可以留在正式代码里不删。
    /// 2) **不分配**。<see cref="Stat"/> 是引用类型，首次登记后原地累加；
    ///    scope 是 <c>readonly struct</c>，<c>using</c> 走 constrained call 不装箱。
    ///    唯一的分配发生在 <see cref="DumpToLog"/>（手动触发，可接受）。
    /// 3) **不要塞进每帧内层循环**。每次 <see cref="Measure"/> 有一次字典查找
    ///    （字符串哈希 + 比较，约 25~40 ns）。放在「每 pawn 每 tick」这一层
    ///    （30 pawn × 60 tick = 1800 次/秒）约 0.07 ms/秒，可以接受；
    ///    放进「每格每帧」就会自己变成瓶颈。
    ///
    /// ── 用法 ──
    /// <code>
    /// using (TraitPerfTimer.Measure(TraitPerfTimer.KeyDispatchTick))
    /// {
    ///     // 被计时的逻辑
    /// }
    /// </code>
    /// 游戏内：开发者模式下打开 Mod 设置 →「性能采样」→「输出采样到日志」，
    /// 结果以 <c>[QING Perf]</c> 前缀打到 Player.log。
    ///
    /// ── 反面清单：本 mod 不要做「动态挂载 / 条件装配」（2026-12 实测） ──
    /// 参照 YaOpt 的 TryPatch/UnpatchAll 机制时，三条路都验证过，全部零收益或负收益，
    /// 不要重走：
    /// 1) **`Prepare()` 条件化 DLC 内容**：`LordJob_Ritual`、`Pawn_RoyaltyTracker`
    ///    这类 DLC 类型全部编在 `Assembly-CSharp.dll` 里（qing17 上下文实测可查到），
    ///    DLC 未加载时类型与方法照样存在 —— 补丁能挂上、不会装配失败，
    ///    而目标方法根本不会被调用，运行时开销本来就是零。加 `Prepare()` 只省几微秒装配时间。
    /// 2) **惰性挂载 `CompPowerTrader.get_PowerOutput`**：两个前缀合计只有 3~4 次
    ///    类型判断（约 5 ns/次）。60 建筑 × 60 tick ≈ 3600 次/秒，全浪费也只有
    ///    0.018 ms/秒；而要省掉它必须再挂一个常驻 `Building.SpawnSetup` 状态机，
    ///    付出大于收益。
    /// 3) **设置驱动的补丁重装配**：`LogUtil.Message/Detail/DetailItem/FlushDeferredDetails`
    ///    每个入口第一行已判 `ShowDebugLog`（关闭时只有一次静态字段读取）；
    ///    `EnableTraitWeightSystem` 只在特性选择时触发；`EnableUIAnimations`
    ///    控制的是 UI 代码而不是补丁。
    /// 结论：动态挂载需要一个「重到值得装卸」的补丁才有意义（YaOpt 的 Burst / 并行渲染 /
    /// tick 重写才够格）。本 mod 的 141 个补丁全是轻量 Prefix/Postfix，没有这种对象。
    /// </summary>
    internal static class TraitPerfTimer
    {
        #region 采样键

        /// <summary>单个 Pawn 的 Tick 分发（每 pawn 每 tick）。</summary>
        internal const string KeyDispatchTick = "dispatch.tick";

        /// <summary>单个 Pawn 的 TickRare 分发（每 2500 tick）。</summary>
        internal const string KeyDispatchRare = "dispatch.rare";

        /// <summary>单个 Pawn 的 TickLong 分发（每 60000 tick）。</summary>
        internal const string KeyDispatchLong = "dispatch.long";

        #endregion

        /// <summary>
        /// 单个采样键的累计数据。
        /// 用 class 而非 struct：字典里存引用，累加时原地改字段，不产生装箱。
        /// </summary>
        private sealed class Stat
        {
            /// <summary>调用次数。</summary>
            public int Calls;

            /// <summary>累计耗时（Stopwatch 时间戳单位）。</summary>
            public long TotalTicks;

            /// <summary>单次最大耗时（时间戳单位），用来发现尖峰。</summary>
            public long MaxTicks;
        }

        private static readonly Dictionary<string, Stat> Stats = new();

        /// <summary>日志拼装缓冲，避免一次 Dump 产生几十个中间字符串。</summary>
        private static readonly StringBuilder Sb = new();

        /// <summary>
        /// 是否处于采样状态。关闭时所有埋点退化为一次静态字段读取。
        /// </summary>
        internal static bool Enabled => Prefs.DevMode;

        /// <summary>
        /// 开始一次计时。关闭采样时返回 <c>default</c>，<c>Dispose</c> 里会立刻返回。
        /// </summary>
        internal static Scope Measure(string key)
        {
            // Enabled 是静态计算属性，JIT 会内联成一次字段读取；放在最前面保证关闭时最短路径
            if (!Enabled)
            {
                return default;
            }

            return new Scope(key, Stopwatch.GetTimestamp());
        }

        /// <summary>
        /// 计时作用域。<c>readonly struct</c> + 显式 <see cref="IDisposable"/>，
        /// <c>using</c> 编译成 constrained call，不装箱。
        /// </summary>
        internal readonly struct Scope : IDisposable
        {
            private readonly string key;
            private readonly long startTicks;

            internal Scope(string key, long startTicks)
            {
                this.key = key;
                this.startTicks = startTicks;
            }

            public void Dispose()
            {
                // default(Scope) 的 key 为 null —— 这是「采样已关闭」的快路径
                if (key == null)
                {
                    return;
                }

                Record(key, Stopwatch.GetTimestamp() - startTicks);
            }
        }

        /// <summary>
        /// 记录一次耗时。只由 <see cref="Scope.Dispose"/> 调用。
        /// </summary>
        private static void Record(string key, long elapsedTicks)
        {
            if (!Stats.TryGetValue(key, out Stat stat))
            {
                stat = new Stat();
                Stats[key] = stat;
            }

            stat.Calls++;
            stat.TotalTicks += elapsedTicks;

            if (elapsedTicks > stat.MaxTicks)
            {
                stat.MaxTicks = elapsedTicks;
            }
        }

        /// <summary>
        /// 清空累计数据（换存档、换场景后建议先清再采）。
        /// </summary>
        internal static void Reset()
        {
            Stats.Clear();
        }

        /// <summary>
        /// 把当前采样结果按总耗时降序打到日志，前缀 <c>[QING Perf]</c>。
        /// </summary>
        /// <param name="topN">最多输出多少条（默认 12）。</param>
        internal static void DumpToLog(int topN = 12)
        {
            if (Stats.Count == 0)
            {
                Log.Message("[QING Perf] 尚无采样数据（需要在开发者模式下经过一段游戏时间）。");
                return;
            }

            // 排序会产生分配，但这是手动点按钮触发的，不在热路径
            List<KeyValuePair<string, Stat>> list = new(Stats);
            list.Sort(static (a, b) => b.Value.TotalTicks.CompareTo(a.Value.TotalTicks));

            long grandTotal = 0L;
            for (int i = 0; i < list.Count; i++)
            {
                grandTotal += list[i].Value.TotalTicks;
            }

            double freq = Stopwatch.Frequency;

            Sb.Clear();
            Sb.Append("[QING Perf] 采样快照 —— 共 ")
              .Append(list.Count)
              .Append(" 个键，合计 ")
              .Append((grandTotal * 1000.0 / freq).ToString("F3"))
              .Append(" ms\n");

            int limit = Math.Min(topN, list.Count);
            for (int i = 0; i < limit; i++)
            {
                KeyValuePair<string, Stat> pair = list[i];
                Stat stat = pair.Value;

                double totalMs = stat.TotalTicks * 1000.0 / freq;
                double avgUs = stat.Calls > 0
                    ? stat.TotalTicks * 1_000_000.0 / freq / stat.Calls
                    : 0.0;
                double maxUs = stat.MaxTicks * 1_000_000.0 / freq;

                Sb.Append("  ")
                  .Append(pair.Key)
                  .Append("  ×").Append(stat.Calls)
                  .Append("  累计 ").Append(totalMs.ToString("F3")).Append(" ms")
                  .Append("  均 ").Append(avgUs.ToString("F2")).Append(" µs")
                  .Append("  峰 ").Append(maxUs.ToString("F2")).Append(" µs\n");
            }

            Log.Message(Sb.ToString());
        }
    }
}
