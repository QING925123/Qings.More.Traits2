#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using QING_Traits.History;

namespace QING_Traits.ConditionCheckers;

/// <summary>现有关系按当前角色查询，历史按动物编号去重，死亡数按事件统计。</summary>
internal sealed class PawnAnimalBondChecker : RuleChecker
{
    // 仅记录 Def，归还时清空。按线程借用，嵌套调用不会重写外层集合。
    [ThreadStatic] private static HashSet<ThingDef>? freeSpecies;
    private readonly ThingDef[] races;
    private readonly PawnKindDef[] kinds;
    private readonly bool past, sameMap, alive, trackSpecies;
    private readonly (int Min, int Max) count;
    private readonly RuleRange distinct, lost, deaths;
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<PawnTraitHistory, Stats> cache = new();

    private sealed class Stats
    {
        internal int Version = -1;
        internal int Total, Lost, Deaths;
        internal HashSet<string>? Races;
    }

    internal PawnAnimalBondChecker(RuleArgs args) : base("PawnAnimalBond")
    {
        races = args.Defs<ThingDef>("raceDef", true);
        kinds = args.Defs<PawnKindDef>("pawnKindDef", true);
        past = args.Flag("history");
        sameMap = args.Flag("sameMap");
        if (past && (sameMap || args.Has("aliveOnly"))) throw new ArgumentException("历史模式不推断动物现状");
        alive = !args.Has("aliveOnly") || args.Flag("aliveOnly");
        bool bounded = args.Has("minDistinct") || args.Has("maxDistinct") ||
                       args.Has("minLost") || args.Has("maxLost") || args.Has("minDeaths") || args.Has("maxDeaths");
        count = args.Counts(initial: bounded ? 0 : 1);
        distinct = args.Range("Distinct", 0, int.MaxValue);
        trackSpecies = distinct.Min > 0 || distinct.Max < int.MaxValue;
        if (past)
        {
            lost = args.Range("Lost", 0, int.MaxValue);
            deaths = args.Range("Deaths", 0, int.MaxValue);
        }
        if (distinct.Min < 0 || lost.Min < 0 || deaths.Min < 0 || Array.Exists(races, r => r.race?.Animal != true))
            throw new ArgumentException("需要动物种族及非负数量");
    }

    private static bool Accept<T>(T[] defs, string name) where T : Def
    {
        if (defs.Length == 0) return true;
        foreach (var d in defs) if (d.defName == name) return true;
        return false;
    }

    private Stats ReadPast(PawnTraitHistory history)
    {
        var data = cache.GetOrCreateValue(history);
        if (data.Version == history.BondVersion) return data;
        data.Total = data.Lost = data.Deaths = 0;
        data.Races?.Clear();
        if (history.Bonds != null)
            foreach (var record in history.Bonds.Values)
            {
                if (record == null || !Accept(races, record.Race) || !Accept(kinds, record.Kind)) continue;
                data.Total++;
                if (trackSpecies) (data.Races ??= []).Add(record.Race);
                if (record.Lost) data.Lost++;
                data.Deaths += record.Deaths;
            }
        data.Version = history.BondVersion;
        return data;
    }

    // 历史带版本号；当前关系可能在同一刻新增后马上触发事件，不能复用旧结果。
    protected override bool UseTickCache => false;
    protected override bool DoCheck(ConditionCheckContext context) => Evaluate(context.Pawn, null);
    public override void CollectProgress(Pawn pawn, List<CheckerProgress> output) => Evaluate(pawn, output);

    private bool Evaluate(Pawn pawn, List<CheckerProgress>? output)
    {
        int n = 0, species = 0, missing = 0, dead = 0;
        if (past)
        {
            if (GameComponent_TraitHistory.Instance is not { } manager) return false;
            if (manager.FindPerson(pawn) is { } history)
            {
                var data = ReadPast(history);
                n = data.Total;
                species = data.Races?.Count ?? 0;
                missing = data.Lost;
                dead = data.Deaths;
            }
            if (lost.Max == int.MaxValue) CheckerProgress.Add(output, "Lost", missing, lost.Min);
            if (deaths.Max == int.MaxValue) CheckerProgress.Add(output, "Deaths", dead, deaths.Min);
        }
        else
        {
            if (pawn.relations?.DirectRelations is not { } relations || sameMap && pawn.MapHeld == null) return false;
            HashSet<ThingDef>? seen = null;
            if (trackSpecies)
            {
                seen = freeSpecies ?? new HashSet<ThingDef>();
                freeSpecies = null;
            }
            try
            {
                for (int i = 0; i < relations.Count; i++)
                {
                    var r = relations[i];
                    if (r.def != PawnRelationDefOf.Bond || r.otherPawn is not { } animal || !Matches(pawn, animal)) continue;
                    n++;
                    seen?.Add(animal.def);
                    if (output != null) continue;
                    if (n > count.Max || seen?.Count > distinct.Max) return false;
                    if (count.Max == int.MaxValue && distinct.Max == int.MaxValue &&
                        n >= count.Min && (seen?.Count ?? 0) >= distinct.Min) return true;
                }
                species = seen?.Count ?? 0;
            }
            finally
            {
                if (seen != null)
                {
                    seen.Clear();
                    freeSpecies = seen;
                }
            }
        }
        if (count.Max == int.MaxValue) CheckerProgress.Add(output, past ? "PastBonds" : "Bonds", n, count.Min);
        if (distinct.Max == int.MaxValue) CheckerProgress.Add(output, "Species", species, distinct.Min);
        return n >= count.Min && n <= count.Max && distinct.Includes(species) &&
               (!past || lost.Includes(missing) && deaths.Includes(dead));
    }

    /// <summary>以当前模式的默认范围取得唯一存活伙伴，不按地图过滤，供需要具体目标的奖励使用。</summary>
    internal static Pawn? SoleLivingAnimal(Pawn owner)
    {
        if (owner.relations?.DirectRelations is not { } relations) return null;
        Pawn? result = null;
        foreach (var r in relations)
        {
            if (r.def != PawnRelationDefOf.Bond || r.otherPawn is not { Dead: false } animal ||
                !animal.RaceProps.Animal) continue;
            if (result != null) return null;
            result = animal;
        }
        return result;
    }

    private bool Matches(Pawn pawn, Pawn animal) => animal.RaceProps.Animal && (!alive || !animal.Dead) &&
        (!sameMap || animal.MapHeld == pawn.MapHeld) && Accept(races, animal.def.defName) &&
        Accept(kinds, animal.kindDef.defName);
}
