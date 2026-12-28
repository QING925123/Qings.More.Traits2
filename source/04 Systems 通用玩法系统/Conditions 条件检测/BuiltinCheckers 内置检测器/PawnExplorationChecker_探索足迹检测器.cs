#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using QING_Traits.History;

namespace QING_Traits.ConditionCheckers;

/// <summary>查询本人曾经实际进入的地图；指定的每个目标都必须到访。</summary>
internal sealed class PawnExplorationChecker : RuleChecker
{
    private readonly bool away, space;
    private readonly BiomeDef[] biomes;
    private readonly LandmarkDef[] landmarks;
    private readonly TileMutatorDef[] mutators;
    private readonly int minMaps, minTiles, minBiomes, minLandmarks, minMutators;

    internal PawnExplorationChecker(RuleArgs args) : base("PawnExploration")
    {
        away = args.Flag("excludeHome");
        space = args.Flag("requireSpace");
        biomes = args.Defs<BiomeDef>("biomeDef", true);
        landmarks = args.Defs<LandmarkDef>("landmarkDef", true);
        mutators = args.Defs<TileMutatorDef>("mutatorDef", true);
        minMaps = args.Count("minMapCount", 0);
        minTiles = args.Count("minTileCount", 0);
        minBiomes = args.Count("minBiomeCount", 0);
        minLandmarks = args.Count("minLandmarkCount", 0);
        minMutators = args.Count("minMutatorCount", 0);
        if (!space && biomes.Length + landmarks.Length + mutators.Length == 0 &&
            (minMaps | minTiles | minBiomes | minLandmarks | minMutators) == 0)
            throw new ArgumentException("缺少探索目标");
    }

    private Footprints? Get(Pawn pawn)
    {
        var row = GameComponent_TraitHistory.Instance?.FindPerson(pawn);
        return away ? row?.Away : row?.All;
    }

    // 集合查询已是常数开销，不额外缓存每个角色的结果，以便同刻换图后立即可用。
    protected override bool UseTickCache => false;

    protected override bool DoCheck(ConditionCheckContext context)
    {
        var seen = Get(context.Pawn);
        if (seen == null || (space && (!ModsConfig.OdysseyActive || !seen.Space)) ||
            seen.Maps.Count < minMaps || seen.Tiles.Count < minTiles || seen.Biomes.Count < minBiomes ||
            seen.Landmarks.Count < minLandmarks || seen.Mutators.Count < minMutators) return false;
        foreach (var d in biomes) if (!seen.Biomes.Contains(d.defName)) return false;
        foreach (var d in landmarks) if (!seen.Landmarks.Contains(d.defName)) return false;
        foreach (var d in mutators) if (!seen.Mutators.Contains(d.defName)) return false;
        return true;
    }

    public override void CollectProgress(Pawn pawn, List<CheckerProgress> output)
    {
        var seen = Get(pawn);
        CheckerProgress.Add(output, "Maps", seen?.Maps.Count ?? 0, minMaps);
        CheckerProgress.Add(output, "Tiles", seen?.Tiles.Count ?? 0, minTiles);
        CheckerProgress.Add(output, "Biomes", seen?.Biomes.Count ?? 0, minBiomes);
        CheckerProgress.Add(output, "Landmarks", seen?.Landmarks.Count ?? 0, minLandmarks);
        CheckerProgress.Add(output, "Mutators", seen?.Mutators.Count ?? 0, minMutators);
    }
}
