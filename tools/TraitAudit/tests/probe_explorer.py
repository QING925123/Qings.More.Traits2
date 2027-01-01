"""读取正式心得配置，在隔离进程调用实际条件判断和属性合并方法。"""
from combat_probe import definition, method, read_source, run

config = definition("HediffDefs/QING_Exploration.xml", "QING_Hediff_Exploration")
rules = config.findall(".//rewards/li")
ranks = config.findall(".//ranks/li")
assert [r.findtext("id") for r in ranks] == ["Rookie", "Veteran", "Wayfarer", "Legend"]
assert len(rules) == len({r.findtext("id") for r in rules}) == 20
assert all(r.get("MayRequire") == "Ludeon.RimWorld.Odyssey" for r in rules
           if r.findtext("kind") in ("Landmark", "Space"))
for r in rules:
    for b in r.findall("biomes/li"):
        if b.text in ("LavaField", "GlacialPlain"):
            assert b.get("MayRequire") == "Ludeon.RimWorld.Odyssey"

wanderer = read_source("Patch_WorldWanderer_*.cs")
# 只移除声明式装配和游戏命名空间，补丁主体、预估作用域和最终清理均执行正式代码。
patches = "\n".join(line for line in wanderer[wanderer.index("internal static class WorldWanderer"):].splitlines()
                    if not line.startswith(("[", "    typeof(")))
source = read_source("ExplorationRules_*.cs")
code = """
using System.Text;
class Footprints {
    public HashSet<int> Maps = [], Tiles = [];
    public HashSet<string> Biomes = [], Mutators = [], Landmarks = [];
    public bool Space;
}
class ModsConfig { public static bool OdysseyActive; }
class StatModifier { public string stat; public float value; }
class HediffStage { public List<StatModifier> statOffsets=[], statFactors=[]; }
class Def { public string defName; }
""" + source[source.index("public enum"):source.index("/// <summary>同一")] + """
class ExplorationReward {
    """ + next(line for line in source.splitlines() if "internal int RequiredInsights" in line) + """
    public string id;
    public ExplorationKind kind;
    public int threshold;
    public Def landmark, mutator;
    public List<Def> biomes;
    public List<StatModifier> percent, offsets;
    public float mass;
""" + "".join(method("ExplorationRules_", name) for name in
              ("internal int Progress", "internal void Apply", "private static void Add")) + """
}
class Pawn {
    public bool Dead, Spawned, explorer=true;
    public Caravan caravan;
    public Entry entry;
    public Caravan GetCaravan()=>caravan;
}
class Caravan { public List<Pawn> PawnsListForReading=[]; }
class Dialog_FormCaravan { public List<Pawn> transferables=[]; }
static class TransferableUtility { public static List<Pawn> GetPawnsFromTransferables(List<Pawn> list)=>list; }
static class QING_TraitCache { public static bool HasTrait(Pawn member,string id)=>id=="QING_TXJ" && member.explorer; }
static class Hediff_Exploration { public static Entry For(Pawn pawn)=>pawn.entry; }
static class TraitSilence { public static bool Suppresses(Entry entry)=>entry.silent; }
static class Translation { public static string Translate(this string key, string value)=>value; }
#nullable enable annotations
""" + patches + """
#nullable restore annotations
class Entry {
    public List<ExplorationReward> Rules, Ranks;
    public HediffStage stage;
    public float mass;
    public int EarnedCount;
    public bool silent, legendary;
""" + next(line for line in read_source("Hediff_Exploration_*.cs").splitlines() if "internal bool WorldWanderer" in line) + """

    bool Has(ExplorationReward rule) => Rules.IndexOf(rule)<EarnedCount;
""" + next(line for line in read_source("Hediff_Exploration_*.cs").splitlines() if "internal bool HasRank" in line) + """
""" + method("Hediff_Exploration_", "private void Rebuild").replace("private void", "public void") + """
}
class Program {
    static float Hunger(Pawn pawn, bool estimate=false) {
        float cost=1;
        WorldWandererHunger.Postfix(pawn,estimate,ref cost);
        return cost;
    }
    static void Expect(bool value) { if (!value) throw new Exception("Exploration mismatch"); }
    static void Main() {
        var seen = new Footprints();
        List<ExplorationReward> rules = [], ranks = [];
"""
for r in rules + ranks:
    kind = r.findtext("kind", "Maps")
    fields = ['id="' + r.findtext("id") + '"', f"kind=ExplorationKind.{kind}", "threshold=" + r.findtext("threshold", "1")]
    for key in ("landmark", "mutator"):
        name = r.findtext(key)
        if name:
            fields.append(f'{key}=new(){{defName="{name}"}}')
            code += f'seen.{"Landmarks" if key=="landmark" else "Mutators"}.Add("{name}");\n'
    if kind == "Environment":
        names = [b.text for b in r.findall("biomes/li")]
        fields.append("biomes=[" + ",".join(f'new(){{defName="{x}"}}' for x in names) + "]")
        code += "".join(f'seen.Biomes.Add("{x}");\n' for x in names)
    for key in ("percent", "offsets"):
        if r.find(key) is not None:
            fields.append(key + "=[" + ",".join(f'new(){{stat="{s.tag}",value={s.text}f}}'
                                               for s in r.find(key)) + "]")
    fields.append("mass=" + r.findtext("mass", "0") + "f")
    code += ("rules" if r in rules else "ranks") + ".Add(new(){" + ",".join(fields) + "});\n"

