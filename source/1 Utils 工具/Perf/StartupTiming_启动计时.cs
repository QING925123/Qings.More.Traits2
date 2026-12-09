using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 启动期分段计时器 —— 回答「加载慢到底慢在哪一段」。
    ///
    /// ── 与 <see cref="TraitPerfTimer"/> 的分工 ──
    /// <list type="bullet">
    /// <item><see cref="TraitPerfTimer"/> 统计的是**运行期**热点（每 pawn 每 tick 的
    ///       Tick 分发），累积统计，只在 <c>Prefs.DevMode</c> 下采样。</item>
    /// <item>本类统计的是**启动期**的一次性开销（Mod 构造、设置应用、补丁装配、
    ///       Def 索引构建），每段只记一次，跑完即固化，不会随时间累积。</item>
    /// </list>
    /// 两者都不做任何自动优化，只负责「把耗时摆出来」，避免再靠注释与推断判断性能。
    ///
    /// ── 为什么启动期要无条件记录（不判 DevMode） ──
    /// 启动期总共只有十来段，每段两三次 <see cref="Stopwatch.GetTimestamp"/>（纳秒级），
    /// 全量记录的成本可以忽略；而「启动慢」恰恰是普通玩家（不开开发者模式）才会抱怨的场景，
    /// 若采样本身要求开 DevMode 才生效，等玩家报上来时数据早丢了。
    /// 于是策略定为：**始终记录**，但**输出分级** ——
    /// 开发者模式输出全量明细，否则只在合计超过 <see cref="WarnThresholdMs"/> 时留一行警告。
    ///
    /// ── 用法 ──
    /// <code>
    /// using (StartupTiming.Measure("pool.buildIndex"))
    /// {
    ///     // 被计时的启动逻辑
    /// }
    /// </code>
    /// 无法用 <c>using</c> 包裹时（例如 try/catch 中间夹着多处代码）改用成对写法：
    /// <code>
    /// long t = StartupTiming.Now();
    /// ... 要做的事 ...
    /// StartupTiming.Mark("patches.assemble", t);
    /// </code>
    ///
    /// 收尾由 <c>Qing_Mod</c> 构造里注册的 <c>LongEventHandler.ExecuteWhenFinished</c>
    /// 回调调用一次 <see cref="Dump"/> —— 那一刻 Def 已加载、补丁已装配、
    /// <see cref="PatchRegistry"/> 的静态构造也已跑完，是唯一「所有段都齐了」的时机。
    /// </summary>
    internal static class StartupTiming
    {
        /// <summary>
        /// 非开发者模式下，合计耗时超过这个毫秒数才输出警告。
        ///
        /// 取 200 ms 的理由：本项目一套 Def + 补丁装配在正常机器上是几十毫秒量级，
        /// 超过 200 ms 说明有哪一段真的出了问题（磁盘慢、别的 mod 抢 IO、
        /// 某个索引在成倍膨胀），此时才值得占用玩家日志一行。
        /// </summary>
        internal const double WarnThresholdMs = 200.0;

        /// <summary>
        /// 一段启动耗时的记录。
        ///
        /// 用 class 而非 struct：段数极少（十来个），记录时一次分配换来
        /// <see cref="List{T}"/> 里存引用、后续不再复制搬运，且便于按耗时排序输出。
        /// </summary>
        private sealed class Segment
        {
            internal string Name;

            /// <summary><see cref="Stopwatch"/> 时间戳单位（不是毫秒）。</summary>
            internal long Ticks;
        }

        /// <summary>
        /// 按**记录顺序**保存的段列表。
        ///
        /// 刻意不用 <see cref="Dictionary{TKey,TValue}"/>：段数只有十来个，
        /// 线性查找（字符串引用比较，键全是编译期常量）比哈希更快，
        /// 而且字典无法保序 —— 启动耗时按时间轴读才有意义。
        /// </summary>
        private static readonly List<Segment> segments = [];

        /// <summary>日志拼装缓冲，避免一次 Dump 产生几十个中间字符串。</summary>
        private static readonly StringBuilder sb = new();

        /// <summary>
        /// 开始一次计时，返回的门面在 <c>Dispose</c> 时记录耗时。
        /// </summary>
        /// <param name="name">段名。用「域.动作」形式（<c>patches.assemble</c>），便于排序列读。</param>
        internal static Scope Measure(string name)
        {
            // name 为 null 时退化成「不计时」：调用点写了常量字符串，正常不会为 null，
            // 但启动路径上多一次判空比事后排查「为什么某段不见了」便宜得多。
            if (name == null)
            {
                return default;
            }

            return new Scope(name, Stopwatch.GetTimestamp());
        }

        /// <summary>取当前时间戳，配合 <see cref="Mark"/> 使用。</summary>
        internal static long Now()
        {
            return Stopwatch.GetTimestamp();
        }

        /// <summary>
        /// 记录「从 <paramref name="startTimestamp"/> 到此刻」这一段耗时。
        /// 供无法用 <c>using</c> 包裹的场景使用。
        /// </summary>
        internal static void Mark(string name, long startTimestamp)
        {
            if (name == null)
            {
                return;
            }

            Record(name, Stopwatch.GetTimestamp() - startTimestamp);
        }

        /// <summary>
        /// 计时作用域。<c>readonly struct</c> + 显式 <see cref="IDisposable"/>，
        /// <c>using</c> 编译成 constrained call，不装箱（与 <see cref="TraitPerfTimer.Scope"/> 同款）。
        /// </summary>
        internal readonly struct Scope : IDisposable
        {
            private readonly string name;
            private readonly long startTicks;

            internal Scope(string name, long startTicks)
            {
                this.name = name;
                this.startTicks = startTicks;
            }

            public void Dispose()
            {
                // default(Scope) 的 name 为 null —— 这是「未计时」的快路径
                if (name == null)
                {
                    return;
                }

                Record(name, Stopwatch.GetTimestamp() - startTicks);
            }
        }

        /// <summary>
        /// 记录一段耗时。同一段名被记录多次时**累加**（例如设置应用分成多轮）。
        /// </summary>
        private static void Record(string name, long elapsedTicks)
        {
            for (int i = 0; i < segments.Count; i++)
            {
                if (ReferenceEquals(segments[i].Name, name) || segments[i].Name == name)
                {
                    segments[i].Ticks += elapsedTicks;
                    return;
                }
            }

            segments.Add(new Segment { Name = name, Ticks = elapsedTicks });
        }

        /// <summary>
        /// 清空已记录的段（「重新加载」类场景下若想重测，可先调它）。
        /// 启动流程只跑一次，正常无需调用。
        /// </summary>
        internal static void Reset()
        {
            segments.Clear();
        }

        /// <summary>
        /// 输出启动耗时。
        ///
        /// 输出分级：
        /// <list type="bullet">
        /// <item>开发者模式 → <c>Log.Message</c> 输出全量明细（按耗时降序）。</item>
        /// <item>否则 → 仅在合计超过 <see cref="WarnThresholdMs"/> 时用 <c>Log.Warning</c>
        ///       输出合计 + 最慢三段，提示可用开发者模式查看明细。</item>
        /// </list>
        ///
        /// 只应由 <c>Qing_Mod</c> 构造里注册的 <c>LongEventHandler.ExecuteWhenFinished</c>
        /// 回调调用一次，且必须放在该回调的**最后**（否则后续段的耗时不会出现在汇总里）。
        /// </summary>
        internal static void Dump()
        {
            if (segments.Count == 0)
            {
                return;
            }

            double freq = Stopwatch.Frequency;
            long grandTotalTicks = 0L;
            for (int i = 0; i < segments.Count; i++)
            {
                grandTotalTicks += segments[i].Ticks;
            }

            double grandTotalMs = grandTotalTicks * 1000.0 / freq;

            // 只在需要全量明细时排序：排序会复制一份列表，属于可接受的启动期分配。
            List<Segment> ordered = new(segments);
            ordered.Sort(static (a, b) => b.Ticks.CompareTo(a.Ticks));

            if (Prefs.DevMode)
            {
                sb.Clear();
                sb.Append("[QING Startup] 启动分段耗时 —— 共 ")
                  .Append(ordered.Count)
                  .Append(" 段，合计 ")
                  .Append(grandTotalMs.ToString("F3"))
                  .Append(" ms（按耗时降序）\n");

                for (int i = 0; i < ordered.Count; i++)
                {
                    Segment seg = ordered[i];
                    double ms = seg.Ticks * 1000.0 / freq;

                    // 占比有意义：合计 3 ms 里占 60% 的那段其实不值得优化，看数字别只看百分比
                    double pct = grandTotalTicks > 0
                        ? seg.Ticks * 100.0 / grandTotalTicks
                        : 0.0;

                    sb.Append("  ")
                      .Append(seg.Name.PadRight(28))
                      .Append(ms.ToString("F3").PadLeft(10))
                      .Append(" ms  ")
                      .Append(pct.ToString("F1").PadLeft(5))
                      .Append("%\n");
                }

                Log.Message(sb.ToString());
                return;
            }

            if (grandTotalMs < WarnThresholdMs)
            {
                return;
            }

            // 非开发者模式：一行警告 + 最慢三段，够定位，不刷屏
            sb.Clear();
            sb.Append("[QING Startup] 启动耗时偏高：合计 ")
              .Append(grandTotalMs.ToString("F1"))
              .Append(" ms（> ")
              .Append(WarnThresholdMs.ToString("F0"))
              .Append(" ms）。最慢三段：");

            int limit = Math.Min(3, ordered.Count);
            for (int i = 0; i < limit; i++)
            {
                if (i > 0)
                {
                    sb.Append("、");
                }

                Segment seg = ordered[i];
                sb.Append(seg.Name)
                  .Append(' ')
                  .Append((seg.Ticks * 1000.0 / freq).ToString("F1"))
                  .Append(" ms");
            }

            sb.Append("。开启开发者模式可看到完整明细。");
            Log.Warning(sb.ToString());
        }
    }
}
