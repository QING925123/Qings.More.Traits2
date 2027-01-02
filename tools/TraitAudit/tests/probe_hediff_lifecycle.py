"""抽取实际运行时方法。游戏对象和 Scribe 引用传递用替身，不读写玩家存档。"""
from pathlib import Path
import sys
import subprocess
import tempfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from source_paths import read_source, find_source

runtime = find_source("TraitHediffRuntimeInstance_主框架.cs").parent


def read(part):
    return read_source(f"TraitHediffRuntimeInstance_{part}.cs")


def section(text, start, end):
    i = text.index(start)
    return text[i:text.index(end, i)]


main = read("主框架")
apply = read("Hediff应用")
effects = read("效果处理器")
remove = read("Hediff移除与事件")
validate = read("目标验证与校验")
source = read_source("HediffComp_TraitSource_*.cs")
manager = read_source("GameComponent_HediffExtension_实例管理与清理.cs")
assert "SelfManaged" not in "".join(p.read_text(encoding="utf-8") for p in runtime.glob("*.cs"))
assert 'Scribe_Collections.Look(ref appliedOnceHediffs, "appliedOnceHediffs", LookMode.Def)' in main
assert "CleanupAffectedPawns(config, config.hediffAutoDisappearTicks > 0 ? null : valid)" in apply
assert "ExposeOwned();" in main

