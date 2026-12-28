"""执行实际伤害前后缀，替身在两者之间模拟同步奖励、护盾或嵌套伤害。"""
import xml.etree.ElementTree as ET
from combat_probe import ROOT, definition, method, read_source, run

key = "Hediff_Electronic_FatalAvoidance"
file = "HediffDefs/QING_EventCounter.xml"
hd = definition(file, key)
assert hd.findtext("hediffClass") == "HediffWithComps" and hd.find("stages") is None
assert [c.get("Class") for c in hd.find("comps")] == ["QING_Traits.HediffCompProperties_FatalAvoidance"]
assert definition(file, "QING_Hediff_QING_BladeDance").findtext(".//maxCount") == "15"
for f in (file, "HediffDefs/QING_LevelStack.xml"):
    reward = ET.parse(ROOT / "MoreTraits/1.7/Defs" / f).find(f".//li[hediffDef='{key}']")
    assert reward.findtext("hediffRemoveOldHediff") == "true"
patch = method("Patch_EventCounter_事件", "internal static class Patch_EventCounter_PreApplyDamage")
assert "[HarmonyPriority(Priority.Last)]" in patch
run("""
using System.Linq;
class Pawn {
    public Pawn health => this;
    public Pawn hediffSet => this;
    public Hediff current;
    public Hediff GetFirstHediffOfDef(int def) => current;
    public void RemoveHediff(Hediff h) {
        if (current != h) throw new Exception("wrong removal");
        current = null;
    }
    public void Grant() => current = new Hediff();
}
class Hediff {
    readonly HediffComp_FatalAvoidance comp;
    public Hediff() => comp = new() {parent=this};
    public T TryGetComp<T>() where T:class => comp as T;
}
class HediffComp { public Hediff parent; }
static class TraitSilence { public static bool Suppresses(Hediff h) => silent; public static bool silent; }
static class QING_TraitsDefOf { public const int Hediff_Electronic_FatalAvoidance=1; }
class DamageDef {
    public bool harmsHealth=true, external=true;
    public bool ExternalViolenceFor(Pawn p) => external;
}
static class DamageDefOf { public static DamageDef SurgicalCut=new(); }
struct DamageInfo {
    public float Amount;
    public DamageDef Def;
    public void SetAmount(float amount) => Amount=amount;
}
static class EventCounterPatches {
    public static bool grant;
    public static void PreApplyDamagePrefix(Pawn p,ref DamageInfo d) {
        if(grant) p.Grant();
        grant=false;
    }
}
""" + method("FatalAvoidance_", "sealed class HediffComp_FatalAvoidance") +
"\n".join(line for line in patch.splitlines() if not line.strip().startswith("[Harmony")) + """
class Test {
    static Pawn p = new();
    static void Hit(bool expected, bool remains, float amount=8, bool shield=false,
                    DamageDef def=null, Action between=null) {
        var d=new DamageInfo {Amount=amount,Def=def??new()};
        bool absorbed=shield;
        Patch_EventCounter_PreApplyDamage.Prefix(p,ref d,out var state);
        between?.Invoke();
        Patch_EventCounter_PreApplyDamage.Postfix(p,ref d,ref absorbed,state);
        if (absorbed!=(shield||expected) || !(expected?0f:amount).Equals(d.Amount)
            || (p.current!=null)!=remains) throw new Exception("unexpected damage or charge");
    }
    static void Main() {
        EventCounterPatches.grant=true;
        Hit(false,true);
        Hit(false,true,shield:true);
        foreach(float n in new[]{0f,-1f,float.NaN,float.PositiveInfinity}) Hit(false,true,n);
        Hit(false,true,def:DamageDefOf.SurgicalCut);
        Hit(false,true,def:new(){external=false});
        Hit(false,true,def:new(){harmsHealth=false});
        TraitSilence.silent=true;
        Hit(false,true);
        TraitSilence.silent=false;
        Hit(true,false,2);
        Hit(false,false);
        Hit(false,true,between:p.Grant);
        EventCounterPatches.grant=true;
        Hit(true,true);
        Hit(true,false);
        p.Grant();
        Hit(false,false,between:()=>Hit(true,false));
        Hit(false,false);
        Console.WriteLine("PASS grant, shields, exclusions, silence, one-use, refresh, nested hit");
    }
}
""")
