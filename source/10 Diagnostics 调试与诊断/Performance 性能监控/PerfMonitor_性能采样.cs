#nullable enable
using System;
using System.Diagnostics;
using System.Text;
using Verse;

namespace QING_Traits;

// 枚举顺序即监控面板与报告的行序；名称只在显示时解析，不进入采样热路径。
internal enum PerfModule
{
    Hediff, Instance, Radius, Ability, Reiatsu, Worker, FullCheck,
    Scheduler, Events, Condition, Music, Reader, ReiatsuIndex, AbilityDirty,
    TargetCleanup,
    BoltTick, EventBatch, ConditionTick, CorpseRise,
    Vitality, QuestTick, EventCacheCleanup, Emotion,
    Trauma, Inspiration, PawnMarkCleanup, ExperienceCleanup,
    ObsessionTick, ConditionCleanup, BondScan, PeriodicCooldownCleanup,
    TriggerCooldownCleanup, ConditionDaily, TraitPeers, XuTianMood,
    AuraConnections, ObsessionQuery, ObsessionDiscovery, ShieldRender,
    AbilitySnapshot, AbilityCleanup, HediffApply, HediffRemove,
    HediffMake, HediffMount, HediffDetach, HediffSource, HediffVisual, HediffNotice,
    BatchFlush, EventDispatch, RiseExecute, RiseNative, ShieldGate, ConditionKey, TraitAddSync, TraitRemoveSync, RadiusGrid, DistanceJob, ShieldEnergy, ShieldMaterial, ShieldSubmit, DirtyGrant, DirtyRefresh, RiseAfter, MountHooks, MountCounter, RiseGene, RiseFaction,
    BodyAdd, BodyRemove, RiseLog, RiseShambler, RiseMutant, EventInvalidate, EventDedup, EventEnqueue, ShieldEligibility, NearbyScan,
    RemoveRegistered, RemoveFallback, RemoveNotify,
    MountDynamic, MountEventCounter, RiseResurrect, RiseNotify, RiseEligibility,
    NeedRecalc, NeedLog,
    FxGeometry, FxSubmit, FxUpload,
    GridValidate, GridOrder, JobPrepare, JobRun, JobCollect, DistanceSerialScan, NearbyCells, NearbyAny, NearbyGrid,
    ConditionBatch, ConditionTargets, CooldownPrune, ResultPrune,
    Count
}

internal enum PerfCounter
{
    InstanceChecks, RadiusCandidates, AbilityPawns, ReiatsuCandidates, ReiatsuRebuilds,
    FullChecks, EventQueued, EventSkipped, EventHandled, SchedulerTasks,
    ConditionChecks, ConditionSkipped, ConditionHits, RadiusValid, RadiusRemoved,
    AbilityDirtyPawns, AbilityGranted, AbilityRemoved, ReiatsuHits, ReiatsuDirty,
    MusicHits, MusicRebuilds, ReaderChecks, ReaderActive, CacheHits, CacheMisses,
    ShieldEmpty, ShieldMiss, ShieldFar, ShieldDraw,
    SeaHits, SeaScans, MountainHits, MountainScans,
    HediffAdded, HediffReused, HediffKept, HediffRejected,
    HediffMakeFailed, BatchMax, QueueMax, RiseDue,
    RisePeak, RiseSuccess, RiseRetry, RiseTimeout,
    RiseInvalid, ShieldInvalid, ShieldDead, ShieldOffMap,
    ShieldDepleted, ShieldCooling, ShieldHidden, ShieldGraphic, ShieldMapSkipped, AbsentTrait, IneligibleMaster,
    EventSlices, SliceMax, ExpandedSlices, EventDeadline, SyncOnly, EventMerged, GridBuild, GridReuse, JobPoints, LocalMerged,
    NearbyDirect, NearbyLarge, NearbyRadial, ShieldReuse,
    ShieldOffView, ShieldOccluded, ShieldInvisible,
    LimbFast, LimbFallback, LimbConflict, LimbHarFast, NeedLogLines, NeedLogWrites,
    FxPeakEntries, FxQuads, FxPeakQuads, FxBatches, FxUploads, FxVertices, FxReuse, FxCulled, FxRejected,
    GridChecked, GridCoarse, DistanceSerial, DistanceParallel, NearbyGridCalls,
    SchedulerTaskPeak, SchedulerBytePeak, ResultsPruned, CooldownsPruned,
    Count
}

