"""在独立进程编译十个真实检测器及参数工厂，用小型游戏替身验证边界与热路径。"""
from pathlib import Path
import subprocess
import sys
import tempfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from source_paths import read_source

STUBS = r'''
#nullable disable
using System;
using System.Collections.Generic;
using QING_Traits.ConditionCheckers;
using QING_Traits.History;
using History = QING_Traits.History;
namespace Verse { }
namespace RimWorld { }
class Def { public string defName; }
class Mod { public bool IsOfficialMod = true; }
class DefDatabase<T> where T : Def {
    public static List<T> AllDefsListForReading = [];
    public static T GetNamedSilentFail(string id) => AllDefsListForReading.Find(d => d.defName == id);
}
class QING_CheckerParameter { public string key, value; }
class LogUtil { public static void WarningOnce(string message, int hash) => Console.WriteLine(message); }
class ConfigurableConditionChecker {
    protected ConfigurableConditionChecker def = null;
    public string defName = "";
    public CheckFrequency frequency=CheckFrequency.EventDriven;
    public virtual CheckFrequency Frequency => frequency;
    public int cooldownTicks = 0;
    public virtual string CheckerId => "";
    public virtual string GetCacheKey() => "";
    public virtual int CooldownTicks => 0;
    protected virtual bool UseTickCache => true;
    protected virtual bool DoCheck(ConditionCheckContext context) => false;
    public bool Check(ConditionCheckContext c) => DoCheck(c);
}
enum RecordType { Int, Time }
class RecordDef : Def { public RecordType type; public float value; }
class Records { public float GetValue(RecordDef d) => d.value; }
class HediffDef : Def { public ThingDef spawnThingOnRemoved=null; }
enum CheckFrequency { EventDriven }
class GenTicks { public static int TicksGame => Current.Game.TicksGame; }
class PawnBodyPartCheckerFactory { public static void Warn(string id,string reason) => throw new Exception(reason); }
class BodyPartDef:Def { public float GetMaxHealth(Pawn pawn)=>10; }
class BodyPartRecord { public BodyPartDef def=new(); public BodyPartRecord parent=null; }
class Body { public List<BodyPartRecord> AllParts=[]; }
class Hediff(HediffDef def, float severity) {
    public HediffDef def=def;
    public float Severity=severity;
    public BodyPartRecord Part;
}
class Hediff_AddedPart():Hediff(new(),1) {}
class Hediff_Implant():Hediff(new(),1) {}
class Hediff_Injury(bool permanent):Hediff(new(),1) {
    public static int reads;
    public bool IsPermanent() { reads++; return permanent; }
}
class HediffSet {
    public List<Hediff> hediffs=[];
    public bool PartIsMissing(BodyPartRecord part)=>false;
    public bool HasDirectlyAddedPartFor(BodyPartRecord part)=>false;
    public bool PartOrAnyAncestorHasDirectlyAddedParts(BodyPartRecord part)=>false;
    public float GetPartHealth(BodyPartRecord part)=>10;
}
class Health:HediffSet { public HediffSet hediffSet => this; }
class GeneDef : Def { public int biostatMet, biostatCpx; }
class XenotypeDef : Def {}
record Gene(GeneDef def, bool Active, bool Overridden);
class Genes {
    public List<Gene> Endogenes = [], Xenogenes = [], GenesListForReading = [];
    public XenotypeDef Xenotype = new();
}
class ModsConfig { public static bool BiotechActive = true, RoyaltyActive = true, OdysseyActive=true; }
class AbilityDef : Def { public bool IsPsycast; public int level; }
class Ability(AbilityDef key) { public AbilityDef def=key; }
class Abilities { public List<Ability> abilities = [], AllAbilitiesForReading = []; }
class ConditionCheckContext : Pawn {
    public Pawn Pawn => this;
    internal (int Tick, int Length, int Injuries, int Parts)? OldInjuries;
}
class RaceProperties { public Body body=new(); public bool Animal; public bool Humanlike=>!Animal; }
class PawnKindDef : Def {}
// 核对履历和事件入口转发的对象与次数，不在条件探针里模拟挚友机制。
static class BestFriend {
    public static readonly List<(Pawn owner,Pawn animal)> Changes = [];
    public static void RelationChanged(Pawn owner,Pawn animal) => Changes.Add((owner,animal));
}
class PawnRelationDef {}
class PawnRelationDefOf { public static PawnRelationDef Bond = new(); }
enum QING_EventTriggerNodeType { BondWithAnimal }
enum ProgramState { Playing, Loading }
record Relation(object def,Pawn otherPawn);
class Pawn_RelationsTracker {
    public List<Relation> DirectRelations=[];
    public bool DirectRelationExists(PawnRelationDef def, Pawn other) =>
        DirectRelations.Exists(r=>r.def==def && r.otherPawn==other);
}
class Pawn {
    public bool Discarded=false, IsFreeColonist=true;
    public Faction Faction=Faction.OfPlayer;
    public ThingDef def=new();
    public PawnKindDef kindDef=new();
    public RaceProperties RaceProps=>def.race;
    public Pawn_RelationsTracker relations=new();
    public bool Spawned=>MapHeld!=null;
    public Map Map=>MapHeld;
    public int thingIDNumber;
    public bool Dead = false;
    public bool IsQuestLodger() => false;
    public Abilities abilities = new();
    public Map MapHeld;

    public Records records = new();
    public Health health = new();
    public Genes genes = new();
}
class Find { public static List<Map> Maps=[]; public static QuestManager QuestManager = new(); }
class QuestScriptDef : Def {}
enum QuestState { EndedSuccess, EndedFailed, EndedOfferExpired, Ongoing }
class Quest {
    public QuestScriptDef root;
    public Pawn AccepterPawn;
    public bool EverAccepted=true, hidden=false, hiddenInUI=false;
    public static int reads;
    public QuestState result;
    public QuestState State { get {reads++;return result;} }
}
class QuestManager { public List<Quest> QuestsListForReading=[]; }
class BiomeDef:Def { public bool inVacuum; }
class LandmarkDef:Def {}
class TileMutatorDef:Def {}
class Landmark { public LandmarkDef def; }
class TileData {
    public bool Valid=true;
    public TileData Layer=>this;
    public int LayerID=0,tileId=0;
    public List<TileMutatorDef> mutatorsNullable=[];
    public Landmark Landmark;
}
interface IExposable { void ExposeData(); }
class GameComponent {
    public virtual void ExposeData(){}
    public virtual void LoadedGame(){}
    public virtual void StartedNewGame(){}
}
enum LookMode { Deep, Value }
enum LoadSaveMode { Saving, LoadingVars }
static class Scribe { public static LoadSaveMode mode=LoadSaveMode.Saving; }
static class Log { public static void Warning(string message) => throw new Exception(message); }
class Scribe_Collections {
    public static void Look<T>(ref T obj, string label, params LookMode[] modes){}
}
class Scribe_Deep { public static void Look<T>(ref T obj,string label){} }
class Scribe_Values { public static void Look<T>(ref T obj,string label,T def=default){} }
class PawnsFinder {
    public static List<Pawn> AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists_NoLodgers=[];
}
class GameComponent_HediffExtension {
    public static bool GetMapSpaceStatus(Map map)=>ModsConfig.OdysseyActive && map.Biome.inVacuum;
}
static class MapTraitCache { public static int TraitRevision; }
class Map {
    public int uniqueID;
    public bool IsPocketMap=false;
    public TileData Tile=new();
    public TileData TileInfo=>Tile;
    public BiomeDef Biome=new(){defName="Forest"};
    public Map mapPawns => this;
    public Map listerThings => this;
    public Map listerBuildings => this;
    public int scans;
    List<Building> buildings=[];
    public List<Building> allBuildingsColonist { get { scans++; return buildings; } set => buildings=value; }
    public List<Building> allBuildingsNonColonist=[];
    public List<Pawn> pawns=[];
    public int pawnReads, buildingReads;
    public List<Pawn> FreeColonistsSpawned {get { pawnReads++; return pawns; }}
    public List<Building> ThingsOfDef(ThingDef d) { buildingReads++; return allBuildingsColonist; }
    public bool IsPlayerHome=true;
}
enum ThingCategory { Building }
class ThingCategoryDef:Def {}
class ThingDef:Def {
    public RaceProperties race=new();
    public ThingCategory category=ThingCategory.Building;
    public bool IsWithinCategory(ThingCategoryDef category) => true;
}
class Faction { public static Faction OfPlayer=new(); }
class FlickUtility { public static bool WantsToBeOn(Building b)=>true; }
class CompPowerTrader { public bool PowerOn=true; }
class Building {
    public ThingDef def;
    public bool Spawned=true;
    public Faction Faction=Faction.OfPlayer;
    public bool IsBrokenDown()=>false;
    public CompPowerTrader power=new();
    public T TryGetComp<T>() where T:class => power as T;
}
class Frame:Building {}
enum TechLevel { Undefined, Industrial }
class ResearchProjectDef : Def {
    public TechLevel techLevel = TechLevel.Industrial;
    public Mod modContentPack = new();
    public float ProgressPercent;
    public static int reads;
    public bool IsFinished { get { reads++; return ProgressPercent >= 1; } }
}
class Game {
    public GameComponent_TraitHistory history;
    public T GetComponent<T>() where T:class => history as T;
    public Game tickManager => this; public Game researchManager => this; public int TicksGame = 0; }
class Current { public static Game Game = new(); public static ProgramState ProgramState=ProgramState.Playing; }
'''

