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