/// <summary>
/// 只记录开启面板采样的游戏线程。各模块保留包含子调用的耗时和分配，
/// 另计扣除直接子调用后的自身耗时和分配；汇总仅计入最外层，避免把嵌套调用重复算到总开销里。
/// 分位数采样固定 128 格环形缓冲，采样本身不分配内存；排序只在面板刷新或导出报告时做。
/// 不持有游戏对象，不参与存档。停止冻结结果，再次开启继续累计，清空另有入口。
/// </summary>
internal static partial class PerfMonitor
{
    private const int MaxDepth = 64;
    private const int SampleCapacity = 128;

    private struct Row
    {
        internal long Calls, Time, Self, Peak, Bytes, SelfBytes, First, FirstBytes, LaterPeak;
        internal int PeakTick;
    }

    // 同一计时作用域按类型再分组，避免双重计时或改变父模块的自身耗时。
    private struct CheckerRow
    {
        internal Type? Type;
        internal long Calls, Time, Bytes, Hits, Candidates;
    }

    private static readonly CheckerRow[] checkers = new CheckerRow[64];
    private static readonly PerfModule[] moduleStack = new PerfModule[MaxDepth];
    internal static Scope MeasureMount(Hediff instance) => MeasurePhases(PerfModule.HediffMount, instance);

    internal static Scope MeasurePhases(PerfModule module, object instance)
    {
        if (!Sampling || depth >= MaxDepth - 1) return default;
        var scope = new Scope(module);
        phaseFrames[depth] = new PhaseFrame { Instance = instance };
        return scope;
    }

    internal static Scope MeasureMountComponent(Hediff parent, PerfModule module) =>
        Sampling && parent != null && ReferenceEquals(phaseFrames[depth].Instance, parent) ? new Scope(module) : default;

    internal static Scope MeasureRiseNotify(Pawn pawn) =>
        Sampling && pawn != null && ReferenceEquals(phaseFrames[depth].Instance, pawn) &&
        phaseFrames[depth].FirstTime == 0 ? new Scope(PerfModule.RiseNotify) : default;

    internal static Scope MeasureMountHook(PerfModule module) =>
        Sampling && depth > 0 && moduleStack[depth] == PerfModule.HediffMount ? new Scope(module) : default;
    internal static Scope MeasureRemoveHook() =>
        Sampling && depth > 0 && moduleStack[depth] == PerfModule.HediffDetach ? new Scope(PerfModule.BodyRemove) : default;
    private static readonly int[] checkerAtDepth = new int[MaxDepth];
    internal static int CheckerCount { get; private set; }

    internal static Scope MeasureChecker(object checker)
    {
        if (!Sampling) return default;
        Type type = checker.GetType();
        int id = 0;
        while (id < CheckerCount && checkers[id].Type != type) id++;
        if (id == CheckerCount && id < checkers.Length - 1)
        {
            checkers[id].Type = type;
            CheckerCount++;
        }
        else if (id >= checkers.Length - 1)
        {
            id = checkers.Length - 1;
            CheckerCount = checkers.Length;
        }
        return new Scope(PerfModule.Condition, id);
    }

    internal static void CheckerHit()
    {
        if (Sampling && depth > 0 && checkerAtDepth[depth] >= 0)
            checkers[checkerAtDepth[depth]].Hits++;
    }

    internal static void Candidate()
    {
        if (Sampling && depth > 0 && checkerAtDepth[depth] >= 0)
            checkers[checkerAtDepth[depth]].Candidates++;
    }

