#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers;

internal enum ColonyScope { CurrentMap, HomeMaps, AllColonists }

/// <summary>每份规则按地图或存档复用统计，沿用名单与基因变化共用的特性缓存版本。只存角色编号，离场角色不会被快照引用。</summary>
internal sealed class PawnColonyGeneChecker : RuleChecker
{
    private sealed class Snapshot
    {
        internal RuleSnapshotStamp Stamp;
        internal readonly HashSet<int> PopulationIds = [];
        internal readonly Dictionary<int, XenotypeDef> Members = new();
        internal readonly Dictionary<XenotypeDef, int> Types = new();
    }

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Snapshot> cache = new();
    private readonly ColonyScope scope;
    private readonly bool excludeSelf, same;
    private readonly PawnGeneChecker? filter;
    private readonly (int Min, int Max) count;
    private readonly RuleRange percent, distinct;
    protected override bool UseTickCache => false;

    internal PawnColonyGeneChecker(RuleArgs args) : base("PawnColonyGene")
    {
        scope = args.Choice("scope", ColonyScope.CurrentMap);
        excludeSelf = args.Flag("excludeSelf");
        same = args.Flag("sameXenotype");
        bool hasLimit = args.Has("minCount") || args.Has("maxCount") || args.Has("minPercent") ||
                        args.Has("maxPercent") || args.Has("minDistinct") || args.Has("maxDistinct");
        count = args.Counts(initial: hasLimit ? 0 : 1);
        percent = args.Range("Percent", 0, 100);
        distinct = args.Range("Distinct", 0, int.MaxValue);
        if (percent.Min < 0 || percent.Max > 100 || distinct.Min < 0)
            throw new ArgumentException("人数比例或种类范围无效");
        if (args.Has("geneDef") || args.Has("xenotypeDef")) filter = new PawnGeneChecker(args);
        else if (!same && !hasLimit) throw new ArgumentException("缺少群体条件");
    }

    protected override bool DoCheck(ConditionCheckContext context) => Read(context.Pawn, null);
    public override void CollectProgress(Pawn pawn, List<CheckerProgress> output) => Read(pawn, output);

    private bool Read(Pawn pawn, List<CheckerProgress>? output)
    {
        var game = Current.Game;
        if (game?.tickManager == null || !ModsConfig.BiotechActive) return false;
        Map? map = scope == ColonyScope.CurrentMap ? pawn.MapHeld : null;
        if (scope == ColonyScope.CurrentMap && map == null) return false;
        var data = cache.GetOrCreateValue((object?)map ?? game);
        int tick = game.tickManager.TicksGame;
        int version = MapTraitCache.TraitRevision;
        if (!data.Stamp.Fresh(tick, version, scope == ColonyScope.HomeMaps))
        {
            data.PopulationIds.Clear();
            data.Members.Clear();
            data.Types.Clear();
            if (map != null) Collect(map.mapPawns.FreeColonistsSpawned, data);
            else if (scope == ColonyScope.AllColonists)
                Collect(PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists_NoLodgers, data);
            else
            {
                var maps = Find.Maps;
                for (int i = 0; i < maps.Count; i++)
                    if (maps[i].IsPlayerHome) Collect(maps[i].mapPawns.FreeColonistsSpawned, data);
            }
            data.Stamp.Mark(tick, version, scope == ColonyScope.HomeMaps);
        }

        int population = data.PopulationIds.Count;
        int hits = data.Members.Count, kinds = data.Types.Count;
        var own = pawn.genes?.Xenotype;
        if (same)
        {
            if (own == null) return false;
            data.Types.TryGetValue(own, out hits);
            kinds = hits > 0 ? 1 : 0;
        }
        if (excludeSelf)
        {
            if (data.PopulationIds.Contains(pawn.thingIDNumber)) population--;
            if (data.Members.TryGetValue(pawn.thingIDNumber, out var type) && (!same || own == type))
            {
                hits--;
                if (data.Types[type] == 1) kinds--;
            }
        }
        if (output != null)
        {
            if (count.Max == int.MaxValue) CheckerProgress.Add(output, "Members", hits, count.Min);
            if (distinct.Max == int.MaxValue) CheckerProgress.Add(output, "Xenotypes", kinds, distinct.Min);
            if (percent.Max == 100) CheckerProgress.Add(output, "Proportion", population == 0 ? 0 : 100f * hits / population, percent.Min);
        }
        return hits >= count.Min && hits <= count.Max && distinct.Includes(kinds)
            && percent.Includes(population == 0 ? 0 : 100f * hits / population);
    }

    private void Collect(List<Pawn> list, Snapshot data)
    {
        for (int i = 0; i < list.Count; i++)
        {
            var p = list[i];
            if (p.IsQuestLodger() || p.Dead || !data.PopulationIds.Add(p.thingIDNumber)) continue;
            var type = p.genes?.Xenotype;
            if (type == null || (filter != null && !filter.MatchesPawn(p))) continue;
            data.Members.Add(p.thingIDNumber, type);
            data.Types.TryGetValue(type, out int n);
            data.Types[type] = n + 1;
        }
    }
}
