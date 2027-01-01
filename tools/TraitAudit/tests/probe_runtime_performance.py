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


def batch_cases():
    base = source("ConditionCheckerBase")
    mental = source("PawnMentalStateChecker")
    apparel = source("PawnApparelChecker")
    scheduler = source("GameComponent_UnifiedTickScheduler")
    phases = {name: (int(period), int(offset)) for period, name, offset in
              re.findall(r"^ +Register\((\d+), ([^,]+), (\d+)", scheduler, re.M)}
    phases["events"] = (45, 0)
    phases["emotion"] = (360, 0)
    phases["bond"] = (5000, 1231)
    for task, interval in (("ConditionCheckerBase.CleanupResultCache", 2500),
                           ("QING_Traits.EventBus.Qing_EventManager.DoCleanupCache", 250)):
        period, phase = phases[task]
        assert period == interval and 0 <= phase < period
        for tick in range(phase, 60000, period):
            assert not any(tick % p == off for name, (p, off) in phases.items() if name != task)
    return (BATCH_STUBS
            + section(base, "public virtual IEnumerable<Pawn> GetTargetPawns()", "#endregion")
            + section(base, "private static void PruneResults(", "/// <summary>")
            + section(base, "private static void PruneCooldowns()", "#endregion")
            + section(mental, "private static bool IsAggressiveMentalState(", "/// <summary>")
            + section(mental, "private static bool IsMentalBreakThought(", "/// <summary>")
            + section(apparel, "private bool CheckMissingApparel(", "/// <summary>")
            + section(apparel, "private bool CheckCoverageBelow(", "/// <summary>")
            + section(apparel, "private bool CheckWearingApparelWithTag(", "#endregion")
            + BATCH_CHECKS)


BATCH_STUBS = """
namespace BatchTests {
enum PerfModule { ConditionTargets, CooldownPrune }
enum PerfCounter { ResultsPruned, CooldownsPruned }
static class PerfMonitor {
    public static IDisposable Measure(PerfModule module)=>null;
    public static void Add(PerfCounter counter,int n){}
}
static class PawnsFinder {
    public static List<Pawn> AllMaps_Spawned = [];
    public static List<Pawn> AllMaps_FreeColonists = [], AllMaps_PrisonersOfColony = [];
}
class Map { public Map mapPawns=>this; public List<Pawn> AllPawns=>PawnsFinder.AllMaps_Spawned; }
static class Find {
    public static List<Map> Maps=[new()];
    public static class TickManager { public static int TicksGame=700000; }
}
record MentalStateDef(string defName);
record ThoughtDef(string defName);
class BodyPartGroupDef {}
class Apparel {
    public Apparel def=>this;
    public Apparel apparel=>this;
    public List<BodyPartGroupDef> bodyPartGroups=[];
    public List<string> tags=[];
}
class Pawn {
    public Pawn RaceProps=>this;
    public bool Humanlike=true;
    public int thingIDNumber;
    public Pawn apparel=>this;
    public List<Apparel> WornApparel=[];
}
static class Text { public static bool NullOrEmpty(this string s)=>string.IsNullOrEmpty(s); }
record ConditionCheckContext(Pawn Pawn);
interface IConditionChecker { IEnumerable<Pawn> GetTargetPawns(); }
class ConditionCheckerBase : IConditionChecker {
    static Dictionary<string,Dictionary<int,(int tick,bool result)>> resultCache=[];
    static Dictionary<string,Dictionary<int,int>> cooldownRecords=[];
    static HashSet<int> validCooldownPawnIds=[];
    bool OnlyColonists=false,OnlyPrisoners=false,OnlyHumanlike=false;
    bool PassesFilter(Pawn p)=>true;
    List<BodyPartGroupDef> RequiredBodyPartGroups=[];
    List<BodyPartGroupDef> GetMaxCoverableBodyPartGroups()=>RequiredBodyPartGroups;
    float CoverageThreshold=0.75f;
    string TargetApparelTag="";
    List<string> TargetApparelTags=["armor"];
"""