    internal static string CheckerLine(int index, bool report)
    {
        ref CheckerRow row = ref checkers[index];
        string name = row.Type?.Name ?? "Other";
        string key = "QING_Perf_Check_" + name;
        string label = key.CanTranslate() ? key.Translate().ToString() : name;
        double ms = row.Time * 1000d / Stopwatch.Frequency;
        return report
            ? $"{label}\t{row.Calls}\t{ms:F4}\t{row.Bytes}\t{row.Hits}\t{row.Candidates}"
            : $"{label}  {row.Calls} / {ms:F3} ms / {row.Bytes} B / {row.Hits} / {row.Candidates}";
    }

    private static readonly Row[] rows = new Row[(int)PerfModule.Count];
    private static string? firstLimbConflict;
    private static readonly long[] counters = new long[(int)PerfCounter.Count];
    private static readonly long[] childTimes = new long[MaxDepth];
    private static readonly long[] childBytes = new long[MaxDepth];
    // 每个模块独立环形样本：索引 = [模块, 样本槽]。固定二维数组避免每个模块各一次堆分配。
    private static readonly long[,] samples = new long[(int)PerfModule.Count, SampleCapacity];
    private static readonly int[] sampleCount = new int[(int)PerfModule.Count];
    private static readonly int[] sampleNext = new int[(int)PerfModule.Count];
    private static int owner, depth, generation, startTick, elapsed;
    private static long cacheHits, cacheMisses, cacheBaselineHits, cacheBaselineMisses;
    private static int Now => Current.Game == null ? 0 : GenTicks.TicksGame;
    internal static int Count => rows.Length;
    internal static int CounterCount => counters.Length;
    private const int WarmTicks = 600;
    private static long warmTime, warmBytes;
    // 仅按最外层护盾绘制轮次分拆。嵌套测量不重复扣除，暂停时同刻多帧也保留。
    private static long shieldTime, shieldCalls, warmShieldTime, warmShieldCalls;
    internal static long TotalTicks { get; private set; }
    internal static long PeakTicks { get; private set; }
    internal static long TotalBytes { get; private set; }
    internal static int TotalPeakTick { get; private set; }
    internal static int ElapsedTicks => elapsed + (Enabled ? Math.Max(0, Now - startTick) : 0);
    internal static long CacheHits => cacheHits;
    internal static long CacheMisses => cacheMisses;

    internal static bool Enabled
    {
        get => owner != 0;
        set
        {
            if (value == Enabled) return;
            // 停止前把缓存增量结算到窗口，重启后从新的原始累计值继续，不把暂停期间算进来。
            if (!value) AccumulateCacheDelta();
            elapsed = ElapsedTicks;
            startTick = Now;
            depth = 0;
            Array.Clear(phaseFrames);
            generation++;
            if (value) SumCacheStats(out cacheBaselineHits, out cacheBaselineMisses);
            owner = value ? Environment.CurrentManagedThreadId : 0;
        }
    }

    internal static void Reset()
    {
        // 即便在回调中途清空，也不能让旧作用域退出时污染新一轮统计。
        generation++;
        depth = elapsed = 0;
        startTick = Enabled ? Now : 0;
        warmTime = warmBytes = 0;
        shieldTime = shieldCalls = warmShieldTime = warmShieldCalls = 0;
        TotalTicks = PeakTicks = TotalBytes = 0;
        TotalPeakTick = 0;
        ResetDetails();
        Array.Clear(phaseFrames);
        Array.Clear(mountSegments);
        Array.Clear(shamblerSegments);
        Array.Clear(resurrectSegments);
        Array.Clear(rows);
        Array.Clear(checkers);
        CheckerCount = 0;
        Array.Clear(counters);
        firstLimbConflict = null;
        Array.Clear(samples);
        Array.Clear(sampleCount);
        Array.Clear(sampleNext);
        cacheHits = cacheMisses = 0;
        SumCacheStats(out cacheBaselineHits, out cacheBaselineMisses);
    }