code = """
using System;
using System.Collections.Generic;
using System.Linq;
class Pawn {
    public bool Dead, Spawned=true, silent;
    public object Map = "map";
    public Pawn Position => this;
    public bool IsValid => true;
    public float DistanceTo(Pawn p) => 0;
    public bool IsMountActive() => Spawned && !Dead && Map!=null;
    public Pawn health => this;
    public Pawn hediffSet => this;
    public List<Hediff> hediffs = [];
    public IEnumerable<Hediff> SafeGetHediffs() => hediffs;
    public Hediff SafeGetFirstHediffOfDef(HediffDef d) => hediffs.Find(h=>h.def==d);
    public bool SafeHasHediff(HediffDef d) => HasHediff(d);
    public bool HasHediff(HediffDef d) => SafeGetFirstHediffOfDef(d)!=null;
    public void RemoveHediff(Hediff h) => hediffs.Remove(h);
}
class TraitDef {
    public string defName="test";
    public T GetModExtension<T>() where T:class => null;
}
class TraitHediffExtension { public List<HediffApplicationConfig> hediffApplications; }
class HediffDef { public string defName="test"; }
class Hediff {
    public Pawn pawn;
    public HediffDef def;
    public int progress;
    public T TryGetComp<T>() where T:class => (this as HediffWithComps)?.comps?.OfType<T>().FirstOrDefault();
}
class HediffWithComps:Hediff { public List<object> comps = []; }
class HediffComp_TraitDraftVisualEffect { public void Deactivate() {} }
class HediffComp_TraitSource {
    public Hediff parent;
""" + section(source, "public Pawn sourcePawn;", "internal bool SilencedByField") + section(
    source, "internal bool HasSource(", "public override void CompExposeData") + """
}
class HediffApplicationConfig {
    public HediffDef hediffDef = new();
    public bool IsRadiusEffect, applyOnce, activateOnKill, NeedsContinuousCheck, affectWholeMap;
    public bool affectSelf=true, applyImmediately=true, removeAfterDeath=true;
    public int checkIntervalOverride, effectRadius;
    public List<int> GetAllConditionCategories() => [];
}
static class TraitSilence { public static bool Suppresses(Pawn p,TraitDef t)=>p.silent; }
enum LoadSaveMode { Saving, PostLoadInit }
enum LookMode { Reference, Def }
static class Scribe { public static LoadSaveMode mode; }
static class Scribe_Collections {
    public static List<Hediff> saved;
    static HashSet<HediffDef> once;
    public static void Look(ref HashSet<HediffDef> defs,string key,LookMode mode) {
        if(key!="appliedOnceHediffs" || mode!=LookMode.Def) throw new Exception("once contract");
        if(Scribe.mode==LoadSaveMode.Saving) once=new(defs); else defs=new(once);
    }
    public static void Look(ref List<Hediff> list,string key,LookMode mode) {
        if(key!="qingOwnedInstances" || mode!=LookMode.Reference) throw new Exception("save contract");
        if(Scribe.mode==LoadSaveMode.Saving) saved=new(list); else list=new(saved);
    }
}
static class GenTicks { public static int TicksGame=100; }
enum PerfCounter { HediffKept, RadiusRemoved }
enum PerfModule { HediffRemove, TargetCleanup, HediffSource }
static class PerfMonitor {
    public static IDisposable MeasureApply(string d)=>null;
    public static IDisposable Measure(PerfModule m)=>null;
    public static IDisposable MeasureRemoval(string d,Pawn p)=>null;
    public static void Applied(bool b) {}
    public static void Add(PerfCounter c) {}
}
class Probe {
    Pawn pawn;
    TraitDef traitDef = new();
    Probe extension => this;
    List<HediffApplicationConfig> hediffApplications;
    Dictionary<HediffDef,int> lastCheckTicks;
    HashSet<HediffDef> appliedOnceHediffs = [];
    Dictionary<HediffDef,HashSet<Pawn>> affectedPawns = [];
    HashSet<Pawn> GetAffectedPawnsSet(HediffDef d) => affectedPawns[d];
    bool eligible=true, killActive;
    bool CheckConditions(HediffApplicationConfig c)=>eligible;
    bool IsKillEffectActive(HediffApplicationConfig c)=>killActive;
    bool IsValidTarget(Pawn p,HediffApplicationConfig c,bool forced)=>true;
    bool NeedsPolling(List<int> cats)=>false;
    float DistanceSquared(Pawn a,Pawn b)=>0;
    void ApplyRadiusEffect(HediffApplicationConfig c,bool forced=false)=>throw new NotSupportedException();
    Probe(Pawn p,params HediffApplicationConfig[] configs) {pawn=p;hediffApplications=new(configs);}
    void ExposeOnce() {
""" + section(main, "Scribe_Collections.Look(ref appliedOnceHediffs", ";") + """;
    }
    void Refresh(bool isForced=true, bool polling=false, int? triggerSource=null) {
""" + section(main, "int currentTickForTick =", "#region") + section(
    effects, "private bool ShouldCheckEffect(", "#endregion") + section(
    apply, "private void ApplyToPawn(", "            var part = GetTargetBodyPart") + """
        // 仅替代游戏创建对象，保留现有实例认领和一次性登记路径。
        var hediff=new HediffWithComps {pawn=target,def=config.hediffDef};
        target.hediffs.Add(hediff);
        AttachSource(hediff,target,config);
""" + section(apply, "RememberOwned(hediff);", "// 显示自定义消息") + """
        return true;
    }
""" + section(apply, "private static readonly System.Runtime.CompilerServices.ConditionalWeakTable", "internal void RefreshOwnedHediffCaches") + section(
    apply, "private void RememberOwned(", "// 动态组件不会") + """
    }
""" + section(remove, "private bool RemoveHediffFromPawn(", "#endregion") + section(
    validate, "public int ValidateConditionalHediffs(", "#endregion") + """
""" + section(manager, "internal static void CleanupHediffsBySourceTrait(", "            if (LogUtil.IsDebugEnabled && hediffsToRemove").replace("TraitHediffRuntimeInstance.", "Probe.") + """
    }
    static void Require(bool ok,string label) {if(!ok)throw new Exception(label);}
    static void Main() {
        // 旧档仅剩自身来源时，定向清理不得按同名误删外部状态，也不能清除另一来源。
        Pawn legacy=new();
        HediffApplicationConfig bounty=new(), unrelated=new();
        Probe hunter=new(legacy,bounty,unrelated), shared=new(legacy,bounty);
        hunter.Refresh(); shared.Refresh();
        var foreign=new HediffWithComps {pawn=legacy,def=bounty.hediffDef};
        legacy.hediffs.Add(foreign);
        var saved=legacy.hediffs[0];
        hunter.ownedInstances.Clear();
        hunter.RestoreOwnership(saved,bounty);
        hunter.RestoreOwnership(saved,bounty);
        Require(hunter.ownedInstances.Single()==saved,"restore once");
        CleanupHediffsBySourceTrait(legacy,hunter.traitDef);
        Require(legacy.hediffs.Count==2 && FindTraitSource(saved).HasSource(legacy,shared.traitDef) &&
            !legacy.HasHediff(unrelated.hediffDef),"retain second source");
        CleanupHediffsBySourceTrait(legacy,shared.traitDef);
        Require(legacy.hediffs.Single()==foreign,"expired owner");
        Pawn p=new();
        HediffApplicationConfig c=new();
        Probe a=new(p,c), b=new(p,c);
        a.Refresh();
        var h=(HediffWithComps)p.hediffs.Single();
        h.progress=299;
        for(int i=0;i<100;i++){ a.Refresh(); b.Refresh(); }
        Require(p.hediffs.Single()==h && h.progress==299 && a.ownedInstances.Count==1 &&
            b.ownedInstances.Count==1 && FindTraitSource(h).HasSource(p,b.traitDef),"shared progress");
        Scribe.mode=LoadSaveMode.Saving;
        a.ExposeOwned();
        h.comps.Clear();
        Probe loaded=new(p,c);
        Scribe.mode=LoadSaveMode.PostLoadInit;
        loaded.ExposeOwned();
        b=new(p,c);
        b.Refresh();
        Require(FindTraitSource(h).HasSource(p,loaded.traitDef) && b.ownedInstances.Single()==h,"restore");
        loaded.RemoveAllHediffsForApplication(c);
        Require(p.hediffs.Single()==h && h.progress==299 && FindTraitSource(h).HasSource(p,b.traitDef),"release first");
        c.NeedsContinuousCheck=true;
        b.eligible=false;
        p.silent=true;
        Require(b.ValidateConditionalHediffs()==0 && p.hediffs.Single()==h,"silent");
        p.silent=false; p.Spawned=false;
        Require(b.ValidateConditionalHediffs()==0 && p.hediffs.Single()==h,"off map");
        p.Spawned=true;
        Require(b.ValidateConditionalHediffs()==1 && p.hediffs.Count==0,"release last");
        b.eligible=true; b.Refresh(); b.eligible=false; b.Refresh();
        Require(p.hediffs.Count==0,"continuous condition");
        c.NeedsContinuousCheck=false;
        h.comps.Clear(); p.hediffs.Add(h);
        b.Refresh(); b.RemoveAllHediffsForApplication(c);
        Require(p.hediffs.Single()==h && h.progress==299 && FindTraitSource(h)==null,"foreign or unowned legacy");
        p.hediffs.Clear();
        c.applyOnce=true;
        Probe task=new(p,c);
        task.Refresh(); p.RemoveHediff(p.hediffs.Single());
        Scribe.mode=LoadSaveMode.Saving; task.ExposeOnce();
        task=new(p,c);
        Scribe.mode=LoadSaveMode.PostLoadInit; task.ExposeOnce(); task.Refresh();
        Require(p.hediffs.Count==0,"completed task");
        // 同一个来源的三个计数器独立恢复，顺序变化不得影响进度。
        HediffApplicationConfig[] configs=[new(),new(),new()];
        Probe counters=new(p,configs);
        counters.Refresh();
        var before=p.hediffs.ToArray();
        for(int i=0;i<3;i++) before[i].progress=10+i;
        Scribe.mode=LoadSaveMode.Saving; counters.ExposeOwned();
        foreach(var entry in before) ((HediffWithComps)entry).comps.Clear();
        counters=new(p,configs.Reverse().ToArray());
        Scribe.mode=LoadSaveMode.PostLoadInit; counters.ExposeOwned();
        counters.Refresh();
        Require(p.hediffs.Count==3 && counters.ownedInstances.Count==3,"counter count");
        for(int i=0;i<3;i++)
            Require(p.SafeGetFirstHediffOfDef(configs[i].hediffDef)==before[i] &&
                before[i].progress==10+i && FindTraitSource(before[i]).HasSource(p,counters.traitDef),"counter restore");
        p.hediffs.Clear();
        c.applyOnce=false; c.activateOnKill=true;
        task.killActive=true; task.Refresh(); Require(p.hediffs.Count==1,"kill");
        task.killActive=false; task.Refresh(); Require(p.hediffs.Count==0,"expired");
        c.activateOnKill=false; c.IsRadiusEffect=c.affectWholeMap=true; c.affectSelf=false;
        a=new(new Pawn(),c); b=new(new Pawn(),c);
        a.ApplyValidated(p,c,null); b.ApplyValidated(p,c,p.hediffs.Single());
        a.affectedPawns[c.hediffDef]=[p]; b.affectedPawns[c.hediffDef]=[p];
        a.CleanupAffectedPawns(c,[]); b.CleanupAffectedPawns(c,[p]);
        Require(FindTraitSource(p.hediffs.Single()).HasSource(b.pawn,b.traitDef),"range shared");
        b.CleanupAffectedPawns(c,[]); Require(p.hediffs.Count==0,"range invalid");
        Console.WriteLine("PASS refresh, source restore/release, silence, map, conditions, foreign, once, kill, range");
    }
}
"""
with tempfile.TemporaryDirectory(prefix="QingLifecycle") as temp:
    work = Path(temp)
    (work / "Probe.cs").write_text(code, encoding="utf-8")
    (work / "Probe.csproj").write_text(
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework>'
        '<OutputType>Exe</OutputType><NuGetAudit>false</NuGetAudit><Nullable>annotations</Nullable>'
        '<NoWarn>CS0649</NoWarn></PropertyGroup></Project>', encoding="utf-8")
    subprocess.run(["dotnet", "run", "--project", "Probe.csproj", "-c", "Release"], cwd=work, check=True)
