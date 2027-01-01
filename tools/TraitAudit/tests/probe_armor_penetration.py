"""真实负重分档、状态取值与穿透后缀。仅替换角色、装备质量查询与原版返回值。"""
from combat_probe import definition, method, run, read_source

hd = definition("HediffDefs/QING_OtherComps.xml", "QING_TitanStrength")
assert not hd.findall(".//MeleeArmorPenetration")
values = [float(n.text) for n in hd.findall(".//armorPenetrationOffsets/li")]
assert values == [0, .15, .30, .45]
stages = [float(n.text) for n in hd.findall("stages/li/minSeverity")]
assert "new[] { typeof(Verb), typeof(Pawn) }" in read_source("PatchManager_Combat_*.cs")
run("""
class Pawn {
    public object inventory = new();
    public Pawn health => this;
    public Pawn hediffSet => this;
    public Pawn story => this;
    public Pawn traits => this;
    public bool active = true;
    public bool HasTrait(int d) => active;
    public HediffComp_TitanStrength effect;
    public HediffComp_TitanStrength GetFirstHediffOfDef(int d) => effect;
}
class Verb { public bool IsMeleeAttack = true; }
static class QING_TraitsDefOf { public const int QING_TitanStrength=1, QING_HFRY=2; }
class TraitSilence { public static bool muted; public static bool Suppresses(object h)=>muted; }
class MassUtility { public static float mass; public static float GearAndInventoryMass(Pawn p)=>mass; }
class HediffCompProperties_TitanStrength { public List<float> armorPenetrationOffsets = [""" +
    ",".join(f"{v}f" for v in values) + """]; }
class HediffComp_TitanStrength {
""" + next(line for line in read_source("HediffComp_TitanStrength_*.cs").splitlines()
           if "const float KilogramsPerLevel =" in line) + """
    public object props = new HediffCompProperties_TitanStrength();
    public Pawn pawn = new();
    HediffComp_TitanStrength parent => this;
    public float Severity, cachedMassCarried;
    int cachedLevel;
    public int CurStageIndex => Array.FindLastIndex(new float[]{""" +
    ",".join(f"{v}f" for v in stages) + """}, v=>v<=Severity);
    public HediffComp_TitanStrength TryGetComp<T>() => this;
""" + "".join(method("HediffComp_TitanStrength_", sig) for sig in
              ("private int GetCarryWeightLevel", "private void UpdateSeverityBasedOnCarryWeight",
               "internal static float PenetrationBonus")) +
    method("PatchManager_Combat_", "internal static void Postfix(Verb ownerVerb") + """
    static void Main() {
        var h = new HediffComp_TitanStrength();
        var p = h.pawn;
        var v = new Verb();
        void Check(float delta) {
            foreach (float original in new[]{.3f, 17f*.015f, .9f}) {
                float actual = original;
                Postfix(v,p,ref actual);
                if(Math.Abs(actual-original-delta)>.00001f) throw new Exception($"Unexpected {actual}");
            }
        }
        Check(0);
        p.effect=h;
        foreach(var (kg,bonus) in new[]{(29.99f,0f),(30f,.15f),(59.99f,.15f),(60f,.30f),(89.99f,.30f),(90f,.45f)}) {
            MassUtility.mass=kg;
            h.UpdateSeverityBasedOnCarryWeight();
            Check(bonus);
        }
        p.active=false; Check(0); p.active=true;
        TraitSilence.muted=true; Check(0); TraitSilence.muted=false;
        v.IsMeleeAttack=false; Check(0); v.IsMeleeAttack=true; Check(.45f);
        p.effect=null; Check(0);
        Console.WriteLine("PASS 6 weight boundaries, fixed/derived inputs, removal, suppression, silence, ranged");
    }
}
""")

# 复用正式近战上下文，模拟原版逐段返回及 Harmony 跳过原方法、异常清理的顺序。
combat = read_source("PatchManager_Combat_*.cs")
assert "TryStartCastOn" not in combat
assert "MeleeAttackDamage_Patch.RecordDamage(__instance, dinfo)" in combat
run("""
class Thing {}
class Pawn : Thing {
    public bool Dead;
    public object story = new();
    public Pawn stances => this;
    public Pawn stunner => this;
    public int stuns;
    public float chance = 1;
    public float GetStatValue(object stat) => chance;
    public void StunFor(int t, object source, bool a, bool b) {
        if(t != 100) throw new Exception("duration");
        stuns++;
    }
}
class LocalTargetInfo { public Thing Thing; }
class DamageInfo { public Pawn Instigator; }
class DamageWorker { public class DamageResult { public float totalDamageDealt; } }
class Verb_MeleeAttackDamage { public Pawn CasterPawn; public bool CasterIsPawn => true; }
static class PerceptionCombat {
    public static bool dodge;
    public static bool BeforeMelee(LocalTargetInfo t, ref DamageWorker.DamageResult r) => !dodge;
}
static class QING_TraitsDefOf { public static object QING_MeleeStunChance = new(); }
static class MPSafeRandom {
    public static int rolls;
    public static float Value(Pawn p, string key) { rolls++; return .5f; }
}
static class LogUtil { public static void WarningOnce(string s,int k) => throw new Exception(s); }
class CombatTest {
    static int others;
    static void TryTriggerAttackEffect(Pawn a, Pawn b, bool melee, float damage) => others++;
""" + method("PatchManager_Combat_", "public static class MeleeAttackDamage_Patch") + """
    static void Main() {
        var actor=new Pawn(); var victim=new Pawn(); var hit=new DamageInfo{Instigator=actor};
        var target=new LocalTargetInfo{Thing=victim};
        var verb=new Verb_MeleeAttackDamage{CasterPawn=actor};
        void Attack(float last,Action body=null,bool error=false) {
            var r=new DamageWorker.DamageResult();
            bool run=MeleeAttackDamage_Patch.Prefix(target,verb,ref r,out var scope);
            if(run) { body?.Invoke(); r.totalDamageDealt=last; }
            if(!error) MeleeAttackDamage_Patch.Postfix(target,verb,r,ref scope);
            MeleeAttackDamage_Patch.Finalizer(ref scope);
        }
        void Hit()=>MeleeAttackDamage_Patch.RecordDamage(victim,hit);
        void Check(int expected,int effects) {
            if(victim.stuns!=expected || MPSafeRandom.rolls!=expected || others!=effects)
                throw new Exception($"stuns={victim.stuns}, rolls={MPSafeRandom.rolls}, effects={others}");
        }
        Attack(0); PerceptionCombat.dodge=true; Attack(8); PerceptionCombat.dodge=false;
        Attack(0,()=>MeleeAttackDamage_Patch.RecordDamage(actor,hit));
        Attack(0,()=>MeleeAttackDamage_Patch.RecordDamage(victim,new DamageInfo{Instigator=victim}));
        Attack(0,Hit,true); Attack(0); Check(0,0);
        Attack(0,Hit); Check(1,0);
        Attack(8,()=>{Hit(); Hit();}); Check(2,1);
        Attack(0,()=>{Hit(); Attack(0);}); Check(3,1);
        Attack(0,()=>Attack(4)); Check(4,2);
        victim.Dead=true; Attack(0,Hit); victim.Dead=false;
        actor.chance=0; Attack(3); Check(4,3);
        Console.WriteLine("PASS melee stun: blocked, dodge, nested, exception, multi-hit, dead, unchanged secondary effects");
    }
}
""")