    private static bool Sampling => owner != 0 && owner == Environment.CurrentManagedThreadId;

    internal static void RecordLimbConflict(string detail)
    {
        if (!Sampling) return;
        firstLimbConflict ??= detail;
        counters[(int)PerfCounter.LimbConflict]++;
    }

    internal static void Add(PerfCounter counter, int amount = 1)
    {
        if (!Sampling) return;
        counters[(int)counter] += amount;
        if (counter is PerfCounter.EventHandled or PerfCounter.FullChecks or PerfCounter.HediffAdded or PerfCounter.RiseDue)
        {
            EnsureTick(Now);
            switch (counter)
            {
                case PerfCounter.EventHandled: current.Events += amount; break;
                case PerfCounter.FullChecks: current.Full += amount; break;
                case PerfCounter.HediffAdded: current.Added += amount; break;
                case PerfCounter.RiseDue: current.Rises += amount; break;
            }
        }
    }

    internal static void RecordPeak(PerfCounter counter, long value)
    {
        if (Sampling && value > counters[(int)counter]) counters[(int)counter] = value;
    }

    internal static void Set(PerfCounter counter, long value)
    {
        if (Sampling) counters[(int)counter] = value;
    }

    // 关闭时返回零值结构体，不读时钟、不取 GC 计数、不装箱。
    internal static Scope Measure(PerfModule module) => module != PerfModule.Count && Sampling ? new Scope(module) : default;