run(code + """
        seen.Space = true;
        for (int i=0; i<25; i++) seen.Maps.Add(i);
        for (int i=0; i<10; i++) { seen.Tiles.Add(i); seen.Mutators.Add("Mod"+i); }
        foreach (var r in rules) Expect(r.Progress(null)==0);
        Expect(rules.Count(r=>r.Progress(seen)>=r.threshold)==11);
        ModsConfig.OdysseyActive=true;
        var entry = new Entry { Rules=rules, Ranks=ranks };
        Expect(ranks.Select(r=>r.RequiredInsights(10)).SequenceEqual(new[]{3,5,8,10}));
        Expect(ranks.Select(r=>r.RequiredInsights(11)).SequenceEqual(new[]{3,6,9,11}));
        for (int n=0;n<=20;n++) {
            entry.EarnedCount=n;
            Expect(ranks.Count(entry.HasRank)==n/5);
        }
        foreach (var r in rules) Expect(r.Progress(seen)>=r.threshold);
        for (int pass=0;pass<2;pass++) {
            entry.Rebuild();
            var stage=entry.stage;
            float mass=entry.mass;
            float Factor(string s)=>stage.statFactors.Single(x=>x.stat==s).value;
            float Offset(string s)=>stage.statOffsets.Single(x=>x.stat==s).value;
            Expect(mass==45 && stage.statFactors.Count==10 && stage.statOffsets.Count==4);
            Expect(Math.Abs(Factor("MoveSpeed")-1.13f)<0.00001f);
            Expect(Math.Abs(Factor("MiningSpeed")-1.10f)<0.00001f);
            Expect(Math.Abs(Factor("ForagedNutritionPerDay")-1.59f)<0.00001f);
            Expect(Math.Abs(Factor("RestFallRateFactor")-.9f)<.00001f);
            Expect(Math.Abs(Factor("WorkSpeedGlobal")-1.25f)<.00001f);
            Expect(Math.Abs(Factor("GlobalLearningFactor")-1.2f)<.00001f);
            Expect(Math.Abs(Factor("ResearchSpeed")-1.15f)<.00001f);
            Expect(Math.Abs(Factor("RestRateMultiplier")-1.1f)<.00001f);
            Expect(Offset("VacuumResistance")==.2f);
            Expect(Offset("ComfyTemperatureMax")==15.5f && Offset("ComfyTemperatureMin")==-15.5f);
        }
        seen.Landmarks.Remove("Oasis");
        seen.Mutators.Add("Oasis");
        seen.Maps.Remove(24);
        Expect(rules.Count(r=>r.Progress(seen)>=r.threshold)==18);
        var team=new Caravan();
        var leader=new Pawn {entry=entry,caravan=team};
        var animal=new Pawn {caravan=team};
        var members=team.PawnsListForReading;
        members.AddRange([animal,leader]);
        Expect(entry.WorldWanderer && Hunger(animal)==.75f && Hunger(leader)==.75f);
        int ticks=3300;
        var explanation=new StringBuilder();
        WorldWandererSpeed.Postfix(members,false,explanation,ref ticks);
        Expect(ticks==2200 && explanation.Length>0);
        Expect(WorldWanderer.TravelTicks(3300,true,members)==3300);
        Expect(WorldWanderer.TravelTicks(0,true,members)==0);
        Expect(WorldWanderer.TravelTicks(1,false,members)==1);
        members.Add(new Pawn {entry=entry});
        Expect(Hunger(animal)==.75f && WorldWanderer.TravelTicks(3300,false,members)==2200);
        members.RemoveAt(2);
        leader.Dead=true;
        Expect(Hunger(animal)==1);
        leader.Dead=false;
        leader.explorer=false;
        Expect(Hunger(animal)==1);
        leader.explorer=true;
        entry.silent=true;
        Expect(Hunger(animal)==1 && WorldWanderer.TravelTicks(3300,false,members)==3300);
        entry.silent=false;
        WorldWandererFoodEstimate.Prefix([animal],out var before);
        Expect(Hunger(animal,true)==1 && Hunger(animal)==.75f);
        WorldWandererFoodEstimate.Finalizer(before);
        Expect(Hunger(animal,true)==.75f);
        members.Remove(leader);
        Expect(Hunger(animal)==1);
        leader.Spawned=true;
        leader.caravan=null;
        Expect(Hunger(leader)==1);
        WorldWandererSupplies.Prefix(new Dialog_FormCaravan {transferables=[leader,animal]},out var old);
        Expect(Hunger(leader,true)==.75f && Hunger(leader)==1);
        WorldWandererFoodEstimate.Prefix([animal],out var nested);
        Expect(Hunger(animal,true)==1);
        WorldWandererFoodEstimate.Finalizer(nested);
        Expect(Hunger(animal,true)==.75f);
        WorldWandererSupplies.Finalizer(old);
        Expect(WorldWanderer.Preview==null && Hunger(leader,true)==1);
        entry.EarnedCount=19;
        entry.Rebuild();
        Expect(!entry.WorldWanderer && entry.mass==15);
        entry.EarnedCount=0;
        entry.Rebuild();
        Expect(entry.mass==0 && entry.stage.statFactors.Count==0);
        Console.WriteLine("PASS 20 insights, 4 ranks, DLC thresholds, stacked rebuild, World Wanderer speed, food, split and previews");
    }
}
""")
