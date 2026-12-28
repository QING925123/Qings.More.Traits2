#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers;

/// <summary>解析时筛选项目。完成状态随研究事件刷新，单项进度仍按刻读取。</summary>
internal sealed class ResearchProgressChecker : RuleChecker
{
    // 只共享变化编号。通知路径不分配集合，也不主动遍历检测器。
    private static int revision;
    internal static void Invalidate() => revision++;

    private sealed class Snapshot
    {
        internal RuleSnapshotStamp Stamp;
        internal bool Result;
        internal int Completed;
    }

    // 仅保留弱键，读档即使 tick 相同也不能复用上一局的进度。
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Game, Snapshot> snapshots = new();
    private readonly ResearchProjectDef[] projects;
    private readonly int required;
    private readonly bool aggregate, partial;
    private readonly RuleRange progress;
    private readonly (int Min, int Max) counts;

    internal ResearchProgressChecker(RuleArgs args) : base("ResearchProgress")
    {
        bool level = args.Has("techLevel");
        if (level == args.Has("researchDef")) throw new ArgumentException("researchDef 和 techLevel 必须二选一");
        var tech = args.Choice("techLevel", TechLevel.Undefined);
        bool official = args.Flag("officialOnly");
        var excluded = args.Defs<ResearchProjectDef>("exclude", true);
        var selected = new List<ResearchProjectDef>();
        IEnumerable<ResearchProjectDef> candidates = level
            ? DefDatabase<ResearchProjectDef>.AllDefsListForReading : args.Defs<ResearchProjectDef>("researchDef");
        foreach (var project in candidates)
        {
            if (level && project.techLevel != tech) continue;
            if (official && project.modContentPack?.IsOfficialMod != true) continue;
            if (Array.IndexOf(excluded, project) < 0) selected.Add(project);
        }
        projects = selected.ToArray();
        if (projects.Length == 0) throw new ArgumentException("筛选后没有科技项目");
        aggregate = level || args.Has("minCount") || args.Has("maxCount") ||
                    args.Has("minPercent") || args.Has("maxPercent");
        if (aggregate)
        {
            bool bounded = args.Has("minCount") || args.Has("maxCount") ||
                           args.Has("minPercent") || args.Has("maxPercent");
            counts = args.Counts(initial: bounded ? 0 : projects.Length);
            progress = args.Range("Percent", 0, 100);
        }
        else
        {
            required = args.Required(projects.Length);
            partial = args.Has("minProgress") || args.Has("maxProgress");
            progress = args.Range("Progress", 0, 100);
        }
        if (progress.Min < 0 || progress.Max > 100) throw new ArgumentException("百分比必须在 0 到 100 之间");
    }

    // 结果已经按存档共享，不再额外为每个角色存一份相同结果。
    protected override bool UseTickCache => false;

    protected override bool DoCheck(ConditionCheckContext context) => Read(null);
    public override void CollectProgress(Pawn pawn, List<CheckerProgress> output) => Read(output);

    private bool Read(List<CheckerProgress>? output)
    {
        var game = Current.Game;
        if (game?.researchManager == null || game.tickManager == null) return false;
        var snapshot = snapshots.GetOrCreateValue(game);
        int tick = game.tickManager.TicksGame;
        int version = revision;
        if (!snapshot.Stamp.Fresh(tick, version, live: partial))
        {
            snapshot.Result = Evaluate(snapshot);
            snapshot.Stamp.Mark(tick, version);
        }
        if (output != null && aggregate)
        {
            if (counts.Max == int.MaxValue) CheckerProgress.Add(output, "Projects", snapshot.Completed, counts.Min);
            if (progress.Max == 100) CheckerProgress.Add(output, "Research", 100f * snapshot.Completed / projects.Length, progress.Min);
        }
        else if (output != null && required == projects.Length && progress.Max == 100)
            foreach (var project in projects)
                CheckerProgress.Add(output, "Research", 100f * project.ProgressPercent, partial ? progress.Min : 100, project);
        return snapshot.Result;
    }

    private bool Evaluate(Snapshot snapshot)
    {
        int hits = 0;
        for (int i = 0; i < projects.Length; i++)
        {
            var p = projects[i];
            if (partial ? progress.Includes(p.ProgressPercent * 100f) : p.IsFinished) hits++;
            if (aggregate) continue;
            if (hits > 0 && hits >= required) return required > 0;
            if (hits + projects.Length - i - 1 < required) return false;
        }
        if (!aggregate) return required == 0;
        snapshot.Completed = hits;
        return hits >= counts.Min && hits <= counts.Max && progress.Includes(100f * hits / projects.Length);
    }
}