    internal readonly ref struct Scope
    {
        private readonly int level, epoch, index, startedTick;
        private readonly long started, allocated;

        internal Scope(PerfModule module, int checker = -1, int detailIndex = -1)
        {
            if (depth >= MaxDepth - 1)
            {
                level = epoch = index = startedTick = 0;
                started = allocated = 0;
                return;
            }
            index = (int)module;
            epoch = generation;
            level = ++depth;
            moduleStack[level] = module;
            checkerAtDepth[level] = checker;
            detailAtDepth[level] = detailIndex;
            childTimes[level] = 0;
            childBytes[level] = 0;
            startedTick = Now;
            allocated = GC.GetAllocatedBytesForCurrentThread();
            started = Stopwatch.GetTimestamp();
        }

        public void Dispose()
        {
            if (level == 0 || epoch != generation) return;
            long time = Stopwatch.GetTimestamp() - started;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
            depth--;
            // 扣除直接子调用总耗时。同一模块的多次子调用都已累计在 childTimes[level]。
            long self = Math.Max(0, time - childTimes[level]);
            long selfBytes = Math.Max(0, bytes - childBytes[level]);
            if (level > 1)
            {
                childTimes[level - 1] += time;
                childBytes[level - 1] += bytes;
            }

            switch ((PerfModule)index)
            {
                case PerfModule.Scheduler:
                    // 含子任务在当前线程的分配。已有采样边界，避免在关闭监控时读取 GC 计数。
                    RecordPeak(PerfCounter.SchedulerBytePeak, bytes);
                    break;
                case PerfModule.HediffMount:
                    FinishSegments(mountSegments, level, started, allocated, time, bytes);
                    break;
                case PerfModule.RiseShambler:
                    FinishSegments(shamblerSegments, level, started, allocated, time, bytes);
                    break;
                case PerfModule.RiseResurrect:
                    FinishSegments(resurrectSegments, level, started, allocated, time, bytes);
                    break;
                case PerfModule.RiseNotify:
                    // 借用同一角色通知回调的起止值，区分原版复活前半段与重新生成等后半段。
                    ref var frame = ref phaseFrames[level - 1];
                    frame.FirstTime = started;
                    frame.FirstBytes = allocated;
                    frame.SecondTime = started + time;
                    frame.SecondBytes = allocated + bytes;
                    break;
            }
            if (index == (int)PerfModule.HediffMount && level > 1 &&
                moduleStack[level - 1] == PerfModule.HediffApply && detailAtDepth[level - 1] >= 0)
            {
                ref var state = ref states[detailAtDepth[level - 1]];
                state.MountSelfBytes += selfBytes;
                if (time > state.MountPeak) state.MountPeak = time;
            }
            if (checkerAtDepth[level] >= 0)
            {
                ref CheckerRow detail = ref checkers[checkerAtDepth[level]];
                detail.Calls++;
                detail.Time += time;
                detail.Bytes += bytes;
            }

            if (detailAtDepth[level] >= 0)
            {
                int id = detailAtDepth[level];
                if (index == (int)PerfModule.HediffDetach)
                {
                    ref Detail removal = ref states[id];
                    removal.RemoveTime += time;
                    removal.RemovePeak = Math.Max(removal.RemovePeak, time);
                    removal.RemoveBytes += bytes;
                }
                else
                {
                    ref Detail detail = ref (index == (int)PerfModule.HediffApply ? ref states[id] : ref events[id]);
                    detail.Calls++;
                    detail.Time += time;
                    detail.Bytes += bytes;
                }
            }
            EnsureTick(startedTick);
            if (self > current.Largest)
            {
                current.Largest = self;
                current.Module = index;
            }
            ref Row row = ref rows[index];
            if (row.Calls == 0) { row.First = time; row.FirstBytes = bytes; }
            else if (time > row.LaterPeak) row.LaterPeak = time;
            row.Calls++;
            row.Time += time;
            row.Self += self;
            row.Bytes += bytes;
            row.SelfBytes += selfBytes;
            if (time > row.Peak)
            {
                row.Peak = time;
                row.PeakTick = startedTick;
            }
            // 固定容量环形采样，覆盖旧样本；这里只写数组，不分配。
            int slot = sampleNext[index];
            samples[index, slot] = time;
            sampleNext[index] = (slot + 1) % SampleCapacity;
            if (sampleCount[index] < SampleCapacity) sampleCount[index]++;

            if (level != 1) return;
            current.Time += time;
            current.Bytes += bytes;
            bool steady = elapsed + startedTick - startTick >= WarmTicks;
            if (index == (int)PerfModule.ShieldGate)
            {
                shieldTime += time;
                shieldCalls++;
                if (steady)
                {
                    warmShieldTime += time;
                    warmShieldCalls++;
                }
            }
            if (steady)
            {
                warmTime += time;
                warmBytes += bytes;
            }
            TotalTicks += time;
            TotalBytes += bytes;
            if (time > PeakTicks)
            {
                PeakTicks = time;
                TotalPeakTick = startedTick;
            }
        }
    }

    internal static long Calls(int i) => rows[i].Calls;
    internal static long Time(int i) => rows[i].Time;
    internal static long SelfTime(int i) => rows[i].Self;
    internal static long Peak(int i) => rows[i].Peak;
    internal static int PeakTick(int i) => rows[i].PeakTick;
    internal static long Bytes(int i) => rows[i].Bytes;
    internal static long SelfBytes(int i) => rows[i].SelfBytes;
    internal static long Value(int i) => counters[i];
    internal static string ModuleLabel(int i) => ("QING_Perf_" + (PerfModule)i).Translate().ToString();
    internal static string CounterLabel(int i) => ("QING_Perf_" + (PerfCounter)i).Translate().ToString();

    /// <summary>取样分位数（0~1），无样本返回 0。排序在调用线程的栈上完成，不产生堆分配。</summary>
    internal static double Percentile(int module, double quantile)
    {
        int n = sampleCount[module];
        if (n == 0) return 0;
        Span<long> buffer = stackalloc long[n];
        for (int i = 0; i < n; i++) buffer[i] = samples[module, i];
        // 128 条以内插入排序比通用排序更轻，也避免依赖集合类型的额外分配。
        for (int i = 1; i < n; i++)
        {
            long value = buffer[i];
            int j = i - 1;
            while (j >= 0 && buffer[j] > value)
            {
                buffer[j + 1] = buffer[j];
                j--;
            }
            buffer[j + 1] = value;
        }
        int rank = (int)Math.Ceiling(quantile * n) - 1;
        if (rank < 0) rank = 0;
        else if (rank >= n) rank = n - 1;
        return buffer[rank];
    }

