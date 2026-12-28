"""用生产随机数与事件序号跑同 tick 多次命中。Gen.HashCombineInt 取自本地原版。"""
from combat_probe import definition, method, read_source, run

for key, rank, count, group in [('WYSZ', 'R', 3, 'PlagueBearer'), ('ZRTH', 'SR', 2, None)]:
    effects = definition(f"TraitDefs/Qing_Traits_{rank}.xml", 'QING_'+key).findall('.//hediffEffects/li')
    assert len(effects) == count
    assert all(float(e.findtext("chance")) == .7 and e.findtext("chanceGroup") == group for e in effects)
assert "attackSerial ??= AttackSequence.Next()" in read_source("PatchManager_Combat_*.cs")
assert "i, config.chanceGroup" in read_source("Comp_TraitAttackEffect_特*.cs")
assert "!roll.Passes" in read_source("Comp_TraitAttackEffect_Threshold*.cs")
run("""
using System.Linq;
class Pawn {
    public int thingIDNumber = 123;
    public Pawn health => this;
    public Pawn hediffSet => this;
    public bool HasHediff(HediffDef def) => false;
}
class Game { public T GetComponent<T>() where T:class => null; }
class GameComponent { public virtual void ExposeData() {} }
static class Current { public static Game Game => null; }
static class GenTicks { public static int TicksGame = 999; }
static class Scribe_Values {
    static Dictionary<string,int> values = new();
    public static bool loading;
    public static void Look(ref int x,string k,int fallback) {
        if (loading) x = values[k]; else values[k] = x;
    }
}
static class Gen {
    public static int HashCombineInt(int seed,int value) =>
        (int)(seed ^ (value + 2654435769u + (seed << 6) + (seed >> 2)));
}
class HediffDef {}
class DefDatabase<T> { public static HediffDef GetNamedSilentFail(string name) => new(); }
class HediffEffectConfig {
    public string hediffDefName = "test";
    public bool ignoreExisting = false;
    public int cooldownTicks = 0;
    public float chance = .7f;
}
"""
+ "static class MPSafeRandom { static readonly Dictionary<string,int> contextHashCache = new(); const int ContextHashCacheLimit=1024;"
+ "".join(method("MPSafeRandom_", sig) for sig in (
    "public static float Value(", "public static int DeterministicStringHash(",
    "private static int GenerateSeed(", "private static int GetCachedContextHash(",
    "private static ulong NextBits(", "private static double ToUnitDouble("))
+ "}"
+ read_source("AttackRoll_*.cs").split("namespace QING_Traits;")[1]
+ """
class Test {
    bool immune;
    bool CheckImmunity(Pawn p, HediffDef d, HediffEffectConfig c) => !immune;
    bool CheckCooldown(int a,int b,string k,int ticks) => true;
""" + method("Comp_TraitAttackEffect_Filters", "private bool ShouldApplyEffect") + """
    static void Main() {
        var p = new Pawn();
        var seq = new AttackSequence(null);
        var t = new Test();
        var cfg = new HediffEffectConfig();
        int[] outcomes = new int[4];
        int plague = 0;
        for (int n = 1; n <= 20000; n++) {
            int id = seq.NextFor(999);
            if (id != n) throw new Exception("serial");
            AttackRoll Nature(int slot,int attacker=8) => new(attacker,id,"QING_ZRTH",slot,null);
            AttackRoll Plague(int slot) => new(8,id,"QING_WYSZ",slot,"PlagueBearer");
            bool Hit(AttackRoll r) => t.ShouldApplyEffect(p,p,cfg,false,r);
            bool shared = Hit(Plague(0));
            if (shared != Hit(Plague(1)) || shared != Hit(Plague(2))) throw new Exception("group");
            if (shared) plague++;
            t.immune = true;
            if (Hit(Plague(1))) throw new Exception("immune");
            t.immune = false;
            if (Nature(0).Passes(p,0) || !Nature(0).Passes(p,1) ||
                Nature(0).EffectIndex == Nature(0,9).EffectIndex ||
                Nature(0).EffectIndex == Plague(0).EffectIndex ||
                Plague(0).EffectIndex == Plague(1).EffectIndex) throw new Exception("keys");
            outcomes[(Hit(Nature(0)) ? 1 : 0) + (Hit(Nature(1)) ? 2 : 0)]++;
        }
        seq.ExposeData();
        Scribe_Values.loading = true;
        var restored = new AttackSequence(null);
        restored.ExposeData();
        if (restored.NextFor(999)!=20001 || restored.NextFor(1000)!=1) throw new Exception("restore");
        Console.WriteLine($"PASS plague={plague}/20000 nature[none,first,second,both]={string.Join(",",outcomes)}");
        int[] expected = [1800,4200,4200,9800];
        if (Math.Abs(plague-14000)>400 || outcomes.Where((x,i)=>Math.Abs(x-expected[i])>400).Any())
            throw new Exception("distribution");
    }
}
""")
