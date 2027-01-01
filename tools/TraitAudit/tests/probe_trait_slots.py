"""用工程引用的 Harmony 挂接模拟 TraitSet，执行实际装配、补槽和增删补丁。"""
from pathlib import Path
import sys
import subprocess
import tempfile
from xml.sax.saxutils import escape

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from source_paths import read_source

ROOT = Path(__file__).resolve().parents[3]


def source(pattern):
    return read_source(pattern)


patch = source("PatchManager_Trait_*.cs")
assert "nameof(TraitSet.GainTrait)" not in source("PatchManager_Settings_*.cs")


def block(start, end):
    i = patch.index(start)
    return patch[i:patch.index(end, i)]


program = """
using RimWorld;
using System.Runtime.CompilerServices;
using HarmonyLib;
namespace RimWorld {
    class TraitDef(string name) {
        public string defName = name;
        public TraitDegreeData data = new();
        public TraitDegreeData DataAtDegree(int degree) => data;
    }
    class TraitDegreeData { public float value = 1; }
    class BackstoryDef { public string defName="normal"; public List<(TraitDef def,int degree)> forcedTraits=[]; }
    class Trait(TraitDef d) { public bool ScenForced; public object sourceGene; public TraitDef def=d; public int Degree => 0; }
    class TraitSet(Pawn owner) {
        protected Pawn pawn = owner;
        public List<Trait> allTraits = [];
        public Action nested;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void GainTrait(Trait trait, bool suppressConflicts=false) {
            var cb = nested; nested = null; cb?.Invoke();
            if (!allTraits.Any(x => x.def==trait.def)) allTraits.Add(trait);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void RemoveTrait(Trait trait, bool unsuppressConflicts=false) => allTraits.Remove(trait);
    }
}
static class CycleDefs {
    public static readonly TraitDef QING_CYJC=new("QING_CYJC");
    public static readonly object QING_WholePerson=new();
}
class Health {
    public Health hediffSet => this;
    public bool whole;
    public bool HasHediff(object def) => whole && def==CycleDefs.QING_WholePerson;
}
class Pawn {
    public Health health=new();
    public int thingIDNumber => 1;
    public Pawn story => this;
    public TraitDef def=new("Human");
    public BackstoryDef kindDef=new();
    public Pawn RaceProps=>this;
    public bool Humanlike=true;
    public BackstoryDef Childhood, Adulthood = null;
    public Pawn ageTracker => this;
    public int AgeBiologicalYears=20;
    public TraitSet traits;
    public Pawn() {traits = new(this);}
}
class PawnGenerationRequest {
    public int MinimumAgeTraits=0, MaximumAgeTraits=-1;
    public List<TraitDef> ForcedTraits;
    public PawnGenerationRequest AllowedDevelopmentalStages => this;
    public bool allowsAdult=true;
    public bool Adult()=>allowsAdult;
}
static class ModDetectionUtility {public static bool IsBiotechActive=true;}
static class MPSafeRandom {
    public static float roll;
    public static float Value(Pawn p,string context)=>roll;
    public static int RangeInclusive(int min,int max,Pawn p,string context,int index=0)=>min+(int)(roll*(max-min+1));
}
class PawnGenerator {
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void GenerateTraits(Pawn pawn,PawnGenerationRequest request) {}
    public static int calls;
    public static Func<int,List<Trait>> next;
    public static bool IsBeingGenerated(Pawn p) => true;
    public static List<Trait> GenerateTraitsFor(Pawn p,int count,PawnGenerationRequest req,bool growth) {
        if(count!=1 || !growth)throw new Exception("request changed");
        return next(++calls);
    }
}
namespace QING_Traits.Patches {
    static class BodyPartHealthFactorCache {
        public static int dirty;
        public static bool IsRelevantTrait(TraitDef d)=>true;
        public static void Invalidate(Pawn p)=>dirty++;
    }
}
enum ProgramState {Playing,Loading}
static class Current {public static ProgramState ProgramState;}
partial class Qing_ModSettings {
    public int minTraitSlots=2,maxTraitSlots=3,BabyTraitsMin=1,ChildrenTraitsMin=2;
    public bool EnableTraitWeightSystem=true,NoTraitsForBabies=true,NoTraitsForChildren=true;
    public Dictionary<int,float> TraitProbabilities=[];

    public bool ShowDebugLog => true;
    public static Dictionary<TraitDegreeData,float> originalCommonalities=[];
    public float GetCommonality(TraitDef def,TraitDegreeData data)=>data.value;
}
static class Qing_Mod {public static Qing_ModSettings Settings=new();}
static class LogUtil {public static void Error(string msg)=>throw new Exception(msg);public static int logs; public static void Message(string msg)=>logs++;}
record TraitAddedEvent(Pawn pawn,Trait trait){public bool Generated;}
record TraitRemovedEvent(Pawn pawn,Trait trait){public bool Generated;}
class Qing_EventManager {
    public static Qing_EventManager Instance=new();
    public List<object> events=[];
    public void TriggerEvent(object e)=>events.Add(e);
}
#nullable enable annotations
""" + source("TraitAvailability_*.cs").split("namespace QING_Traits;")[1] + """
#nullable restore
""" + source("ModSettings_Probabilities_*.cs").split("namespace QING_Traits")[1].strip()[1:-1].replace("public partial class", "partial class") + """
class Test {

    static int cleanups;
    static void CleanupOrphanedHediffsAndAbilities(Pawn pawn)=>cleanups++;
""" + block("private static readonly HashSet<string> SexualityTraitDefNames", "        }") + """

    static void Register(Harmony harmony) {
""" + block("harmony.Patch(", "// 注册特性生成补丁") + """
    }
    static void Remove(Harmony harmony) {
""" + block("var gain = AccessTools.Method(typeof(TraitSet)", "harmony.Unpatch(\n                AccessTools.Method(typeof(PawnGenerator)") + """
    }
""" + block("private static bool ContainsInstance(", "        #endregion") + block(
    "public static class TraitSet_GainTrait_Setting_Patch", "        #endregion") + block(
    "public static void Postfix(Pawn pawn, PawnGenerationRequest request)", "            /// <summary>\n            /// 清理孤儿 hediff 和技能") + """
    static void RegisterSlots(Harmony harmony) {
""" + block("// 注册特性生成补丁", "// 注册成长时刻").replace("typeof(TraitSlotFixer)", "typeof(Test)").replace("nameof(TraitSlotFixer.Postfix)", "nameof(Postfix)") + """
    }
    static void AlienPostfix(Pawn pawn) => pawn.traits.GainTrait(new(new("race")){ScenForced=true});
    static int checks;
    static void Check(bool ok,string label){
        if (!ok) throw new Exception(label);
        checks++;
    }
    static bool Veto(Trait trait) => trait.def.defName!="veto";
    static void Main(){
        var h=new Harmony("qing.probe");
        Register(h);
        var other = new Harmony("qing.probe.other");
        var gain = AccessTools.Method(typeof(TraitSet), nameof(TraitSet.GainTrait));
        other.Patch(gain,prefix:new HarmonyMethod(typeof(Test),nameof(Veto)){priority=Priority.First});
        var p=new Pawn();
        var set=p.traits;
        var events=Qing_EventManager.Instance.events;
        var a=new Trait(new("A"));
        var b=new Trait(new("B"));
        var veto=new Trait(new("veto"));
        var disabled=new Trait(new("off"));
        disabled.def.data.value=0;
        p.health.whole=true;
        var cycle=new Trait(CycleDefs.QING_CYJC);
        set.GainTrait(cycle);
        Check(!set.allTraits.Contains(cycle) && events.Count==0,"whole person veto");
        p.health.whole=false;
        set.GainTrait(veto);
        set.GainTrait(disabled);
        set.RemoveTrait(a);
        Check(events.Count==0 && QING_Traits.Patches.BodyPartHealthFactorCache.dirty==0,"no phantom");
        set.nested=()=>set.GainTrait(b);
        set.GainTrait(a);
        set.GainTrait(a);
        set.GainTrait(new(a.def));
        set.RemoveTrait(new(a.def));
        Check(events.Count==2 && events[0] is TraitAddedEvent { Generated:true } e && e.trait==b &&
              events[1] is TraitAddedEvent add && add.trait==a, "nested gain and duplicates");
        set.RemoveTrait(a);
        set.RemoveTrait(a);
        Check(events.Count==3 && events[2] is TraitRemovedEvent r && r.trait==a,"remove once");
        Check(QING_Traits.Patches.BodyPartHealthFactorCache.dirty==3,"dirty only on change");
        Current.ProgramState=ProgramState.Loading;
        set.RemoveTrait(b);
        Check(events.Count==3 && QING_Traits.Patches.BodyPartHealthFactorCache.dirty==4,"load cache only");
        Current.ProgramState=ProgramState.Playing;
        set.GainTrait(disabled,true);
        Check(set.allTraits.Count==1,"forced");
        set.RemoveTrait(disabled);
        Qing_ModSettings.originalCommonalities[disabled.def.data]=0;
        set.GainTrait(disabled);
        Check(set.allTraits.Count==1,"original zero");
        void Run(Func<int,List<Trait>> gen,int wanted,int calls,int gained){
            PawnGenerator.calls=0;
            PawnGenerator.next=gen;
            events.Clear();
            LogUtil.logs=0;
            var target=new Pawn();
            FillSlots(target,new(),wanted);
            Check(PawnGenerator.calls==calls,"attempts "+PawnGenerator.calls);
            Check(target.traits.allTraits.Count==gained && events.Count==gained,"actual slots");
            Check(LogUtil.logs==(gained<wanted?1:0),"one summary");
        }
        Run(i=>[],1,2,0);
        Run(i=>null,1,2,0);
        Run(i=>[veto],1,8,0);
        Run(i=>[new(new("QING_KB_SR"))],1,8,0);
        Run(i=>[new(a.def)],2,9,1);
        Run(i=>i%2==1?[]:[new(new("normal"+i))],3,6,3);
        Run(i=>i%8==0?[new(new("gain"+i))]:[veto],2,16,2);
        Run(i=>[new(new("normal"+i))],10,10,10);
        var settings=Qing_Mod.Settings;
        var weights=settings.TraitProbabilities=new(){{4,.5f},{3,.3f},{2,.2f}};
        var range=settings.AdultDistribution;
        Check(Math.Abs(range.Chance(2)-.4f)<1e-6 && range.Chance(4)==0 &&
            Math.Abs(range.Mean-2.6)<1e-6,"visible weights and mean");
        int twos=0;
        for(int i=0;i<10000;i++){
            MPSafeRandom.roll=(i+.5f)/10000;
            if(settings.PickTraitCount(13,p)==2)twos++;
        }
        Check(twos==4000 && weights[2]==.2f && weights[4]==.5f,"weighted draw without writes");
        settings.NormalizeProbabilities(weights);
        Check(weights[4]==.5f && Math.Abs(weights[3]-.6f)<1e-6,"normalize visible only");
        weights[2]=float.NaN; weights[3]=0;
        Check(settings.AdultDistribution.Chance(2)==.5f && settings.PickTraitCount(20,p)==3,"invalid fallback");
        weights[3]=1;
        MPSafeRandom.roll=0;
        Check(settings.PickTraitCount(13,p)==3 && settings.PickTraitCount(12,p)==2 &&
            settings.PickTraitCount(0,p)==1,"age and zero boundary");
        settings.EnableTraitWeightSystem=false;
        Check(settings.PickTraitCount(13,p)==2,"unweighted");
        var actor=new Pawn();
        var forced=new Trait(new("forced")){ScenForced=true};
        forced.def.data.value=0;
        actor.traits.GainTrait(forced);
        actor.Childhood=new();
        actor.Childhood.forcedTraits.Add((disabled.def,0));
        Qing_ModSettings.originalCommonalities.Clear();
        actor.traits.GainTrait(disabled);
        Check(actor.traits.allTraits.SequenceEqual(new[]{forced,disabled}),"forced despite disabled");
        actor.AgeBiologicalYears=0;
        Postfix(actor,new());
        Check(actor.traits.allTraits.Count==2,"forced childhood exempt");
        actor.Childhood=null;
        actor.kindDef.defName="QuestGuest";
        Postfix(actor,new());
        Check(actor.traits.allTraits.Count==2,"special kind exempt");
        actor.kindDef.defName="normal";
        actor.def.defName="Animal";
        actor.Humanlike=false;
        Postfix(actor,new());
        Check(actor.traits.allTraits.Count==2,"animal exempt");
        actor.def.defName="Human";
        actor.Humanlike=true;
        actor.AgeBiologicalYears=20;
        events.Clear();
        PawnGenerator.calls=0;
        Postfix(actor,new());
        Check(events.Count==0 && PawnGenerator.calls==0,"equal leaves instances alone");
        actor.AgeBiologicalYears=0;
        Current.ProgramState=ProgramState.Loading;
        Postfix(actor,new(){allowsAdult=false});
        Check(actor.traits.allTraits.Count==2,"non-adult request outside play");
        Current.ProgramState=ProgramState.Playing;
        settings.NoTraitsForBabies=false;
        Postfix(actor,new());
        Check(actor.traits.allTraits.Count==2,"baby adjustment off");
        settings.NoTraitsForBabies=true;
        Postfix(actor,new(){ForcedTraits=[disabled.def]});
        Postfix(actor,new(){MaximumAgeTraits=1});
        Postfix(actor,new(){MinimumAgeTraits=1});
        Check(events.Count==0,"request guards");
        Postfix(actor,new());
        Check(events.Count==1 && actor.traits.allTraits.Single()==forced && cleanups==1,"baby delta removal");
        actor.AgeBiologicalYears=20;
        Postfix(actor,new());
        Check(PawnGenerator.calls==1 && actor.traits.allTraits.Count==2 &&
            actor.traits.allTraits[0]==forced,"fill difference only");
        actor.traits.GainTrait(new(new("Gay")));
        actor.traits.GainTrait(new(new("gene")){sourceGene=new()});
        actor.traits.GainTrait(new(new("extra")));
        Postfix(actor,new());
        Check(actor.traits.allTraits.Count==5,"five traits exempt");
        var four=new Pawn();
        for(int i=0;i<4;i++) four.traits.GainTrait(new(new("ordinary"+i)));
        Postfix(four,new());
        Check(four.traits.allTraits.Count==2,"four traits still eligible");
        AdjustSlots(actor,new(),0);
        Check(actor.traits.allTraits.Count==3 && actor.traits.allTraits.Contains(forced),"protected overflow");
        RegisterSlots(h);
        var mech=new Pawn {def=new("Mechanoid"), Humanlike=false};
        PawnGenerator.calls=0;
        PawnGenerator.GenerateTraits(mech,new());
        Check(PawnGenerator.calls==0 && mech.traits.allTraits.Count==0,"non-humanlike mech exempt");
        var alien=new Pawn {def=new("Ratkin"), Childhood=new(), Adulthood=new()};
        var background=new Trait(new("childhood"));
        alien.Childhood.forcedTraits.Add((background.def,0));
        alien.traits.GainTrait(background);
        PawnGenerator.calls=0;
        PawnGenerator.GenerateTraits(alien,new());
        Check(PawnGenerator.calls==1 && alien.traits.allTraits.Contains(background),"alien without HAR fills around background");
        var har=new Harmony("rimworld.erdelf.alien_race.main");
        har.Patch(AccessTools.Method(typeof(PawnGenerator),"GenerateTraits"),
            postfix:new HarmonyMethod(typeof(Test),nameof(AlienPostfix)));
        alien.traits.RemoveTrait(alien.traits.allTraits.Last());
        PawnGenerator.calls=0;
        PawnGenerator.GenerateTraits(alien,new());
        Check(PawnGenerator.calls==0 && alien.traits.allTraits.Count==2 &&
            alien.traits.allTraits.Last().ScenForced,"HAR runs before adjustment even when registered later");
        var adult=new Trait(new("adult"));
        alien.Adulthood.forcedTraits.Add((adult.def,0));
        alien.traits.GainTrait(adult);
        alien.traits.GainTrait(new(new("ordinary")));
        Postfix(alien,new());
        Check(alien.traits.allTraits.Count==3 && alien.traits.allTraits.Contains(background) &&
            alien.traits.allTraits.Contains(adult) && alien.traits.allTraits.Any(t=>t.ScenForced),"alien protected overflow");
        var human=new Pawn {Childhood=new()};
        human.Childhood.forcedTraits.Add((background.def,0));
        human.traits.GainTrait(new(background.def));
        Postfix(human,new());
        Check(human.traits.allTraits.Count==2,"human with forced background can fill");
        var kind=new Pawn {def=new("Alien")};
        kind.kindDef.forcedTraits.Add((forced.def,0));
        kind.traits.GainTrait(new(forced.def){ScenForced=true});
        kind.traits.GainTrait(new(new("gene")){sourceGene=new()});
        kind.traits.GainTrait(new(new("ordinary")));
        Postfix(kind,new());
        Check(kind.traits.allTraits.Count==2 && kind.traits.allTraits.All(t=>t.ScenForced || t.sourceGene!=null),
            "kind and gene protected individually");
        // 仅第三档有正权重。模拟种族限制否决首次补槽，后续合法候选仍然补齐。
        settings.EnableTraitWeightSystem=true;
        weights[2]=0;
        weights[3]=1;
        PawnGenerator.calls=0;
        PawnGenerator.next=i=>i==1 ? [veto] : [new(new("allowed"+i))];
        var weighted=new Pawn {def=new("CustomAlien")};
        PawnGenerator.GenerateTraits(weighted,new());
        Check(weighted.traits.allTraits.Count==3 && weighted.traits.allTraits.Count(t=>t.ScenForced)==1,
            "weighted alien includes HAR forced slot");
        Check(PawnGenerator.calls==3 && !weighted.traits.allTraits.Contains(veto),
            "rejected candidate does not consume an alien slot");
        var child=new Pawn {def=new("CustomAlien"), AgeBiologicalYears=8};
        PawnGenerator.GenerateTraits(child,new());
        Check(child.traits.allTraits.Count==2 && child.traits.allTraits.Any(t=>t.ScenForced),
            "alien child uses age settings and keeps forced trait");
        Remove(h);
        Check(Harmony.GetPatchInfo(gain).Prefixes.Single().owner=="qing.probe.other","unpatch");
        Console.WriteLine($"PASS {checks} checks, weights, exemptions, delta adjustment, Harmony hooks and retries");
    }
}
"""

with tempfile.TemporaryDirectory() as d:
    folder = Path(d)
    dll = escape(str(ROOT / "参考文档/gamedll_1.7/0Harmony.dll"))
    project = folder / "Probe.csproj"
    project.write_text(f"""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>
      <TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType>
      <ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
      <ItemGroup><Reference Include="0Harmony"><HintPath>{dll}</HintPath></Reference></ItemGroup>
    </Project>""", encoding="utf8")
    (folder / "Program.cs").write_text(program, encoding="utf8")
    subprocess.run(["dotnet","run","-c","Release","--project",str(project)],cwd=d,check=True)