    private static Func<(long Hits, long Misses)>? cacheTotalsProvider;

    /// <summary>由模组入口绑定累计值读取函数。若采样已开始，只从首次绑定时起计算增量。</summary>
    internal static void BindCacheTotalsProvider(Func<(long Hits, long Misses)> provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        if (cacheTotalsProvider != null) return;
        cacheTotalsProvider = provider;
        if (Enabled) SumCacheStats(out cacheBaselineHits, out cacheBaselineMisses);
    }

    // 绑定前按空集合处理。值元组同时返回两个计数，采样时无需创建快照对象。
    private static void SumCacheStats(out long hits, out long misses) =>
        (hits, misses) = cacheTotalsProvider?.Invoke() ?? default;

    /// <summary>
    /// 把各缓存自上次快照以来的命中增量并入采样窗口，再更新基线。
    /// 单次调用本身不分配，也不访问游戏对象；只在采样启用时结算。
    /// </summary>
    private static void AccumulateCacheDelta()
    {
        if (!Enabled) return;
        SumCacheStats(out long rawHits, out long rawMisses);
        // 缓存自身可能被清空计数；负数按 0 处理并把基线拉回当前值。
        long deltaHits = rawHits >= cacheBaselineHits ? rawHits - cacheBaselineHits : 0;
        long deltaMisses = rawMisses >= cacheBaselineMisses ? rawMisses - cacheBaselineMisses : 0;
        cacheBaselineHits = rawHits;
        cacheBaselineMisses = rawMisses;
        cacheHits += deltaHits;
        cacheMisses += deltaMisses;
        counters[(int)PerfCounter.CacheHits] = cacheHits;
        counters[(int)PerfCounter.CacheMisses] = cacheMisses;
    }

    /// <summary>刷新采样窗口内的缓存命中统计；停止后保持冻结值。</summary>
    internal static void RefreshCacheStats() => AccumulateCacheDelta();

