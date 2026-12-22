#nullable enable
using System;
using System.Diagnostics;
using Verse;

namespace QING_Traits;

internal static partial class PerfMonitor
{
    // 分段由同一挂载或复苏内的时间戳相减得到，不重复计入模块或最外层合计。
    // 两个既有 Postfix 只是观测点。其它模组可能排在观测点的任意一侧。
    private struct PhaseFrame
    {
        internal object? Instance;
        internal long FirstTime, FirstBytes, SecondTime, SecondBytes;
    }

    private struct PhaseSegment
    {
        internal long Calls, Time, Bytes, Peak, PeakBytes;
        internal void Record(long time, long bytes)
        {
            Calls++;
            Time += time;
            Bytes += bytes;
            Peak = Math.Max(Peak, time);
            PeakBytes = Math.Max(PeakBytes, bytes);
        }
    }

    private static readonly PhaseFrame[] phaseFrames = new PhaseFrame[MaxDepth];
    private static readonly PhaseSegment[] mountSegments = new PhaseSegment[3];
    private static readonly PhaseSegment[] shamblerSegments = new PhaseSegment[3];
    private static readonly PhaseSegment[] resurrectSegments = new PhaseSegment[3];

    internal static void MarkMountDirect(Hediff instance)
    {
        if (!Sampling || instance == null) return;
        ref PhaseFrame frame = ref phaseFrames[depth];
        if (!ReferenceEquals(frame.Instance, instance) || frame.FirstTime != 0) return;
        frame.FirstTime = Stopwatch.GetTimestamp();
        frame.FirstBytes = GC.GetAllocatedBytesForCurrentThread();
    }

    internal static void MarkMountReturn(Hediff instance)
    {
        if (!Sampling || instance == null) return;
        ref PhaseFrame frame = ref phaseFrames[depth];
        if (!ReferenceEquals(frame.Instance, instance) || frame.FirstTime == 0 || frame.SecondTime != 0) return;
        frame.SecondTime = Stopwatch.GetTimestamp();
        frame.SecondBytes = GC.GetAllocatedBytesForCurrentThread();
    }

    private static void FinishSegments(PhaseSegment[] segments, int level, long started, long allocated, long time, long bytes)
    {
        PhaseFrame frame = phaseFrames[level];
        phaseFrames[level] = default;
        // 补丁未启用、被前缀拦截或抛异常时没有完整边界，仅保留整段原始记录。
        if (frame.SecondTime == 0) return;
        segments[0].Record(frame.FirstTime - started, frame.FirstBytes - allocated);
        segments[1].Record(frame.SecondTime - frame.FirstTime, frame.SecondBytes - frame.FirstBytes);
        segments[2].Record(started + time - frame.SecondTime, allocated + bytes - frame.SecondBytes);
    }

    private static void AppendSegments(System.Text.StringBuilder sb, double ms, string format,
        PerfModule module, PhaseSegment[] segments, string prefix)
    {
        if (Calls((int)module) == 0) return;
        sb.AppendLine((prefix + "s").Translate().ToString());
        for (int i = 0; i < segments.Length; i++)
        {
            ref var part = ref segments[i];
            sb.Append((prefix + i).Translate().ToString()).Append('\t')
                .Append(part.Calls).Append('\t').Append((part.Time * ms).ToString(format)).Append('\t')
                .Append(part.Bytes).Append('\t').Append((part.Peak * ms).ToString(format)).Append('\t')
                .AppendLine(part.PeakBytes.ToString());
        }
    }

    private struct TickRow
    {
        internal int Tick, Events, Added, Full, Rises, Module;
        internal long Time, Bytes, Largest;
    }

    private struct Detail
    {
        internal string? Name;
        internal Type? EventType;
        internal long Calls, Added, Reused, Removed, Immediate, Time, Bytes, Repeated, RemoveTime, RemovePeak, RemoveBytes, Dead, OffMap, MountSelfBytes, MountPeak;
    }

    // 只存定义名、类型与数值。保留末槽汇总超出容量的条目。
    private static readonly Detail[] states = new Detail[256], events = new Detail[32];
    private static readonly int[] detailAtDepth = new int[MaxDepth];
    private static readonly TickRow[] slowest = new TickRow[5], snapshot = new TickRow[5];
    private static TickRow current;
    private static int stateCount, eventCount, tickCount;

    // 按状态和角色记录最近新增，固定槽冲突时仅丢弃旧记录，不把不同目标算作重复。
    private static readonly (int Def, int Pawn, int Tick, bool Valid)[] recent = new (int, int, int, bool)[4096];

    private static void ResetDetails()
    {
        current = default;
        stateCount = eventCount = tickCount = 0;
        Array.Clear(states);
        Array.Clear(recent);
        Array.Clear(events);
        Array.Clear(slowest);
        Array.Clear(snapshot);
    }

    private static void Insert(TickRow[] list, TickRow value)
    {
        if (value.Time <= list[^1].Time) return;
        int i = list.Length - 1;
        while (i > 0 && list[i - 1].Time < value.Time)
        {
            list[i] = list[i - 1];
            i--;
        }
        list[i] = value;
    }

