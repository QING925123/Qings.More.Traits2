"""抽取移动注册表、护盾缓存和范围计数的实际代码，以最小游戏替身验证行为和查询次数。"""
from pathlib import Path
import sys
import re
import subprocess
import tempfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from source_paths import read_source



def source(prefix):
    return read_source(f"{prefix}_*.cs")


def section(code, start, end):
    left = code.index(start)
    return code[left:code.index(end, left)]


def production():
    water = source("HediffComp_WaterStriding")
    hover = source("HediffComp_Hovering")
    scheduler = source("GameComponent_UnifiedTickScheduler")
    phases = re.findall(r"Register\(250, [^,]+, (\d+)", scheduler)
    assert len(phases) == len(set(phases))
    for name, comp in [("Hover", hover), ("WaterStriding", water)]:
        registry = f"QING_{name}Registry"
        assert scheduler.count(f"Register(250, {registry}.PruneStaleEntries,") == 1
        tick = section(comp, "public override void CompPostTickInterval", "\n        }")
        assert f"{registry}.Rebuild(Pawn)" in tick and "PruneStaleEntries" not in tick

    shield = source("Patch_ShieldRenderer")
    counter = source("HediffComp_RangeCounter")
    return (
        section(water, "internal static class QING_WaterStridingRegistry", "private sealed class CacheManagerImpl")
        + section(water, "public static void ClearAll()", "\n}")
        + section(shield, "internal static class ShieldRenderCache", "\n}")
        + "class Probe {\n"
        + section(hover, "public static void PruneStaleEntries()", "\n        ///")
        + section(counter, "private readonly Dictionary<(RangeCountTargetType, float), int>", "private readonly List<RangeCountTargetType> usedTargetTypesBuffer")
        + "private readonly List<RangeCountTargetType> usedTargetTypesBuffer = [];\n"
        + section(counter, "private void CollectCounts(", "#endregion")
    )


STUBS = """
#:property PublishAot=false
#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using W = QING_WaterStridingRegistry;
using S = ShieldRenderCache;
using static RangeCountTargetType;

class Game {}
static class Current { public static Game Game = new(); }
class Map {
    public Map mapPawns => this;
    public Map listerThings => this;
    public List<Pawn> AllPawnsSpawned = [], PrisonersOfColonySpawned = [], FreeColonistsSpawned = [];
    public List<Thing> bodies = [];
    public List<Thing> ThingsInGroup(ThingRequestGroup group) => bodies;
}
enum ThingRequestGroup { Corpse }
record struct IntVec3(int x) {
    public bool InHorDistOf(IntVec3 center, float r) => Math.Abs(x - center.x) <= r;
}
class Thing { public bool Spawned = true; public IntVec3 Position; }
class Pawn : Thing {
    public int thingIDNumber, calls;
    public bool Dead, Destroyed, IsPrisonerOfColony, enemy;
    public Map Map;
    public Health health = new();
    public bool HostileTo(Pawn other) { calls++; return enemy; }
    public override bool Equals(object obj) => obj is Pawn p && p.thingIDNumber == thingIDNumber;
    public override int GetHashCode() => thingIDNumber;
}
class Hediff_Shield(Pawn owner) { public Pawn pawn = owner; }
class Health { public Health hediffSet => this; public List<object> hediffs = []; }
class HediffWithComps { public List<object> comps = []; }
static class TraitSilence {
    public static bool silent;
    public static int scans;
    public static bool Suppresses(HediffWithComps h) { scans++; return silent; }
}
static class UnityData { public static bool IsInMainThread = true; }
enum Traversability { Normal, Impassable }
class TerrainDef { public Traversability passability; }
enum WaterDepthFilter { AnyWater, ShallowOnly, DeepOnly }
record HediffComp_QING_WaterStriding(int WaterCellCost, bool IgnoreSoakingWet, WaterDepthFilter WaterDepthFilter);
enum RangeCountTargetType { Corpses, Prisoners, Colonists, Enemies, Allies, AllPawns }
record RangeCountEntry(RangeCountTargetType targetType, float radius);
"""

