#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers;

/// <summary>按 Def 查地图物件索引。无指定建筑时只遍历建筑列表，按配置跨角色复用结果。</summary>
internal sealed class ColonyBuildingChecker : RuleChecker
{
    // 只共享变化编号。通知路径不分配集合，也不主动遍历检测器。
    private static int revision;
    internal static void Invalidate() => revision++;

    private sealed class Snapshot
    {
        internal RuleSnapshotStamp Stamp;
        internal bool Result;
        internal readonly Dictionary<ThingDef, int> Counts = new();
        internal int Total;
    }

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Snapshot> cache = new();
    private readonly bool homeMaps, playerOnly, powered, usable;
    private readonly ThingDef[] defs;
    private readonly ThingCategoryDef[] categories;
    private readonly (int Min, int Max)[] limits;
    private readonly int required;
    private readonly (int Min, int Max) total;
    private readonly RuleRange distinct;
    protected override bool UseTickCache => false;

    internal ColonyBuildingChecker(RuleArgs args) : base("ColonyBuilding")
    {
        var scope = args.Choice("scope", ColonyScope.CurrentMap);
        if (scope == ColonyScope.AllColonists) throw new ArgumentException("建筑范围只支持 CurrentMap 或 HomeMaps");
        homeMaps = scope == ColonyScope.HomeMaps;
        playerOnly = !args.Has("playerOnly") || args.Flag("playerOnly");
        powered = args.Flag("requirePower");
        usable = args.Flag("requireUsable");
        defs = args.Defs<ThingDef>("buildingDef", true);
        categories = args.Defs<ThingCategoryDef>("buildingCategory", true);
        // 只指定总量时，建筑列表是候选集合。显式分项条件或 mode 才额外要求组合命中。
        bool aggregate = args.Has("minDistinct") || args.Has("maxDistinct") || args.Has("minCount") || args.Has("maxCount");
        bool perDef = !aggregate || args.Has("mode");
        limits = new (int, int)[defs.Length];
        for (int i = 0; i < defs.Length; i++)
        {
            if (defs[i].category != ThingCategory.Building) throw new ArgumentException(defs[i].defName + " 不是建筑");
            string prefix = defs[i].defName + ".";
            perDef |= args.Has(prefix + "minCount") || args.Has(prefix + "maxCount");
            limits[i] = args.Counts(prefix);
        }
        required = defs.Length > 0 && perDef ? args.Required(defs.Length) : -1;
        if (defs.Length == 0 && categories.Length == 0 && !aggregate) throw new ArgumentException("缺少建筑条件");
        total = args.Counts(initial: defs.Length == 0 && !aggregate ? 1 : 0);
        distinct = args.Range("Distinct", 0, int.MaxValue);
        if (distinct.Min < 0) throw new ArgumentException("建筑种类数不能为负");
    }

    protected override bool DoCheck(ConditionCheckContext context) => Read(context.Pawn, null);
    public override void CollectProgress(Pawn pawn, List<CheckerProgress> output) => Read(pawn, output);

    private bool Read(Pawn pawn, List<CheckerProgress>? output)
    {
        var game = Current.Game;
        var map = homeMaps ? null : pawn.MapHeld;
        if (game?.tickManager == null || (!homeMaps && map == null)) return false;
        var data = cache.GetOrCreateValue((object?)map ?? game);
        int tick = game.tickManager.TicksGame;
        int version = revision;
        if (!data.Stamp.Fresh(tick, version, homeMaps, powered || usable))
        {
            data.Counts.Clear();
            data.Total = 0;
            if (map != null) Scan(map, data);
            else
            {
                var maps = Find.Maps;
                for (int i = 0; i < maps.Count; i++)
                    if (maps[i].IsPlayerHome) Scan(maps[i], data);
            }
            data.Result = Evaluate(data);
            data.Stamp.Mark(tick, version, homeMaps);
        }
        if (output != null)
        {
            if (total.Max == int.MaxValue) CheckerProgress.Add(output, "Buildings", data.Total, total.Min);
            if (distinct.Max == int.MaxValue) CheckerProgress.Add(output, "BuildingKinds", data.Counts.Count, distinct.Min);
            if (required == defs.Length)
                for (int i = 0; i < defs.Length; i++)
                    if (limits[i].Max == int.MaxValue)
                        CheckerProgress.Add(output, "Buildings", data.Counts.GetValueOrDefault(defs[i]), limits[i].Min, defs[i]);
        }
        return data.Result;
    }

    private void Scan(Map map, Snapshot data)
    {
        if (defs.Length != 0)
        {
            for (int i = 0; i < defs.Length; i++)
            {
                var list = map.listerThings.ThingsOfDef(defs[i]);
                for (int j = 0; j < list.Count; j++)
                    if (list[j] is Building b) Add(b, data);
            }
            return;
        }
        var buildings = map.listerBuildings;
        foreach (var b in buildings.allBuildingsColonist) Add(b, data);
        if (!playerOnly)
            foreach (var b in buildings.allBuildingsNonColonist) Add(b, data);
    }

    private void Add(Building b, Snapshot data)
    {
        if (b is Frame || !b.Spawned || (playerOnly && b.Faction != Faction.OfPlayer)) return;
        if (categories.Length > 0)
        {
            bool match = false;
            for (int i = 0; i < categories.Length; i++)
                if (b.def.IsWithinCategory(categories[i])) { match = true; break; }
            if (!match) return;
        }
        if (powered || usable)
        {
            var power = b.TryGetComp<CompPowerTrader>();
            if ((powered && power == null) || power?.PowerOn == false) return;
            if (usable && (b.IsBrokenDown() || !FlickUtility.WantsToBeOn(b))) return;
        }
        data.Total++;
        data.Counts.TryGetValue(b.def, out int n);
        data.Counts[b.def] = n + 1;
    }

    private bool Evaluate(Snapshot data)
    {
        if (data.Total < total.Min || data.Total > total.Max || !distinct.Includes(data.Counts.Count)) return false;
        if (required < 0) return true;
        int hits = 0;
        for (int i = 0; i < defs.Length; i++)
        {
            data.Counts.TryGetValue(defs[i], out int n);
            if (n >= limits[i].Min && n <= limits[i].Max && ++hits >= required) return required > 0;
        }
        return required == 0;
    }
}