    private static void EnsureTick(int tick)
    {
        if (current.Tick == tick) return;
        Insert(slowest, current);
        current = new TickRow { Tick = tick };
    }

    internal static void Maximum(PerfCounter counter, int value)
    {
        if (Sampling && value > counters[(int)counter]) counters[(int)counter] = value;
    }

    private static int FindDetail(Detail[] table, ref int count, string? name, Type? type)
    {
        for (int i = 0; i < count; i++)
            if (table[i].EventType == type && table[i].Name == name) return i;
        if (count >= table.Length - 1)
        {
            count = table.Length;
            return count - 1;
        }
        table[count].Name = name;
        table[count].EventType = type;
        return count++;
    }

    internal static Scope MeasureApply(string defName)
        => Sampling ? new Scope(PerfModule.HediffApply,
            detailIndex: FindDetail(states, ref stateCount, defName, null)) : default;

    internal static void Applied(bool reused, int pawnId = -1)
    {
        if (!Sampling) return;
        Add(reused ? PerfCounter.HediffReused : PerfCounter.HediffAdded);
        if (depth == 0 || detailAtDepth[depth] < 0) return;
        ref Detail row = ref states[detailAtDepth[depth]];
        if (reused) row.Reused++;
        else
        {
            row.Added++;
            if (pawnId < 0) return;
            int id = detailAtDepth[depth];
            ref var last = ref recent[(pawnId ^ (id * 397)) & (recent.Length - 1)];
            int now = Now;
            if (last.Valid && last.Def == id && last.Pawn == pawnId &&
                row.Name != null && (uint)(now - last.Tick) <= 120) row.Repeated++;
            last = (id, pawnId, now, true);
        }
    }

    internal static Scope MeasureRemoval(string defName, Pawn target)
    {
        if (!Sampling) return default;
        int id = FindDetail(states, ref stateCount, defName, null);
        ref Detail row = ref states[id];
        row.Removed++;
        if (target.Dead) row.Dead++;
        if (!target.Spawned) row.OffMap++;
        return new Scope(PerfModule.HediffDetach, detailIndex: id);
    }

    internal static Scope MeasureDispatch(Type type)
        => Sampling ? new Scope(PerfModule.EventDispatch,
            detailIndex: FindDetail(events, ref eventCount, null, type)) : default;

    internal static void Immediate(Type type)
    {
        if (Sampling) events[FindDetail(events, ref eventCount, null, type)].Immediate++;
    }

    // 未结束的当前刻只放入展示副本，重复导出不会重复计数。
    internal static void PrepareDetails()
    {
        slowest.CopyTo(snapshot, 0);
        Insert(snapshot, current);
        tickCount = 0;
        while (tickCount < snapshot.Length && snapshot[tickCount].Time > 0) tickCount++;
    }

    internal static int DetailCount => (tickCount > 0 ? tickCount + 1 : 0)
        + (stateCount > 0 ? stateCount + 1 : 0) + (eventCount > 0 ? eventCount + 1 : 0);

    internal static string DetailLine(int index)
    {
        double ms = 1000d / Stopwatch.Frequency;
        if (tickCount > 0)
        {
            if (index == 0) return "QING_Perf_TickDetail".Translate().ToString();
            if (index <= tickCount)
            {
                ref TickRow tick = ref snapshot[index - 1];
                return $"{tick.Tick}\t{tick.Time * ms:F4}\t{tick.Bytes}\t{tick.Events}\t{tick.Added}\t{tick.Full}\t{tick.Rises}\t{ModuleLabel(tick.Module)}";
            }
            index -= tickCount + 1;
        }
        if (stateCount > 0)
        {
            if (index == 0) return "QING_Perf_StateDetail".Translate().ToString();
            if (index <= stateCount)
            {
                ref Detail state = ref states[index - 1];
                string name = state.Name ?? "QING_Perf_DetailOther".Translate().ToString();
                return $"{name}\t{state.Calls}\t{state.Added}\t{state.Reused}\t{state.Removed}\t{state.Time * ms:F4}\t{state.Bytes}\t{state.Repeated}\t{state.RemoveTime * ms:F4}\t{state.RemovePeak * ms:F4}\t{state.RemoveBytes}\t{state.Dead}\t{state.OffMap}\t{state.MountSelfBytes}\t{state.MountPeak * ms:F4}";
            }
            index -= stateCount + 1;
        }
        if (index == 0) return "QING_Perf_EventDetail".Translate().ToString();
        ref Detail row = ref events[index - 1];
        string label = row.EventType?.Name ?? "QING_Perf_DetailOther".Translate().ToString();
        string key = "QING_Perf_Event_" + label;
        if (key.CanTranslate()) label = key.Translate().ToString();
        return $"{label}\t{row.Calls}\t{row.Immediate}\t{row.Time * ms:F4}\t{row.Bytes}";
    }
}