    /// <summary>仅在复制报告时格式化文本；原始计时单位是 Stopwatch 时间戳，不是游戏刻。</summary>
    internal static string Report()
    {
        RefreshCacheStats();
        const string format = "F4";
        double ms = 1000d / Stopwatch.Frequency;
        var sb = new StringBuilder(1536);
        sb.AppendLine("QING_Perf_ReportTitle".Translate().ToString()).AppendLine("QING_Perf_ReportColumns".Translate().ToString());
        long ticks = Math.Max(1, ElapsedTicks);
        double scale = 1000d / ticks;
        sb.Append(ElapsedTicks).Append('\t').Append((TotalTicks * ms).ToString(format)).Append('\t')
            .Append((PeakTicks * ms).ToString(format)).Append('\t').Append(TotalBytes.ToString()).Append('\t')
            .Append((TotalTicks * ms * scale).ToString(format)).Append('\t')
            .AppendLine((TotalBytes * scale).ToString("F1"));
        if (ElapsedTicks > WarmTicks)
        {
            long steady = ElapsedTicks - WarmTicks;
            sb.Append("QING_Perf_Steady".Translate().ToString()).Append('\t').Append(steady).Append('\t')
                .Append((warmTime * ms * 1000 / steady).ToString(format)).Append('\t')
                .AppendLine((warmBytes * 1000d / steady).ToString("F1"));
        }
        // 保留原始汇总；将帧驱动和其余模块按各自工作量另列，方便比较不同镜头的报告。
        sb.AppendLine("QING_Perf_RenderSplit".Translate().ToString());
        AppendSplit("QING_Perf_RenderAll", ticks, TotalTicks, shieldTime, shieldCalls);
        if (ElapsedTicks > WarmTicks)
            AppendSplit("QING_Perf_RenderSteady", ElapsedTicks - WarmTicks, warmTime, warmShieldTime, warmShieldCalls);

        void AppendSplit(string key, long span, long total, long render, long calls)
        {
            sb.Append(key.Translate().ToString()).Append('\t')
                .Append(((total - render) * ms * 1000 / span).ToString(format)).Append('\t')
                .Append((render * ms * 1000 / span).ToString(format)).Append('\t').Append(calls).Append('\t')
                .AppendLine(calls == 0 ? "—" : (render * ms * 1000 / calls).ToString(format));
        }
        sb.Append("QING_Perf_ReportModules".Translate().ToString()).Append('\t').AppendLine("QING_Perf_ColdColumns".Translate().ToString());
        for (int i = 0; i < Count; i++)
        {
            double total = Time(i) * ms;
            sb.Append(ModuleLabel(i)).Append('\t').Append(Calls(i)).Append('\t')
                .Append(total.ToString(format)).Append('\t')
                .Append((SelfTime(i) * ms).ToString(format)).Append('\t')
                .Append((total / Math.Max(1L, Calls(i))).ToString(format)).Append('\t')
                .Append((Percentile(i, 0.95) * ms).ToString(format)).Append('\t')
                .Append((Peak(i) * ms).ToString(format)).Append('\t').Append(PeakTick(i)).Append('\t')
                .Append(Bytes(i)).Append('\t').Append(rows[i].SelfBytes).Append('\t')
                .Append((rows[i].First * ms).ToString(format)).Append('\t')
                .Append(((rows[i].Time - rows[i].First) * ms / Math.Max(1L, Calls(i) - 1)).ToString(format)).Append('\t')
                .Append((rows[i].LaterPeak * ms).ToString(format)).Append('\t').Append(rows[i].FirstBytes).Append('\t')
                .AppendLine(((rows[i].Bytes - rows[i].FirstBytes) / (double)Math.Max(1L, Calls(i) - 1)).ToString("F1"));
        }
        for (int i = 0; i < CounterCount; i++)
            sb.Append(CounterLabel(i)).Append('\t').AppendLine(Value(i).ToString());
        if (firstLimbConflict != null)
            sb.Append("QING_Perf_LimbConflictDetail".Translate().ToString()).Append('\t').AppendLine(firstLimbConflict);
        AppendSegments(sb, ms, format, PerfModule.HediffMount, mountSegments, "QING_Perf_MountSegment");
        AppendSegments(sb, ms, format, PerfModule.RiseShambler, shamblerSegments, "QING_Perf_ShamblerSegment");
        AppendSegments(sb, ms, format, PerfModule.RiseResurrect, resurrectSegments, "QING_Perf_ResurrectSegment");
        if (CheckerCount > 0)
        {
            sb.AppendLine("QING_Perf_CheckerColumns".Translate().ToString());
            for (int i = 0; i < CheckerCount; i++) sb.AppendLine(CheckerLine(i, true));
        }
        PrepareDetails();
        for (int i = 0; i < DetailCount; i++) sb.AppendLine(DetailLine(i));
        sb.AppendLine("QING_Perf_ReportCaches".Translate().ToString());
        long totalAccesses = cacheHits + cacheMisses;
        double rate = totalAccesses == 0 ? 0d : cacheHits * 100d / totalAccesses;
        sb.Append("QING_Perf_CacheHits".Translate().ToString()).Append('\t').Append(cacheHits).Append('\t')
            .Append("QING_Perf_CacheMisses".Translate().ToString()).Append('\t').Append(cacheMisses).Append('\t')
            .Append("QING_Perf_CacheHitRate".Translate().ToString()).Append('\t').Append(rate.ToString("F1")).AppendLine("%");
        return sb.ToString();
    }
}