TEST = r'''
class Probe {
    static int tests, bondEvents;
    static void TriggerSingle(QING_EventTriggerNodeType type, Pawn owner) { bondEvents++; }
    // HISTORY_HOOKS
    static void Expect(bool ok) {
        tests++;
        if (!ok) throw new Exception("failed " + tests);
    }
    static List<QING_CheckerParameter> Args(string text) {
        List<QING_CheckerParameter> list = [];
        foreach (var pair in text.Split(' ', StringSplitOptions.RemoveEmptyEntries)) {
            var parts = pair.Split('=');
            list.Add(new() {key=parts[0], value=parts[1]});
        }
        return list;
    }
    static RuleChecker Make(string id, string args) => CheckerParameterFactory.Create(id, Args(args), false);
    static void TestQuestIndex() {
        var random=new Random(731);
        QuestScriptDef[] types=[new(),new(),new()];
        Pawn[] actors=[new(){thingIDNumber=12},new(){thingIDNumber=13}];
        var index=new QuestHistoryIndex();
        List<Quest> items=[];
        Quest Next() => new() { root=types[random.Next(3)], AccepterPawn=random.Next(3)==0?null:actors[random.Next(2)],
            hidden=random.Next(4)==0, hiddenInUI=random.Next(6)==0, EverAccepted=random.Next(5)!=0,
            result=random.Next(2)==0?QuestState.EndedSuccess:QuestState.EndedFailed };
        int initial=Quest.reads;
        for(int i=0;i<5000;i++) { var q=Next();items.Add(q);index.Added(items,q); }
        Expect(initial==Quest.reads);
        void Compare(int owner,bool hidden,QuestScriptDef[] selected) {
            var actual=index.Read(items,owner,hidden,selected);
            int success=0,failure=0;
            HashSet<QuestScriptDef> kinds=[];
            foreach(var q in items) {
                if(!q.EverAccepted || q.root==null || (!hidden && (q.hidden||q.hiddenInUI)) ||
                    (owner!=-1 && q.AccepterPawn?.thingIDNumber!=owner) ||
                    (selected.Length!=0 && Array.IndexOf(selected,q.root)<0)) continue;
                if(q.result==QuestState.EndedSuccess) {success++;kinds.Add(q.root);}
                if(q.result==QuestState.EndedFailed) failure++;
            }
            Expect(actual.Success==success && actual.Failure==failure && actual.Distinct==kinds.Count);
        }
        Compare(-1,false,[]);
        int reads=Quest.reads;
        for(int i=0;i<300;i++) {
            var q=items[random.Next(items.Count)];
            switch(i%5) {
                case 0: q=Next();items.Add(q);index.Added(items,q);break;
                case 1: items.Remove(q);index.Removed(items,q);index.Removed(items,q);break;
                case 2: q.hiddenInUI=!q.hiddenInUI;index.Changed(q);break;
                case 3: q.AccepterPawn=null;index.Changed(q);break;
                default: q.result=(QuestState)random.Next(4);index.Changed(q);index.Changed(q);break;
            }
            foreach(int owner in new[]{-1,12,13})
                foreach(bool hidden in new[]{true,false}) {
                    Compare(owner,hidden,[]);
                    Compare(owner,hidden,[types[0],types[2]]);
                }
        }
        Expect(Quest.reads-reads<=360);
        Console.WriteLine($"5000 quests / 300 mutations: {Quest.reads-reads} state reads, 3600 comparisons");
        items.Add(Next()); // 外部直接改数量
        Compare(-1,true,[]);
        var last=new Quest{root=types[0],result=QuestState.EndedSuccess};
        items=[last,new(){root=types[0],result=QuestState.EndedFailed}];
        Compare(-1,true,[]);
        items.Remove(last); index.Removed(items,last);
        Compare(-1,true,[]);
        index.Changed(last);
        Compare(-1,true,[]);
        last.AccepterPawn=actors[0];
        items.Add(last); index.Added(items,last);
        last.AccepterPawn=null;
        index.ForgetAccepter(12);
        Compare(12,true,[]);
        Compare(-1,false,[]);
        items.Remove(last); index.Removed(items,last);
        Compare(12,true,[]);
        Compare(-1,false,[]);
    }
    static void TestHotRules() {
        var x=new ConditionCheckContext();
        var part=new BodyPartRecord();
        x.health.hediffs=[new Hediff_Injury(true){Part=part},new Hediff_Injury(true){Part=part},
            new Hediff_Injury(true),new Hediff_Injury(false){Part=new()}];
        PawnBodyPartChecker Scar(int n,bool distinct) => new() {
            Mode=BodyPartCheckMode.HasOldInjury,MinCount=n,MaxCount=n,CountDistinctParts=distinct
        };
        int priorReads=Hediff_Injury.reads;
        var one=Scar(1,true);
        var three=Scar(3,false);
        Expect(one.Check(x) && three.Check(x) && !Scar(2,true).Check(x));
        Expect(Hediff_Injury.reads-priorReads==4);
        var specific=Scar(2,false);
        specific.TargetBodyPartDef=part.def;
        Expect(specific.Check(x));
        var severe=Scar(0,false);
        severe.MinInjurySeverity=2;
        Expect(severe.Check(x));
        x.health.hediffs.Add(new Hediff_Injury(true){Part=new()});
        Expect(!one.Check(x));
        x.health.hediffs[4]=new Hediff_Injury(false);
        Current.Game.TicksGame++;
        Expect(one.Check(x));

        const string A="PawnAbility", G="PawnGene", H="PawnMultiHediff", B="PawnAnimalBond";
        AbilityDef skill=new(){defName="Skill"};
        DefDatabase<AbilityDef>.AllDefsListForReading=[skill];
        for(int i=0;i<100;i++) x.abilities.abilities.Add(new(skill));
        x.abilities.AllAbilitiesForReading=[..x.abilities.abilities];
        var temp=Make(A,"source=Temporary abilityDef=Skill minCount=1");
        Expect(!temp.Check(x));
        x.abilities.AllAbilitiesForReading.RemoveAt(0);
        x.abilities.AllAbilitiesForReading.Insert(45,new(skill));
        Expect(temp.Check(x));
        var exact=Make(A,"source=Temporary minCount=1 maxCount=1");
        Expect(exact.Check(x));
        x.abilities.AllAbilitiesForReading.Add(new(skill));
        Expect(!exact.Check(x));
        List<CheckerProgress> rows=[];
        temp.CollectProgress(x,rows);
        Expect(rows.Count==1 && rows[0].Value==2);

        RuleChecker indexed=null;
        foreach(int size in new[]{16,65,2050}) {
            var defs=DefDatabase<GeneDef>.AllDefsListForReading=[];
            var genes=x.genes.GenesListForReading=[];
            for(int i=0;i<size;i++) { defs.Add(new(){defName="Hot"+i});genes.Add(new(defs[i],true,false)); }
            string args="state=Active geneDef="+string.Join(",",defs.ConvertAll(d=>d.defName));
            var all=Make(G,args);
            var none=Make(G,args+" mode=None");
            indexed=Make(G,args+" mode=AtLeast atLeast="+(size-1));
            Expect(all.Check(x) && !none.Check(x));
            genes[^1]=genes[0];
            Expect(!all.Check(x) && indexed.Check(x));
            genes.Insert(0,new(defs[^1],false,false));
            genes.Add(new(defs[^1],true,false));
            Expect(all.Check(x));
            genes[^1]=genes[1];
            Expect(!all.Check(x));
        }
        var scar=new HediffDef{defName="Scar"};
        DefDatabase<HediffDef>.AllDefsListForReading=[scar];
        x.health.hediffs.AddRange([new Hediff(scar,1),new Hediff(scar,1)]);
        var total=Make(H,"hediffDef=Scar mode=TotalCount minCount=1");
        Expect(total.Check(x) && !Make(H,"hediffDef=Scar mode=TotalCount minCount=1 maxCount=1").Check(x));
        Expect(!Make(H,"hediffDef=Scar Scar.minCount=1 Scar.maxCount=1").Check(x));
        Expect(!Make(H,"hediffDef=Scar mode=None").Check(x));
        rows.Clear(); total.CollectProgress(x,rows);
        Expect(rows.Count==1 && rows[0].Value==2);
        var animal=new Pawn{def=new(){race=new(){Animal=true}}};
        x.relations.DirectRelations=[new(PawnRelationDefOf.Bond,animal),new(PawnRelationDefOf.Bond,animal)];
        var bonds=Make(B,"minCount=1");
        Expect(bonds.Check(x) && !Make(B,"minCount=1 maxCount=1").Check(x));
        Expect(!Make(B,"minDistinct=2").Check(x));
        rows.Clear(); bonds.CollectProgress(x,rows);
        Expect(rows.Count==1 && rows[0].Value==2);
        Expect(CheckerParameterFactory.Create(A,null,false)==null);
        void Run() {
            Current.Game.TicksGame++;
            if(!one.Check(x) || !three.Check(x) || !temp.Check(x) || !indexed.Check(x) ||
                !total.Check(x) || !bonds.Check(x) || CheckerParameterFactory.Create(A,null,false)!=null)
                throw new Exception("hot rules");
        }
        for(int i=0;i<100;i++) Run();
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<1000;i++) Run();
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Expect(bytes==0);
        Console.WriteLine($"1000 cross-tick rounds incl. 2050 gene targets: {bytes} bytes");
    }
    static void Main() {
        var c = new ConditionCheckContext();
        const string R="PawnRecord", H="PawnMultiHediff", G="PawnGene", T="ResearchProgress";
        RecordDef time = new(){defName="Time", type=RecordType.Time, value=2500};
        DefDatabase<RecordDef>.AllDefsListForReading = [time, new(){defName="Shots", value=10}];
        var parameters = Args("PawnRecord.recordDef=Time PawnRecord.unit=Hours PawnRecord.minValue=1 PawnRecord.maxValue=1 PawnGene.minCount=2");
        var r = CheckerParameterFactory.Create(R,parameters,true);
        Expect(r.Check(c) && r == CheckerParameterFactory.Create(R,parameters,true));
        var other = Make(R,"recordDef=Time minValue=2501");
        Expect(!other.Check(c) && other.GetCacheKey()!=r.GetCacheKey());
        time.value++;
        Expect(!r.Check(c));
        Expect(Make(R,"recordDef=Time,Shots Time.minValue=2501 Shots.maxValue=10").Check(c));
        Expect(Make(R,"recordDef=Time,Shots minValue=11 mode=AtLeast atLeast=1").Check(c));
        Expect(Make(R,"recordDef=Shots unit=Days minValue=1")==null);
        Expect(Make(R,"recordDef=Shots minValue=NaN")==null);
        Expect(Make(R,"recordDef=Missing minValue=0 mode=None")==null);
        Expect(Make(R,"recordDef=Shots minValue=3 maxValue=1")==null);
        Expect(Make(R,"recordDef=Shots recordDef=Time minValue=1")==null);
        Expect(Make(R,"")==null);
        HediffDef eye=new(){defName="Eye"}, arm=new(){defName="Arm"};
        DefDatabase<HediffDef>.AllDefsListForReading=[eye,arm];
        c.health.hediffs=[new(eye,1),new(eye,0.5f)];
        var h=Make(H,"hediffDef=Eye,Arm Eye.minCount=2 Eye.minSeverity=0.5 Arm.maxCount=0");
        Expect(h.Check(c));
        Expect(!Make(H,"hediffDef=Eye Eye.minCount=2 Eye.minSeverity=0.6").Check(c));
        Expect(Make(H,"hediffDef=Eye,Arm mode=TotalCount minCount=2 maxCount=2").Check(c));
        c.health.hediffs.Add(new(arm,1));
        Expect(!h.Check(c));
        for (int i=0;i<130;i++) DefDatabase<HediffDef>.AllDefsListForReading.Add(new(){defName="Extra"+i});
        var large=Make(H,"mode=Any hediffDef="+string.Join(",",DefDatabase<HediffDef>.AllDefsListForReading.ConvertAll(d=>d.defName)));
        Expect(large.Check(c) && !large.Check(new()));
        GeneDef a=new(){defName="A",biostatMet=-2,biostatCpx=3}, b=new(){defName="B",biostatMet=1};
        DefDatabase<GeneDef>.AllDefsListForReading=[a,b];
        c.genes.Xenotype.defName="X";
        DefDatabase<XenotypeDef>.AllDefsListForReading=[c.genes.Xenotype];
        c.genes.Endogenes=[new(a,true,false)];
        c.genes.Xenogenes=[new(b,false,true)];
        c.genes.GenesListForReading=[..c.genes.Endogenes,..c.genes.Xenogenes];
        var g=Make(G,"geneDef=A,B mode=Any state=Active minCount=1 maxCount=1 xenotypeDef=X maxMetabolism=-2 minComplexity=3");
        Expect(g.Check(c));
        Expect(Make(G,"geneDef=B source=Xenogene state=Overridden").Check(c));
        Expect(Make(G,"geneDef=B state=Active mode=None").Check(c));
        Expect(!Make(G,"geneDef=A source=Xenogene").Check(c));
        Expect(!g.Check(new()));
        ResearchProjectDef p=new(){defName="P",ProgressPercent=1}, q=new(){defName="Q",ProgressPercent=0.4f};
        DefDatabase<ResearchProjectDef>.AllDefsListForReading=[p,q];
        var t=Make(T,"techLevel=Industrial minPercent=50 maxPercent=50 minCount=1");
        Expect(t.Check(c) && t.Check(new()) && ResearchProjectDef.reads==2);
        Expect(Make(T,"researchDef=Q minProgress=40 maxProgress=40").Check(c));
        Expect(Make(T,"techLevel=Industrial exclude=Q").Check(c));
        Expect(Make(T,"techLevel=Industrial exclude=P,Q")==null);
        var partialTech=Make(T,"researchDef=Q minProgress=80");
        Expect(!partialTech.Check(c));
        q.ProgressPercent=1;
        ResearchProgressChecker.Invalidate();
        Expect(!t.Check(c));
        Current.Game.TicksGame++;
        Expect(!t.Check(c) && partialTech.Check(c));
        Current.Game=new(){TicksGame=1};
        q.ProgressPercent=0;
        Expect(t.Check(c));
        c.MapHeld = new();
        c.thingIDNumber=1;
        var peer=new ConditionCheckContext{thingIDNumber=2,MapHeld=c.MapHeld};
        peer.genes.Xenotype=c.genes.Xenotype;
        c.MapHeld.pawns=[c,peer];
        Find.Maps=[c.MapHeld];
        const string C="PawnColonyGene", A="PawnAbility", B="ColonyBuilding";
        var colony=Make(C,"geneDef=A state=Active excludeSelf=true minPercent=100 minCount=1");
        Expect(!colony.Check(c) && colony.Check(peer) && c.MapHeld.pawnReads==1);
        Expect(Make(C,"sameXenotype=true excludeSelf=true minCount=1 maxCount=1").Check(c));
        var otherMap=new Map();
        var away=new ConditionCheckContext{thingIDNumber=3,MapHeld=otherMap};
        otherMap.pawns=[away];
        Find.Maps.Add(otherMap);
        Expect(!colony.Check(away) && otherMap.pawnReads==1);
        Expect(Make(C,"scope=HomeMaps minDistinct=2").Check(c));
        PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists_NoLodgers=[c,peer,away,new Pawn{thingIDNumber=4}];
        Expect(Make(C,"scope=AllColonists minCount=4").Check(c));
        var spell=new AbilityDef{defName="Spell",IsPsycast=true,level=3};
        var skill=new AbilityDef{defName="Skill"};
        DefDatabase<AbilityDef>.AllDefsListForReading=[spell,skill];
        c.abilities.abilities=[new(skill)];
        c.abilities.AllAbilitiesForReading=[..c.abilities.abilities,new(spell)];
        var ability=Make(A,"source=Temporary abilityDef=Spell minLevel=3 minCount=1");
        Expect(ability.Check(c) && !Make(A,"source=Permanent abilityDef=Spell").Check(c));
        ModsConfig.RoyaltyActive=false;
        Expect(!ability.Check(c));
        ModsConfig.RoyaltyActive=true;
        var bench=new ThingDef{defName="Bench"};
        DefDatabase<ThingDef>.AllDefsListForReading=[bench];
        var built=new Building{def=bench};
        c.MapHeld.allBuildingsColonist=[built,new Frame{def=bench}];
        var buildings=Make(B,"buildingDef=Bench Bench.minCount=1 Bench.maxCount=1 requirePower=true");
        Expect(buildings.Check(c) && buildings.Check(peer) && c.MapHeld.buildingReads==1);
        built.power.PowerOn=false;
        Current.Game.TicksGame++;
        Expect(!buildings.Check(c) && c.MapHeld.buildingReads==2);
        Expect(Make(B,"buildingDef=Bench maxCount=0 requirePower=true").Check(c));
        Expect(Make(B,"buildingDef=Bench mode=None").Check(away));
        var homes=Make(B,"scope=HomeMaps minDistinct=1");
        Expect(homes.Check(c));
        Current.Game=new(){TicksGame=Current.Game.TicksGame};
        Find.Maps=[];
        Expect(!homes.Check(c));
        const string E="PawnExploration", Q="QuestHistory", D="PawnAnimalBond";
        var game=Current.Game;
        var manager=game.history=new GameComponent_TraitHistory(game);
        int discoveries = 0;
        GameComponent_TraitHistory.AwayChanged += (owner, row, map) => {
            if (map == null) return;
            Expect(owner == c && row.Away.Maps.Contains(map.uniqueID) && !map.IsPlayerHome);
            discoveries++;
        };
        var dog=new Pawn {thingIDNumber=55,MapHeld=c.MapHeld,def=new(){defName="Dog",race=new(){Animal=true}},
                          kindDef=new(){defName="Husky"}};
        DefDatabase<ThingDef>.AllDefsListForReading.Add(dog.def);
        DefDatabase<PawnKindDef>.AllDefsListForReading=[dog.kindDef];
        c.relations.DirectRelations=[new(PawnRelationDefOf.Bond,dog)];
        dog.relations.DirectRelations=[new(PawnRelationDefOf.Bond,c)];
        c.MapHeld.uniqueID=7;
        manager.LoadedGame();
        manager.LoadedGame();
        Expect(manager.FindPerson(c).All.Maps.Count==1 && manager.FindPerson(c).Bonds.Count==1);
        Expect(manager.FindPerson(c).Away==null);
        var live=Make(D,"raceDef=Dog sameMap=true minDistinct=1");
        var historical=Make(D,"history=true pawnKindDef=Husky minCount=1 maxCount=1");
        Expect(live.Check(c) && historical.Check(c));
        dog.MapHeld=null;
        Expect(!live.Check(c) && historical.Check(c));
        var lost=Make(D,"history=true minLost=1");
        var deaths=Make(D,"history=true minDeaths=1");
        Expect(!lost.Check(c) && !deaths.Check(c));
        var bond=PawnRelationDefOf.Bond;
        NodePatch_BondWithAnimal.Prefix(c.relations,bond,dog,out var change);
        NodePatch_BondWithAnimal.Postfix(c.relations,c,bond,dog,change,true);
        Expect(!change && bondEvents==0);
        NodePatch_BondWithAnimal.Prefix(c.relations,new PawnRelationDef(),dog,out change);
        Expect(!change);
        HistoryBondRemovalPatch.Postfix(c,bond,dog,false,true);
        Expect(BestFriend.Changes.Count==0);
        Expect(!lost.Check(c));
        c.relations.DirectRelations.Clear();
        dog.relations.DirectRelations.Clear();
        HistoryBondRemovalPatch.Postfix(dog,bond,c,true,true);
        Expect(BestFriend.Changes.Count==1 && BestFriend.Changes[0]==(c,dog));
        Expect(lost.Check(c) && !deaths.Check(c));
        NodePatch_BondWithAnimal.Prefix(dog.relations,bond,c,out change);
        dog.relations.DirectRelations.Add(new(bond,c));
        c.relations.DirectRelations.Add(new(bond,dog));
        NodePatch_BondWithAnimal.Postfix(dog.relations,dog,bond,c,change,true);
        Expect(change && bondEvents==1 && historical.Check(c));
        Expect(BestFriend.Changes.Count==2 && BestFriend.Changes[1]==(c,dog));
        var owners=GameComponent_TraitHistory.CaptureOwners(dog);
        Expect(owners.Count==1 && owners[0]==c);
        dog.Dead=true;
        c.relations.DirectRelations.Clear();
        foreach(var owner in owners) manager.Bond(owner,dog,died:true);
        Expect(deaths.Check(c) && historical.Check(c) && GameComponent_TraitHistory.CaptureOwners(dog)==null);
        c.Dead=true;
        c.Dead=false;
        Expect(historical.Check(c) && !live.Check(c));
        var orbit=new Map{uniqueID=8,IsPlayerHome=false,Biome=new(){defName="Orbit",inVacuum=true}};
        orbit.Tile.LayerID=1;
        orbit.Tile.Landmark=new(){def=new(){defName="Site"}};
        orbit.Tile.mutatorsNullable.Add(new(){defName="Crater"});
        DefDatabase<BiomeDef>.AllDefsListForReading=[orbit.Biome];
        DefDatabase<LandmarkDef>.AllDefsListForReading=[orbit.Tile.Landmark.def];
        DefDatabase<TileMutatorDef>.AllDefsListForReading=orbit.Tile.mutatorsNullable;
        var visits=Make(E,"biomeDef=Orbit landmarkDef=Site mutatorDef=Crater minTileCount=2 requireSpace=true");
        manager.Visit(c,orbit);
        manager.Visit(c,orbit);
        Expect(discoveries == 1);
        Expect(visits.Check(c) && !visits.Check(peer));
        Expect(!Make(E,"excludeHome=true minMapCount=2").Check(c));
        Expect(manager.FindPerson(c).All.Maps.Count==2 && manager.FindPerson(c).All.Tiles.Count==2);
        var job=new QuestScriptDef{defName="Rescue"};
        DefDatabase<QuestScriptDef>.AllDefsListForReading=[job];
        var active=new Quest{root=job,AccepterPawn=c,result=QuestState.Ongoing};
        Find.QuestManager.QuestsListForReading=[
            new(){root=job,AccepterPawn=c,result=QuestState.EndedSuccess},
            new(){root=job,AccepterPawn=peer,result=QuestState.EndedFailed},
            new(){root=job,result=QuestState.EndedSuccess,hidden=true},
            new(){root=job,result=QuestState.EndedSuccess,EverAccepted=false},
            new(){root=job,result=QuestState.EndedOfferExpired},active];
        var quests=Make(Q,"minSuccess=1 maxSuccess=1 minFailure=1 maxFailure=1 minSuccessRate=50 minDistinct=1");
        var personal=Make(Q,"scope=Accepter questDef=Rescue minSuccessRate=100");
        Expect(quests.Check(c) && personal.Check(c) && !personal.Check(peer));
        Expect(Make(Q,"includeHidden=true minSuccess=2").Check(c));
        Expect(Quest.reads==5);
        active.result=QuestState.EndedFailed;
        manager.Quests.Changed(active);
        Expect(!quests.Check(c) && !personal.Check(c) && Quest.reads==6);
        var progress=new List<CheckerProgress>();
        int version=manager.FindPerson(c).BondVersion;
        deaths.CollectProgress(c,progress);
        visits.CollectProgress(c,progress);
        Expect(progress.Count==2 && progress[0].Reached && progress[1].Value==2);
        Expect(manager.FindPerson(c).BondVersion==version);
        var lower=Make(R,"recordDef=Shots minValue=20");
        progress.Clear();
        lower.CollectProgress(c,progress);
        Expect(progress.Count==1 && progress[0].Fraction==0.5f && !progress[0].Reached);
        progress.Clear();
        Make(H,"hediffDef=Eye Eye.minCount=3").CollectProgress(c,progress);
        Expect(progress.Count==1 && progress[0].Value==2);
        progress.Clear();
        Make(T,"techLevel=Industrial minPercent=80").CollectProgress(c,progress);
        Expect(progress.Count==1 && progress[0].Value==50);
        progress.Clear();
        Make(B,"buildingDef=Bench Bench.minCount=2").CollectProgress(c,progress);
        Expect(progress.Count==1 && progress[0].Value==1);
        progress.Clear();
        Make(G,"minCount=5").CollectProgress(c,progress);
        Expect(progress.Count==1 && progress[0].Value==2);
        progress.Clear();
        Make(A,"minCount=3").CollectProgress(c,progress);
        Expect(progress.Count==1 && progress[0].Value==2);
        progress.Clear();
        Make(C,"minCount=3").CollectProgress(c,progress);
        Expect(progress.Count==1 && progress[0].Value==2);
        progress.Clear();
        Make(Q,"minSuccess=2").CollectProgress(c,progress);
        Expect(progress.Count==1 && progress[0].Value==1);
        var preview=new Pawn{thingIDNumber=123};
        visits.CollectProgress(preview,progress);
        Expect(manager.FindPerson(preview)==null);
        Current.Game=new();
        Current.Game.history=new(Current.Game);
        Expect(!visits.Check(c) && !historical.Check(c));
        Current.Game=game;
        HistoryDiscardPatch.Postfix(peer);
        Expect(manager.FindPerson(peer)!=null);
        peer.Discarded=true;
        HistoryDiscardPatch.Postfix(peer);
        Expect(manager.FindPerson(peer)==null && visits.Check(c));
        RuleChecker[] rules=[r,h,g,t,colony,ability,buildings,visits,quests,historical];
        for(int i=0;i<1000;i++) foreach(var rule in rules) rule.Check(c);
        int pawnReads=c.MapHeld.pawnReads, buildingReads=c.MapHeld.buildingReads;
        int before=ResearchProjectDef.reads;
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++) foreach(var rule in rules) rule.Check(c);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Expect(before==ResearchProjectDef.reads && bytes==0 && Quest.reads==6);
        Expect(pawnReads==c.MapHeld.pawnReads && buildingReads==c.MapHeld.buildingReads);
        // 400 个调用分散在 60 刻，必须只扫一遍。用访问次数断言，避免机器速度影响回归。
        Map stressMap=new(){uniqueID=101};
        var crowd=new ConditionCheckContext[400];
        for(int i=0;i<crowd.Length;i++) {
            crowd[i]=new(){thingIDNumber=1000+i,MapHeld=stressMap};
            stressMap.pawns.Add(crowd[i]);
        }
        List<Building> blocks=[];
        for(int i=0;i<5000;i++) blocks.Add(new(){def=bench});
        stressMap.allBuildingsColonist=blocks;
        var population=Make(C,"minCount=400");
        var structures=Make(B,"minCount=5000");
        var science=Make(T,"techLevel=Industrial minCount=1");
        Current.Game.TicksGame=100;
        before=ResearchProjectDef.reads;
        bool ok=true;
        for(int i=0;i<crowd.Length;i++) {
            Current.Game.TicksGame=100+i*60/crowd.Length;
            ok &= population.Check(crowd[i]) && structures.Check(crowd[i]) && science.Check(crowd[i]);
        }
        Expect(ok && stressMap.pawnReads==1 && stressMap.scans==1 && ResearchProjectDef.reads-before==2);
        Current.Game.TicksGame++;
        Expect(population.Check(crowd[0]) && structures.Check(crowd[0]) && science.Check(crowd[0]));
        Expect(stressMap.pawnReads==2 && stressMap.scans==2 && ResearchProjectDef.reads-before==4);
        blocks[0]=new Frame{def=bench};
        ColonyBuildingChecker.Invalidate();
        stressMap.pawns.RemoveAt(399);
        MapTraitCache.TraitRevision++;
        Expect(!population.Check(crowd[0]) && !structures.Check(crowd[0]));
        Find.Maps=[stressMap];
        Expect(homes.Check(crowd[0]));
        stressMap.IsPlayerHome=false;
        Current.Game.TicksGame++;
        Expect(!homes.Check(crowd[0]));
        Current.Game.TicksGame=90;
        blocks[0]=built;
        Expect(structures.Check(crowd[0]) && stressMap.scans==5);
        Console.WriteLine("400 calls / 60 ticks: 1 roster scan, 1 building scan, 1 research pass");
        TestQuestIndex();
        TestHotRules();
        Console.WriteLine($"PASS {tests} assertions, 100000 warm checks: {bytes} bytes, 0 extra research reads");
    }
}
'''