BATCH_CHECKS = """
    static void Check(bool ok){if(!ok)throw new Exception("batch or cache invariant");}
    static int calls;
    static void Count(IConditionChecker checker,Pawn pawn,int state){calls++;}
    public static void Run(){
        var c=new ConditionCheckerBase();
        var roster=PawnsFinder.AllMaps_Spawned;
        for(int i=0;i<128;i++)roster.Add(new Pawn{thingIDNumber=i});
        var snapshot=c.GetTargetPawns();
        VisitTargets(c,0,(checker,p,state)=>{
            if(p==roster[0]) VisitTargets(checker,1,Count);
            calls++;
        });
        Check(calls==256 && snapshot.Count()==128);
        try {VisitTargets(c,0,static (_,_,_)=>throw new ApplicationException());}
        catch(ApplicationException){}
        Check(freeTargets.Count==0);
        var ctx=new ConditionCheckContext(roster[0]);
        BodyPartGroupDef x=new(),y=new();
        c.RequiredBodyPartGroups=[x,y];
        var item=new Apparel{bodyPartGroups=[x,x],tags=["","armor"]};
        ctx.Pawn.WornApparel.Add(item);
        Check(c.CheckMissingApparel(ctx) && c.CheckCoverageBelow(ctx) && c.CheckWearingApparelWithTag(ctx));
        item.bodyPartGroups.Add(y); item.tags.Remove("armor");
        Check(!c.CheckMissingApparel(ctx) && !c.CheckCoverageBelow(ctx) && !c.CheckWearingApparelWithTag(ctx));
        resultCache["mixed"]=new(){[1]=(400,true),[2]=(399,false)};
        resultCache["gone"]=new(){[1]=(1,true)};
        PruneResults(1000);
        Check(resultCache.Count==1 && resultCache["mixed"].Keys.Single()==1);
        cooldownRecords["mixed"]=new(){[1]=100000,[2]=99999,[999]=700000};
        cooldownRecords["gone"]=new(){[888]=700000};
        PruneCooldowns();
        Check(cooldownRecords.Count==1 && cooldownRecords["mixed"].Keys.Single()==1);
        MentalStateDef aggressive=new("Tantrum"),other=new("tantrum");
        ThoughtDef thought=new("MentalBreakMurderousRage");
        Check(!IsAggressiveMentalState(other) && !IsMentalBreakThought(null));
        void Pass(){
            VisitTargets(c,0,Count);
            Check(IsAggressiveMentalState(aggressive) && IsMentalBreakThought(thought) &&
                !c.CheckMissingApparel(ctx) && !c.CheckCoverageBelow(ctx));
        }
        for(int i=0;i<100;i++) Pass();
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<1000;i++) Pass();
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Check(bytes==0);
        Console.WriteLine($"PASS 1000 warm batches of 128 targets + name/coverage checks: {bytes} B; prune boundaries, nested calls, exceptions");
    }
}
}
"""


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
    grid = read_source("TraitHediffRuntimeInstance_Hediff应用.cs")
    nearby = source("PawnNearbyLivingThingChecker")
    return (
        section(grid, "internal sealed class RadiusGrid", "\n}")
        + "\nclass NearbyProbe {\n"
        + section(nearby, "private bool? AnyNearby", "private bool FinishCount")
        + NEARBY_CHECKS
        + section(water, "internal static class QING_WaterStridingRegistry", "private sealed class CacheManagerImpl")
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

static class GenTicks { public static int TicksGame=1; }
static class MapTraitCache { public static int RosterRevision=1; }
static class Log { public static void Warning(string message) {} }
static class Waylith {
    public static class Jobs {
        public static class WaylithJobRuntime {
            public static bool fail;
            public static int calls;
            public static void For(int start, int end, Action<int> run, int batch) {
                calls++;
                for(int i=end-1;i>=start;i--) {
                    run(i);
                    if(fail) throw new Exception("partial job");
                }
            }
        }
    }
}
enum PerfModule { GridValidate,GridOrder,RadiusGrid,DistanceJob,JobPrepare,JobRun,JobCollect,
    DistanceSerialScan,NearbyScan,NearbyGrid,NearbyAny }
enum PerfCounter { GridChecked,GridBuild,GridReuse,GridCoarse,DistanceParallel,DistanceSerial,JobPoints,
    NearbyDirect,NearbyGridCalls }
static class PerfMonitor {
    public static int[] totals=new int[16];
    public static void Add(PerfCounter k,int n=1)=>totals[(int)k]+=n;
    public static IDisposable Measure(PerfModule m)=>null;
    public static void Candidate(){}
}
class ConditionCheckContext {}
class Game {}
static class Current { public static Game Game = new(); }
class Map {
    public IntVec3 Size = new(256,256);
    public Map mapPawns => this;
    public Map listerThings => this;
    public List<Pawn> AllPawnsSpawned = [], PrisonersOfColonySpawned = [], FreeColonistsSpawned = [];
    public List<Thing> bodies = [];
    public List<Thing> ThingsInGroup(ThingRequestGroup group) => bodies;
}
enum ThingRequestGroup { Corpse }
record struct IntVec3(int x, int z=0) {
    public bool InHorDistOf(IntVec3 center, float r) => Math.Abs(x - center.x) <= r;
}
class Thing { public bool Spawned = true; public IntVec3 Position; }
class Pawn : Thing {
    public (IntVec3 size, int unused) def = (new(1,1),0);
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

NEARBY_CHECKS = """
    List<Pawn> nearbyBuffer;
    int MaxCount=-1, total, examined;
    float DetectionRadius=32;
    bool Eligible(Pawn source,Pawn p){examined++;return p!=source && !p.Dead;}
    bool MatchesMode(ConditionCheckContext c,Pawn p)=>p.enemy;
    bool FinishCount(ConditionCheckContext c,int n){total=n;return true;}
    static void Check(bool ok,string name){if(!ok) throw new Exception(name);}
    public void Run(){
        Map map=new();
        IntVec3 center=new(0,0);
        var roster=Enumerable.Range(0,1100).Select(i=>new Pawn {
            thingIDNumber=i,Map=map,Position=new(i%200,(i*7)%200)
        }).ToList();
        List<Pawn> found=[];
        void Verify(int r){
            found.Clear();
            Check(RadiusGrid.Collect(map,roster,center,r,found),"grid");
            var expected=roster.Where(p=>p.Position.x*p.Position.x+p.Position.z*p.Position.z<=r*r);
            Check(found.Where(p=>p.Position.x*p.Position.x+p.Position.z*p.Position.z<=r*r)
                .SequenceEqual(expected),"grid boundary/order");
        }
        roster[63].Position=new(32,0);
        roster[64].Position=new(33,0);
        roster[65].Position=new(0,32);
        var ctx=new ConditionCheckContext();
        var src=roster[0];
        roster[1].enemy=true;
        Check(AnyNearby(ctx,src,map,roster,center,1024)==true && examined==2,"existence early exit");
        Check(CountNearby(ctx,src,map,roster,center,1024)==true,"direct count");
        int initial=total;
        Verify(32); Verify(32);
        Check(CountNearby(ctx,src,map,roster,center,1024)==true && total==initial &&
            PerfMonitor.totals[(int)PerfCounter.NearbyGridCalls]==1,"warm count");
        MaxCount=1;
        Check(CountNearby(ctx,src,map,roster,center,1024)==false,"upper limit");
        roster[1].Position=new(200,200);
        roster[99].Position=new(1,1);
        Verify(32);
        roster.Reverse(); Verify(32);
        roster[0].Position=new(0,0);
        roster[20].def=(new(2,1),0);
        Check(CountNearby(ctx,src,map,roster,center,1024)==null &&
            AnyNearby(ctx,src,map,roster,center,1024)==null,"multi-cell fallback");
        Verify(32);
        GenTicks.TicksGame++;
        Check(!RadiusGrid.IsWarm(map,roster.Count),"new tick");
        Verify(32); MapTraitCache.RosterRevision++; Verify(32);
        Check(!RadiusGrid.IsWarm(new Map(),roster.Count),"map isolation");
        int checks=PerfMonitor.totals[(int)PerfCounter.GridChecked];
        Verify(220);
        Check(PerfMonitor.totals[(int)PerfCounter.GridChecked]==checks,"full bypass");
        foreach(int n in new[]{4095,4096,65535,65536}){
            while(roster.Count<n)roster.Add(new Pawn{Map=map,thingIDNumber=roster.Count,
                Position=roster.Count%2==0?new(32,0):new(33,0)});
            found.Clear();
            RadiusGrid.Collect(map,roster,center,32,found);
            var expected=roster.Where(p=>p.Position.x<48 && p.Position.z<48).ToList();
            if(expected.Count>=4096)expected.RemoveAll(p=>!WithinLimit(p.Position,center,1024));
            Check(found.SequenceEqual(expected),"partial order "+n);
            Verify(220);
            Check(Waylith.Jobs.WaylithJobRuntime.calls==(n==65536?1:0),"job threshold");
        }
        Waylith.Jobs.WaylithJobRuntime.fail=true;
        roster[0].Position=new(240,240);
        Verify(220); Verify(220);
        Check(!found.Contains(roster[0]) && Waylith.Jobs.WaylithJobRuntime.calls==2,"serial fallback");
        Console.WriteLine("PASS grid order, teleport, nearby, serial, jobs, failure fallback");
    }
}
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
        BatchTests.ConditionCheckerBase.Run();
        new NearbyProbe().Run();
        Movement();
        Shields(30,10); Shields(300,1); Shields(300,100); Shields(900,300);
        new Probe().Ranges();
    }
}
"""


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as tmp:
        file = Path(tmp) / "Probe.cs"
        file.write_text(STUBS + production() + CHECKS + batch_cases(), encoding="utf-8")
        subprocess.run(["dotnet", "run", "--file", str(file), "-c", "Release"], check=True, cwd=tmp)
