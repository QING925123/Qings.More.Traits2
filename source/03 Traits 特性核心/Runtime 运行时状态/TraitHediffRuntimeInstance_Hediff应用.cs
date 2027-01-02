using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    public partial class TraitHediffRuntimeInstance : IExposable
    {
        #region 健康状态应用

        /// <summary>
        /// 将状态应用到指定角色
        /// </summary>
        private void ApplyToPawn(Pawn target, HediffApplicationConfig config, bool isForced = false)
        {
            if (target?.health?.hediffSet == null || config.hediffDef == null ||
                !IsValidTarget(target, config, isForced)) return;

            ApplyValidated(target, config, target.SafeGetFirstHediffOfDef(config.hediffDef));
        }

        // 范围扫描已完成阵营、年龄、距离等判断。只有实际挂载或认领成功才记录目标。
        private bool ApplyValidated(Pawn target, HediffApplicationConfig config, Hediff existing)
        {
            using var sample = PerfMonitor.MeasureApply(config.hediffDef.defName);
            if (target.health?.hediffSet == null) return false;
            if (existing != null)
            {
                // 不以同名作为所有权证明。已有原版或第三方状态仅满足条件，不接管生命周期。
                var source = FindTraitSource(existing);
                if (source == null || source.sourcePawn == null)
                {
                    PerfMonitor.Add(PerfCounter.HediffKept);
                    return false;
                }
                if (!source.HasSource(pawn, traitDef))
                {
                    if (existing is HediffWithComps shared) AttachSource(shared, target, config);
                    else source.AddSource(pawn, traitDef);
                    RememberOwned(existing);
                }
                if (config.IsRadiusEffect) PerfMonitor.Applied(true);
                else PerfMonitor.Add(PerfCounter.HediffKept);
                return config.IsRadiusEffect;
            }

            var part = GetTargetBodyPart(target, config);
            Hediff hediff;
            using (PerfMonitor.Measure(PerfModule.HediffMake))
                hediff = HediffMaker.MakeHediff(config.hediffDef, target, part);
            if (hediff == null)
            {
                PerfMonitor.Add(PerfCounter.HediffMakeFailed);
                return false;
            }

            if (hediff is HediffWithComps hwc)
            {
                bool autoDisappear = config.hediffAutoDisappearTicks > 0 && config.IsRadiusEffect;
                // 没有 XML 组件时只为实际会附加的来源、消失及视觉组件留空间。
                hwc.comps ??= new List<HediffComp>(1 + (autoDisappear ? 1 : 0) +
                    (target == pawn && config.effectRadius > 0f ? 1 : 0));
                if (autoDisappear || config.durationTicks > 0)
                {
                    var disappears = hwc.TryGetComp<HediffComp_Disappears>();
                    if (autoDisappear && disappears == null)
                    {
                        disappears = new HediffComp_Disappears { parent = hwc };
                        hwc.comps.Add(disappears);
                    }
                    // 范围自动消失优先；普通持续时间仍只修改已有组件。
                    if (disappears != null)
                        disappears.ticksToDisappear = autoDisappear ? config.hediffAutoDisappearTicks : config.durationTicks;
                }
                if (!config.IsRadiusEffect)
                    AttachSource(hwc, target, config);
            }

            using (Patches.MountLimbEfficiency.Enter(target.health.hediffSet))
            using (PerfMonitor.MeasureMount(hediff))
                target.health.AddHediff(hediff);
            // AddDirect 通常追加到末尾；合并、拒绝、重入追加或重排仍查完整的实时列表。
            var live = target.health.hediffSet.hediffs;
            if (live.Count == 0 || (!ReferenceEquals(live[^1], hediff) && !live.Contains(hediff)))
            {
                PerfMonitor.Add(PerfCounter.HediffRejected);
                return false;
            }
            PerfMonitor.Applied(false, target.thingIDNumber);
            if (config.IsRadiusEffect && hediff is HediffWithComps added)
                AttachSource(added, target, config);
            // 检查是否配置了只赋予一次
            if (hediff is not HediffWithComps)
                externalSources.GetValue(hediff, static _ => new HediffComp_TraitSource()).AddSource(pawn, traitDef);
            RememberOwned(hediff);

            if (config.applyOnce)
            {
                appliedOnceHediffs.Add(config.hediffDef);
            }

            // 显示自定义消息
            ShowHediffAddedMessage(target, config);
            return true;
        }

        // 外部状态不修改 Def。弱键在原实例被替换后不会继承到同名的新状态上。
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Hediff, HediffComp_TraitSource> externalSources = new();
        private List<Hediff> ownedInstances;

        internal static HediffComp_TraitSource FindTraitSource(Hediff h) =>
            h.TryGetComp<HediffComp_TraitSource>() ?? (externalSources.TryGetValue(h, out var source) ? source : null);

        private int nextOwnedPrune;

        internal void RefreshOwnedHediffCaches()
        {
            if (ownedInstances == null) return;
            foreach (var hediff in ownedInstances)
                if (hediff?.pawn is { Dead: false } target && target != pawn &&
                    target.health?.hediffSet is { } set && set.hediffs.Contains(hediff))
                    TraitSilence.RefreshHediffCaches(target);
        }

        private void RememberOwned(Hediff h)
        {
            // 仅在新实例或新增来源时调用。限频清除被外部移除的引用，避免范围挂载时逐个全查。
            ownedInstances ??= new List<Hediff>(h.pawn == pawn ? 1 : 4);
            int now = GenTicks.TicksGame;
            if (now >= nextOwnedPrune)
            {
                ownedInstances.RemoveAll(static old => old?.pawn?.health?.hediffSet?.hediffs.Contains(old) != true);
                nextOwnedPrune = now + 600;
            }
            ownedInstances.Add(h);
        }

        // 旧档只保留状态自身来源时，补回反向引用，确保再次保存和离开范围时能正确释放。
        internal void RestoreOwnership(Hediff effect, HediffApplicationConfig config)
        {
            // 常规读档已按引用重建范围目标，避免逐个目标重复线性查找。
            if (config.IsRadiusEffect && !GetAffectedPawnsSet(effect.def).Add(effect.pawn)) return;
            if (ownedInstances?.Contains(effect) != true) (ownedInstances ??= []).Add(effect);
        }

        private void ExposeOwned()
        {
            if (Scribe.mode == LoadSaveMode.Saving)
                ownedInstances?.RemoveAll(h => h?.pawn?.health?.hediffSet?.hediffs.Contains(h) != true ||
                    FindTraitSource(h)?.HasSource(pawn, traitDef) != true);
            if (Scribe.mode == LoadSaveMode.Saving && ownedInstances is not { Count: > 0 }) return;
            Scribe_Collections.Look(ref ownedInstances, "qingOwnedInstances", LookMode.Reference);
            if (Scribe.mode != LoadSaveMode.PostLoadInit || ownedInstances == null || pawn == null || traitDef == null) return;
            foreach (var h in ownedInstances)
            {
                if (h?.pawn?.health?.hediffSet?.hediffs.Contains(h) != true) continue;
                var source = FindTraitSource(h);
                if (source == null && h is HediffWithComps comps)
                {
                    comps.comps ??= [];
                    source = new HediffComp_TraitSource { parent = comps };
                    comps.comps.Add(source);
                }
                source ??= externalSources.GetValue(h, static _ => new HediffComp_TraitSource());
                source.AddSource(pawn, traitDef);
                if (extension?.hediffApplications != null)
                    foreach (var cfg in extension.hediffApplications)
                        if (cfg?.hediffDef == h.def && cfg.IsRadiusEffect) GetAffectedPawnsSet(h.def).Add(h.pawn);
            }
        }

        // 工作器在通用调度前自行创建状态时，也要留下同样的来源证据。禁止凭同名认领已有状态。
        internal static void MarkCreatedEffect(HediffWithComps hediff, Pawn pawn, TraitDef traitDef)
        {
            hediff.comps ??= [];
            var source = hediff.TryGetComp<HediffComp_TraitSource>();
            if (source == null)
            {
                source = new HediffComp_TraitSource { parent = hediff };
                hediff.comps.Add(source);
            }
            source.AddSource(pawn, traitDef);
        }

        private void AttachSource(HediffWithComps hediff, Pawn target, HediffApplicationConfig config)
        {
            using var sample = PerfMonitor.Measure(PerfModule.HediffSource);
            MarkCreatedEffect(hediff, pawn, traitDef);

            // 动态组件不会由原版 InitializeComps 恢复。读档重扫时也要给实际施放者补回视觉组件。
            if (target != pawn || config.effectRadius <= 0f) return;
            using var visualSample = PerfMonitor.Measure(PerfModule.HediffVisual);
            var visual = hediff.TryGetComp<HediffComp_TraitDraftVisualEffect>();
            if (visual == null)
            {
                var props = new HediffCompProperties_TraitDraftVisualEffect
                {
                    effectRadius = config.effectRadius,
                    affectAllies = config.affectAllies,
                    affectEnemies = config.affectEnemies,
                    affectEveryone = config.affectEveryone,
                    affectAnimals = config.affectAnimals,
                    onlyWhenDrafted = config.onlyWhenDrafted,
                    drawConnectionLines = config.drawConnectionLines
                };
                visual = new HediffComp_TraitDraftVisualEffect { parent = hediff, props = props };
                hediff.comps.Add(visual);
            }
            visual.Activate();
        }

        /// <summary>
        /// 显示健康状态添加消息
        /// </summary>
        private void ShowHediffAddedMessage(Pawn target, HediffApplicationConfig config)
        {
            // 检查是否配置了自定义消息
            if (string.IsNullOrEmpty(config.customHediffAddedMessage)) return;

            // 检查是否启用通知
            if (!Qing_Mod.Settings.ShowTraitNotifications) return;

            // 检查目标是否在当前地图
            if (target.Map == null || target.Map != Find.CurrentMap) return;

            // 检查是否只显示一次
            if (config.showMessageOnce)
            {
                var shownSet = GetShownMessageSet(config.hediffDef);
                if (shownSet.Contains(target)) return; // 已显示过，跳过
                shownSet.Add(target);
            }

            // 显示消息
            using var notice = PerfMonitor.Measure(PerfModule.HediffNotice);
            Messages.Message(config.customHediffAddedMessage.Translate(target.Named("PAWN")), target, MessageTypeDefOf.NeutralEvent);
        }

        private HashSet<Pawn> candidateBuffer;
        private List<Pawn> radiusBuffer;

        private void ApplyRadiusEffect(HediffApplicationConfig config, bool isForced = false)
        {
            Map map = pawn.Map;
            if (map == null) return;

            if (config.onlyGiveToSlaves && map.mapPawns.SlavesOfColonySpawned.Count == 0)
            {
                if (affectedPawns.TryGetValue(config.hediffDef, out var previous) && previous is { Count: > 0 })
                    RemoveAllHediffsForApplication(config);
                return;
            }

            using var sample = PerfMonitor.Measure(PerfModule.Radius);
            IReadOnlyList<Pawn> candidates = map.mapPawns.AllPawnsSpawned;
            if (config.onlyOwnedMechanoids)
            {
                // OverseenPawns 包含断开控制但仍保留监督关系的机械体。
                if (ModsConfig.BiotechActive && pawn.mechanitor != null)
                    candidates = pawn.mechanitor.OverseenPawns;
            }
            else if (config.onlyGiveToSlaves)
            {
                candidates = map.mapPawns.SlavesOfColonySpawned;
            }
            List<Pawn> subset = null;
            if (!config.affectWholeMap && !config.onlyOwnedMechanoids && !config.onlyGiveToSlaves &&
                candidates.Count >= 128 && config.effectRadius >= 0 && config.effectRadius <= 512)
            {
                subset = radiusBuffer ?? new List<Pawn>();
                radiusBuffer = null;
                RadiusGrid.Collect(map, candidates, pawn.Position, config.effectRadius, subset);
                candidates = subset;
            }
            PerfMonitor.Add(PerfCounter.RadiusCandidates, candidates.Count);

            float radiusSquared = config.effectRadius * config.effectRadius;
            var affected = GetAffectedPawnsSet(config.hediffDef);
            // 回调可能重入，使用期间把缓冲从实例上摘下。
            var valid = candidateBuffer ?? [];
            candidateBuffer = null;
            try
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    Pawn target = candidates[i];
                    if (target == null || target.Dead || !target.Spawned || target.Map != map) continue;
                    if (!config.affectWholeMap && DistanceSquared(target.Position, pawn.Position) > radiusSquared) continue;
                    PerfMonitor.Add(PerfCounter.RadiusValid);
                    if (!IsValidTarget(target, config, isForced)) continue;

                    // 状态可能被外部移除后由另一施放者重建，此时旧集合仍含目标，须重新认领。
                    var existing = target.SafeGetFirstHediffOfDef(config.hediffDef);
                    if (existing == null || FindTraitSource(existing)?.HasSource(pawn, traitDef) != true)
                    {
                        if (!ApplyValidated(target, config, existing)) continue;
                    }
                    else if (config.hediffAutoDisappearTicks > 0)
                    {
                        RefreshDisappearTime(target, config);
                    }
                    valid.Add(target);
                    affected.Add(target);
                }

                CleanupAffectedPawns(config, config.hediffAutoDisappearTicks > 0 ? null : valid);
            }
            finally
            {
                valid.Clear();
                candidateBuffer = valid;
                if (subset != null) { subset.Clear(); radiusBuffer = subset; }
            }
        }

        /// <summary>平方距离比较，避免每次范围判断开平方。</summary>
        private static float DistanceSquared(IntVec3 a, IntVec3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return dx * dx + dz * dz;
        }

        /// <summary>
        /// 刷新目标的Hediff消失时间（用于自动消失模式）
        /// </summary>
        private void RefreshDisappearTime(Pawn target, HediffApplicationConfig config)
        {
            if (target?.health?.hediffSet == null || config.hediffDef == null) return;

            var hediff = target.SafeGetFirstHediffOfDef(config.hediffDef);
            if (hediff == null) return;

            var sourceComp = hediff.TryGetComp<HediffComp_TraitSource>();
            if (sourceComp?.HasSource(pawn, traitDef) != true) return;

            var disappearsComp = hediff.TryGetComp<HediffComp_Disappears>();
            if (disappearsComp != null)
            {
                disappearsComp.ticksToDisappear = config.hediffAutoDisappearTicks;
            }
        }

        #endregion
    }

    // 地图内共享一刻的粗筛快照。只存序号和坐标，结果按原名单顺序提交。
    internal sealed class RadiusGrid
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Map, RadiusGrid> grids = new();
        private int tick = -1, count, revision;
        private int[] heads = [], next = [], bucket = [];
        private int width, height;
        private ulong[] selected = [];
        // 旧版从 4096 个候选开始精筛。保留此边界，独立选择执行方式。
        private const int ExactThreshold = 4096;
        private const int JobThreshold = 65536;
        private const int JobBatch = 4096;
        private readonly List<int> hits = new();
        private readonly Distances math = new();
        private static bool jobsDisabled;

        private sealed class Distances
        {
            internal int[] x = [], z = [];
            internal float[] squared = [];
            internal int cx, cz;
            internal void Compute(int i)
            {
                float dx = x[i] - cx, dz = z[i] - cz;
                squared[i] = dx * dx + dz * dz;
            }
        }

        // 只用于选择查询路径。命中时仍须检查位置，名单版本不覆盖同刻传送。
        internal static bool IsWarm(Map map, int size) =>
            grids.TryGetValue(map, out var g) && g.tick == GenTicks.TicksGame &&
            g.count == size && g.revision == MapTraitCache.RosterRevision;

        internal static bool Collect(Map map, IReadOnlyList<Pawn> list, IntVec3 center, float radius, List<Pawn> output, bool requireSingleCell = false)
        {
            using var sample = PerfMonitor.Measure(PerfModule.RadiusGrid);
            var g = grids.GetValue(map, static _ => new RadiusGrid());
            int width = (map.Size.x + 15) >> 4, height = (map.Size.z + 15) >> 4;
            int r = (int)System.Math.Ceiling(radius);
            int left = System.Math.Max(0, (center.x - r) >> 4), right = System.Math.Min(width - 1, (center.x + r) >> 4);
            int top = System.Math.Max(0, (center.z - r) >> 4), bottom = System.Math.Min(height - 1, (center.z + r) >> 4);
            bool all = (right - left + 1) * (bottom - top + 1) * 2 >= width * height;
            // 大范围本来就按原名单查询，不必构建或核对桶。附近检测仍须排除多格角色。
            if (!all || requireSingleCell)
            {
                if (!g.Validate(list, width, height, requireSingleCell)) return false;
                if (!all) g.Gather(left, right, top, bottom);
            }
            g.Query(list, center, radius, output, all);
            return true;
        }

        // 每个位置只读一次。跨桶时直接用本轮序号重建链表，避免重新访问整张角色名单。
        private bool Validate(IReadOnlyList<Pawn> list, int columns, int rows, bool requireSingleCell)
        {
            bool changed = tick != GenTicks.TicksGame || count != list.Count ||
                revision != MapTraitCache.RosterRevision || width != columns || height != rows;
            int size = list.Count;
            using (PerfMonitor.Measure(PerfModule.GridValidate))
            {
                if (bucket.Length < size) bucket = new int[System.Math.Max(size, bucket.Length * 2)];
                for (int i = 0; i < size; i++)
                {
                    var target = list[i];
                    int cell = -1;
                    if (target != null)
                    {
                        if (requireSingleCell)
                        {
                            var dims = target.def.size;
                            if (dims.x > 1 || dims.z > 1)
                            {
                                // 前缀可能已覆盖，下一次不能复用旧链表。
                                tick = -1;
                                PerfMonitor.Add(PerfCounter.GridChecked, i + 1);
                                return false;
                            }
                        }
                        var pos = target.Position;
                        int x = pos.x >> 4, z = pos.z >> 4;
                        if ((uint)x < columns && (uint)z < rows) cell = x + z * columns;
                    }
                    if (changed || bucket[i] != cell)
                    {
                        changed = true;
                        bucket[i] = cell;
                    }
                }
                PerfMonitor.Add(PerfCounter.GridChecked, size);
            }
            if (changed) Build(columns, rows, size);
            else PerfMonitor.Add(PerfCounter.GridReuse);
            return true;
        }

        private void Build(int columns, int rows, int size)
        {
            width = columns;
            height = rows;
            if (heads.Length != width * height) heads = new int[width * height];
            System.Array.Fill(heads, -1);
            if (next.Length < size) next = new int[bucket.Length];
            for (int i = 0; i < size; i++)
            {
                int cell = bucket[i];
                if (cell < 0) continue;
                next[i] = heads[cell];
                heads[cell] = i;
            }
            count = size;
            revision = MapTraitCache.RosterRevision;
            tick = GenTicks.TicksGame;
            PerfMonitor.Add(PerfCounter.GridBuild);
        }

        // 按名单序号置位，再顺序取出命中项，避免对密集区域的候选做比较排序。
        private void Gather(int left, int right, int top, int bottom)
        {
            using var sample = PerfMonitor.Measure(PerfModule.GridOrder);
            int words = (count + 63) >> 6;
            if (selected.Length < words) selected = new ulong[System.Math.Max(words, selected.Length * 2)];
            System.Array.Clear(selected, 0, words);
            for (int z = top; z <= bottom; z++)
                for (int x = left; x <= right; x++)
                    for (int i = heads[z * width + x]; i >= 0; i = next[i])
                        selected[i >> 6] |= 1UL << (i & 63);
            hits.Clear();
            for (int word = 0; word < words; word++)
                for (ulong bits = selected[word]; bits != 0; bits &= bits - 1)
                    hits.Add((word << 6) + System.Numerics.BitOperations.TrailingZeroCount(bits));
        }

        private void Query(IReadOnlyList<Pawn> list, IntVec3 center, float radius, List<Pawn> output, bool all)
        {
            int n = all ? list.Count : hits.Count;
            // 小范围保留原来的粗筛，应用效果时还会实时复查目标位置。
            if (n < ExactThreshold)
            {
                PerfMonitor.Add(PerfCounter.GridCoarse);
                for (int i = 0; i < n; i++) output.Add(list[all ? i : hits[i]]);
                return;
            }
            bool parallel = n >= JobThreshold && !jobsDisabled;
            if (parallel)
            {
                using var timer = PerfMonitor.Measure(PerfModule.DistanceJob);
                using (PerfMonitor.Measure(PerfModule.JobPrepare))
                {
                    if (math.x.Length < n)
                    {
                        math.x = new int[n * 2];
                        math.z = new int[n * 2];
                        math.squared = new float[n * 2];
                    }
                    math.cx = center.x;
                    math.cz = center.z;
                    for (int i = 0; i < n; i++)
                    {
                        var pos = list[all ? i : hits[i]]?.Position ?? center;
                        math.x[i] = pos.x;
                        math.z[i] = pos.z;
                    }
                }
                try
                {
                    using (PerfMonitor.Measure(PerfModule.JobRun))
                        Waylith.Jobs.WaylithJobRuntime.For(0, n, math.Compute, JobBatch);
                    PerfMonitor.Add(PerfCounter.DistanceParallel);
                    PerfMonitor.Add(PerfCounter.JobPoints, n);
                }
                catch (System.Exception ex)
                {
                    parallel = false;
                    jobsDisabled = true;
                    Log.Warning("[QING] Distance jobs disabled: " + ex.Message);
                }
            }
            float limit = radius * radius;
            using var finish = PerfMonitor.Measure(parallel ? PerfModule.JobCollect : PerfModule.DistanceSerialScan);
            if (!parallel) PerfMonitor.Add(PerfCounter.DistanceSerial);
            for (int i = 0; i < n; i++)
            {
                var target = list[all ? i : hits[i]];
                if (parallel)
                {
                    if (math.squared[i] <= limit) output.Add(target);
                }
                else
                {
                    // 任务不可用时也按原顺序精筛，绝不读取可能只写了一部分的结果。
                    var pos = target?.Position ?? center;
                    float dx = pos.x - center.x, dz = pos.z - center.z;
                    if (dx * dx + dz * dz <= limit) output.Add(target);
                }
            }
        }
    }
}