with tempfile.TemporaryDirectory() as directory:
    root = Path(directory)
    for prefix in ("CheckerParameterFactory", "PawnRecordChecker", "PawnMultiHediffChecker",
                   "PawnGeneChecker", "ResearchProgressChecker", "PawnColonyGeneChecker",
                   "ColonyBuildingChecker", "PawnAbilityChecker", "ICheckerProgress", "CheckerProgress",
                   "PawnAnimalBondChecker", "PawnExplorationChecker", "QuestHistoryChecker",
                   "GameComponent_TraitHistory", "PawnTraitHistory", "QuestHistoryIndex"):
        (root / (prefix + ".cs")).write_text(read_source(prefix + "_*.cs"), encoding="utf8")
    body = read_source("PawnBodyPartChecker_*.cs").replace("public class PawnBodyPartChecker", "internal class PawnBodyPartChecker")
    (root / "Body.cs").write_text(body, encoding="utf8")
    nodes = read_source("PatchManager_EventTriggerNodes_*.cs")
    hooks = read_source("Patch_TraitHistory_*.cs")
    start = nodes.index("public static class NodePatch_BondWithAnimal")
    parts = [nodes[start:nodes.index("#endregion", start)]]
    for name in ("HistoryBondRemovalPatch", "HistoryDiscardPatch"):
        start = hooks.index("internal static class " + name)
        parts.append(hooks[start:hooks.index("\n}", start)+2])
    (root / "Program.cs").write_text(STUBS + TEST.replace("// HISTORY_HOOKS", "\n".join(parts)), encoding="utf8")
    (root / "Probe.csproj").write_text(
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework>'
        '<OutputType>Exe</OutputType></PropertyGroup></Project>', encoding="utf8")
    subprocess.run(["dotnet", "run", "-c", "Release", "--project", "Probe.csproj"], cwd=root, check=True)