CHECKS = """
    static readonly object syncRoot = new();
    static readonly Dictionary<Pawn,int> hoverCosts = [];
    static readonly List<Pawn> staleBuffer = [];
    static void Check(bool valid, string scenario) {
        if (!valid) throw new Exception(scenario);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference Ordinary() {
        Pawn ordinary = new() { thingIDNumber = -1 };
        W.TryGetCellCost(ordinary, null, out _);
        return new WeakReference(ordinary);
    }
    static void Movement() {
        var weak = Ordinary();
        GC.Collect();
        Check(!weak.IsAlive, "ordinary retained");
        Pawn p = new();
        HediffWithComps h = new();
        p.health.hediffs.Add(h);
        TerrainDef shallow = new(), deep = new() { passability = Traversability.Impassable };
        UnityData.IsInMainThread = false;
        Check(!W.TryGetCellCost(p, null, out _), "cold worker");
        UnityData.IsInMainThread = true;
        for (int i=0;i<100;i++)
            Check(W.TryGetCellCost(p, shallow, out var cost) && cost == null, "negative");
        Check(TraitSilence.scans == 1, "redundant health scan");
        UnityData.IsInMainThread = false;
        Check(W.TryShouldIgnoreSoakingWet(p, deep, out var wet) && !wet, "worker hit");
        W.Remove(p);
        Check(!W.TryGetCellCost(p, null, out _), "removed negative");
        UnityData.IsInMainThread = true;
        h.comps.Add(new HediffComp_QING_WaterStriding(9,false,WaterDepthFilter.AnyWater));
        h.comps.Add(new HediffComp_QING_WaterStriding(2,true,WaterDepthFilter.DeepOnly));
        W.Rebuild(p);
        Check(W.TryGetCellCost(p, shallow, out var c) && c==9 && W.TryGetCellCost(p, deep, out c) && c==2, "depth");
        Check(W.TryShouldIgnoreSoakingWet(p, deep, out wet) && wet, "wet");
        TraitSilence.silent=true;
        W.Rebuild(p);
        Check(W.TryGetCellCost(p, deep, out c) && c==null, "silence");
        TraitSilence.silent=false;
        W.Rebuild(p);
        Check(W.TryGetCellCost(p, deep, out c) && c==2, "restored");
        Pawn[] group = Enumerable.Range(1,100).Select(i=>new Pawn {thingIDNumber=i,health=p.health}).ToArray();
        foreach (var q in group) { W.Rebuild(q); hoverCosts[q]=1; }
        group[0].Dead=true; group[1].Destroyed=true; group[2].health=null; group[3].Spawned=false;
        W.PruneStaleEntries(); PruneStaleEntries();
        UnityData.IsInMainThread=false;
        Check(hoverCosts.Count==97, "hover cleanup");
        for(int i=0;i<100;i++)
            Check(W.TryGetCellCost(group[i], null, out _) == (i>=3) && hoverCosts.ContainsKey(group[i])==(i>=3), "prune");
        group[0].Dead=false;
        UnityData.IsInMainThread=true;
        W.Rebuild(group[0]);
        Check(W.TryGetCellCost(group[0], deep, out c) && c==2, "revival");
        W.Rebuild(group[2]);
        Check(!W.TryGetCellCost(group[2], deep, out _), "no health");
        Pawn empty=new(){thingIDNumber=101};
        W.Rebuild(empty);
        W.ClearAll();
        UnityData.IsInMainThread=false;
        Check(!W.TryGetCellCost(empty,null,out _) && !W.TryGetCellCost(p,null,out _), "clear");
        UnityData.IsInMainThread=true;
    }
    static void Shields(int size, int owners) {
        Current.Game = new();
        Map m = new();
        var list=m.AllPawnsSpawned;
        for(int i=0;i<size;i++) list.Add(new Pawn {Map=m,thingIDNumber=i});
        List<Hediff_Shield> shields=[];
        void Add(Pawn p) { shields.Add(new(p)); S.Track(shields[^1],true); }
        Add(new Pawn {Map=m,thingIDNumber=size-1});
        for(int i=0;i<owners;i++) Add(list[i]);
        Add(list[0]);
        Add(new Pawn {Map=new Map()});
        var state=S.ForMap(m,0);
        Check(state.Owners.Count==owners && state.Owners[0].TryGetTarget(out var first)
            && ReferenceEquals(first,shields[1]), "reference and duplicate order");
        Check((state.Members != null)==(size>=32 && owners+2>=5) && !(state.Members?.Count>0), "scratch");
        list[0].Dead=true;
        Check(S.ForMap(m,59).Owners.Count==owners && S.ForMap(m,60).Owners.Count==owners-1, "expiry");
        list[0].Dead=false; S.RosterChanged();
        Check(S.ForMap(m,60).Owners.Count==owners, "revision");
        list[0].Spawned=false; S.RosterChanged();
        Check(S.ForMap(m,60).Owners.Count==owners-1, "despawn");
        Current.Game = new();
        Check(S.ForMap(m,60)==null, "load");
        GC.KeepAlive(shields);
    }
    void Ranges() {
        Map m=new();
        var list=m.AllPawnsSpawned;
        for(int i=0;i<300;i++) list.Add(new Pawn { Map=m, Position=new(i), thingIDNumber=i, enemy=i%2==0 });
        var p=list[0];
        list[3].IsPrisonerOfColony=true;
        m.PrisonersOfColonySpawned.Add(list[3]);
        m.FreeColonistsSpawned.Add(list[5]);
        Thing body=new() {Position=new(30)};
        m.bodies.Add(body);
        List<(int,RangeCountEntry)> jobs=[(0,new(Enemies,10)),(1,new(Enemies,9)),(2,new(Allies,11)),
            (3,new(Enemies,10)),(4,new(AllPawns,10)),(5,new(Corpses,30)),(6,new(Prisoners,3)),(7,new(Colonists,5))];
        for(int round=0;round<2;round++) {
            CollectCounts(p,jobs);
            foreach(var (_,e) in jobs) {
                var type=e.targetType;
                int expected=type==Corpses ? (body.Spawned && body.Position.InHorDistOf(p.Position,e.radius) ? 1 : 0)
                    : list.Count(q=>q!=p && !q.Dead && q.Position.InHorDistOf(p.Position,e.radius) && (type switch {
                        Enemies=>q.enemy, Allies=>!q.enemy && !q.IsPrisonerOfColony,
                        Prisoners=>q.IsPrisonerOfColony, Colonists=>m.FreeColonistsSpawned.Contains(q), _=>true }));
                Check(countsBuffer.GetValueOrDefault((type,e.radius))==expected, $"count {type}/{e.radius}");
            }
            Check(list.All(q=>q.calls==(q!=p && !q.Dead && q.Position.x<=11 ? 1 : 0)), "lazy hostility");
            foreach(var q in list) q.calls=0;
            list[10].enemy=false; list[9].Dead=true; body.Position=new(31);
        }
        CollectCounts(p,[(0,new(AllPawns,40))]);
        Check(list.All(q=>q.calls==0),"total only");
        list[9].Dead=false;
        foreach(var holder in list.Take(20)) CollectCounts(holder,[(0,new(Enemies,10))]);
        int calls=list.Sum(q=>q.calls);
        Check(calls==345,"20 holders");
        Console.WriteLine($"PASS movement, shields, range counts. HostileTo 5980 -> {calls} (synthetic)");
    }
    static void Main() {
        Movement();
        Shields(30,10); Shields(300,1); Shields(300,100); Shields(900,300);
        new Probe().Ranges();
    }
}
"""


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as tmp:
        file = Path(tmp) / "Probe.cs"
        file.write_text(STUBS + production() + CHECKS, encoding="utf-8")
        subprocess.run(["dotnet", "run", "--file", str(file), "-c", "Release"], check=True, cwd=tmp)
