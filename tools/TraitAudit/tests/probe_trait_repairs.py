"""在临时目录编译真实方法。替身仅模拟对象归属、Scribe 键、技能边界与护盾输入，不启动游戏。"""
from pathlib import Path
import sys
import subprocess
import json
import tempfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from source_paths import read_source



def read(pattern):
    return read_source(pattern)


def section(text, first, after):
    begin = text.index(first)
    return text[begin:text.index(after, begin)]


def method(text, signature):
    start = text.index(signature)
    pos = text.index("{", start)
    depth = 1
    while depth:
        pos += 1
        depth += (text[pos] == "{") - (text[pos] == "}")
    return text[start:pos + 1]


slot = read("Apparel_NeuralInterfaceSlot_*.cs")
copier = read("Item_TraitCopier_*.cs")
generator = read("Building_ResonanceFieldGenerator_*.cs")
unique = read("TraitUniqueExtension_*.cs").split("namespace QING_Traits;")[1]
gun = read("Item_MolecularReassemblyGun_*.cs")
editor = read("Patch_角色编辑器.cs")
internal_names = list(json.loads((Path(__file__).resolve().parents[1] / "RegistryExemptions.json").read_text(encoding="utf8")))
availability = read("TraitAvailability_*.cs").split("namespace QING_Traits;")[1]
settings = read("ModSettings_Application_*.cs")
growth = read("GrowthMomentTraitFilter_*.cs")
reward = read("TraitRewardExecutor_扩展奖励_特性与护盾.cs")
replace = read("TraitRewardExecutor_特性替换.cs")
reward_api = read("TraitRewardExecutor_通用奖励执行器.cs")
reward_defs = read("TraitRewardDefs_通用奖励定义.cs")
counter_props = read("HediffCompProperties_EventCounter_*.cs")
counter_impl = read("HediffComp_EventCounter_*.cs")
pools = read("TraitPoolRegistry_*.cs")
transfer = read("TraitTransfer_*.cs").split("namespace QING_Traits;")[1]
assert "ResetAllSkillsAndHediffs" not in editor and "typeof(List<Trait>)" not in editor
assert "RemoveHediff(" not in editor and "storedSkillGains" not in gun

stubs = """
using System.Runtime.CompilerServices;
enum Passion {None, Minor, Major}
class SkillDef {}
class SkillRecord {
    public int levelInt, aptitude;
    public int Level {get => Math.Clamp(levelInt + aptitude, 0, 20); set => levelInt = Math.Clamp(value, 0, 20);}
    public Passion passion;
}
class Skills {
    Dictionary<SkillDef, SkillRecord> skills = [];
    public SkillRecord GetSkill(SkillDef key) {
        if (!skills.ContainsKey(key)) skills[key] = new();
        return skills[key];
    }
}
public class DefModExtension {}
class Game {}
static class Current {public static Game Game = new();}
class TraitDef {
    public bool unique;
    public bool HasModExtension<T>() => unique && typeof(T)==typeof(TraitUniqueExtension);
    public string defName;
    public float commonality = 1;
    public float GetGenderSpecificCommonality(Gender gender) => commonality;
    public List<TraitDegreeData> degreeDatas = [new()];
    public List<SkillDef> forcedPassions = [];
    public List<TraitDef> conflicts = [];
    public bool ConflictsWith(TraitDef other) => conflicts.Contains(other) || other.conflicts.Contains(this);
}
record Gain(SkillDef skill, int amount);
class TraitDegreeData {public float commonality = 1; public int degree; public List<Gain> skillGains = [];}
class Gene {public Pawn pawn;}
class Trait(TraitDef definition, int degree = 0, bool forced = false) {
    public TraitDef def = definition;
    public int Degree = degree;
    public Pawn pawn;
    public bool Suppressed;
    public Gene sourceGene, suppressedByGene;
    public bool ScenForced = forced;
    public bool suppressedByTrait;
    public TraitDegreeData CurrentData => def.degreeDatas.Single(t => t.degree == Degree);
}
class Pawn {
    public bool Dead;
    public object Position, Map;
    public string LabelShort => "test";
    static int next;
    public int thingIDNumber = ++next;
    public Story story;
    public Skills skills = new();
    public Health health = new();
    public Pawn() => story = new(this);
}
class Story(Pawn pawn) {public Traits traits = new(pawn); public TraitDef Childhood, Adulthood;}
static class GainPolicy {public static bool ForcedBy(TraitDef def, Trait t) => def == t.def;}
class Traits(Pawn pawn) {
    public bool reject;
    public List<Trait> allTraits = [];
    public Trait GetTrait(TraitDef def) => allTraits.Find(t => t.def==def);
    public bool HasTrait(TraitDef def) => allTraits.Any(t => t.def == def);
    public void GainTrait(Trait t) {
        if (reject || HasTrait(t.def)) return;
        allTraits.Add(t);
        t.pawn = pawn;
    }
    public Trait rejectRemoval;
    public void RemoveTrait(Trait t) { if (rejectRemoval != t) allTraits.Remove(t); }
}
class Health {
    public Health hediffSet => this;
    public List<object> hediffs = [new()];
    public void RemoveHediff(object value) {
        if (!hediffs.Remove(value)) throw new Exception("duplicate removal");
    }
}
static class DefDatabase<T> {
    public static Dictionary<string,T> db = [];
    public static IEnumerable<T> AllDefs => db.Values;
    public static List<T> AllDefsListForReading => db.Values.ToList();
    public static T GetNamedSilentFail(string key) => db.GetValueOrDefault(key);
}
class LogUtil {public static void Message(string s) => throw new Exception(s); public static void Warning(string s) {} public static void Error(string s) {}}
class GameComponent_HediffExtension {public static IDisposable BeginFullCheckBatch() => null;}
class TraitAbilityUtility {
    public static int adds, removes;
    public static void OnTraitAdded(Pawn p, Trait t) => adds++;
    public static void OnTraitRemoved(Pawn p, Trait t) => removes++;
}
class TraitHediffUtility {
    public static void OnTraitAdded(Pawn p, Trait t) {}
    public static void OnTraitRemoved(Pawn p, Trait t) {}
}
class BodyPartHealthFactorCache {public static void SetFactor(Pawn p) {}}
class Qing_MessagePatcher {public static void OnTraitAdded(Pawn p, Trait t) {}}
class TraitNeedSync_特性需求同步 {public static void Sync(Pawn p, string s, bool rebuildNeedCache) {}}
interface IExposable {void ExposeData();}
enum LoadSaveMode {Inactive, LoadingVars, PostLoadInit, Saving}
enum LookMode {Deep, Def, Value}
class Scribe {
    public static LoadSaveMode mode;
    public static Dictionary<string,object> bag = [];
    public static void Look<T>(ref T v, string key) {
        if(mode == LoadSaveMode.Saving) bag[key] = v;
        if(mode == LoadSaveMode.LoadingVars) v = bag.TryGetValue(key, out var value) ? (T)value : default;
    }
}
class Scribe_Collections {
    public static void Look<T>(ref List<T> v, string k, LookMode m) => Scribe.Look(ref v,k);
    public static void Look<K,V>(ref Dictionary<K,V> v, string k, LookMode a, LookMode b,
        ref List<K> keys, ref List<V> vals) => Scribe.Look(ref v,k);
}
class Scribe_Values {
    public static void Look<T>(ref T v, string k, T fallback = default) {
        if (Scribe.mode == LoadSaveMode.LoadingVars && !Scribe.bag.ContainsKey(k)) v = fallback;
        else Scribe.Look(ref v,k);
    }
}
class Scribe_Defs {public static void Look<T>(ref T v, string k) => Scribe.Look(ref v,k);}
class Scribe_Deep {public static void Look<T>(ref T v, string k) => Scribe.Look(ref v,k);}
class Base {
    public virtual void ExposeData() {}
    public virtual void PostExposeData() {}
}
"""

# 使用有意放宽的池、正权重和关闭的阅历过滤，确保真实方法能独立拦截内部项。
policy = """
#nullable enable annotations
""" + availability + unique + """
#nullable restore
enum Gender {None}
static class HarmonyLib {
    public static class AccessTools {
        public static System.Reflection.FieldInfo Field(Type type, string name) => type.GetField(name);
    }
}
class TraitPool {
    public static class TraitPoolRegistry {public static void InvalidateCache() {}}
}
class TestSettings {
    int DisplayRevision;
    void EnsureInitialized() {}
    int CountActiveTraits() => 100;
    public Dictionary<string,float> TraitCommonalities = [];
    Dictionary<TraitDegreeData,float> originalCommonalities = [];
    Dictionary<TraitDef,float> originalDefCommonalities = [];
""" + method(settings, "public void ApplySettings(") + method(settings, "public float GetCommonality(") + method(
    settings, "internal float GetCommonalityForKey(") + method(settings, "public bool SetCommonality(") + """
}
""" + section(replace, "internal enum TraitReplaceResult", "internal static partial class") + """
enum TraitRewardTarget { None, Self, AllParticipants }
enum TraitRewardType { TraitReplace, SkillBoost }
enum CounterType {Kill, Damage}
class HediffComp_TraitSource { public bool HasActiveSource() => true; }
class CounterParent {
    public string Label => "counter";
    public T TryGetComp<T>() where T:class => null;
}
class CounterProbe(Pawn Pawn, HediffCompProperties_QING_EventCounter Props) {
    public CounterParent parent = new();
    public int remainingCount = 30;
    bool settling;
    string GetCounterLabel() => "kill";
""" + counter_impl[counter_impl.index("public void OnEventTriggered("):counter_impl.index("internal void AdvanceCounter(")] + method(counter_impl,"internal void AdvanceCounter(") + method(
    counter_impl,"private void TriggerEffects(").replace("QING_TraitRewardExecutor.", "Policy.") + """
}
class HediffCompProperties_QING_EventCounter {
    public bool showMessage = true, removeOnTrigger = true;
    public int maxCount = 30;
    public string countMessageKey = "count", removedMessageKey = "success";
    public CounterType counterType;
    public List<TraitRewardConfig> rewards = [];
""" + method(counter_props, "internal bool TryGetReplacement(") + """
}
class TraitRewardConfig {
    public TraitDef sourceTraitDef;
    public int sourceTraitDegree;
    public TraitRewardTarget target = TraitRewardTarget.Self;
    public TraitRewardType rewardType;
    public bool IsValid => rewardType switch {
""" + section(reward_defs, "TraitRewardType.TraitReplace =>", "// TraitRandom：") + """
        _ => true
    };
    public TraitDef traitDef;
    public int traitDegree;
    public bool traitRandomFromAll, traitRandomExcludeBlankTraits;
    public List<string> traitRandomExcludeDefNames;
    public List<TraitDef> traitRandomPool;
}
static class Policy {
    public static int extras;
    static void ExecuteRewardListSimple(List<TraitRewardConfig> rewards, Pawn pawn) {
        if (rewards.Any(r => r.rewardType == TraitRewardType.TraitReplace)) throw new Exception("replacement replay");
        extras += rewards.Count;
    }
""" + method(replace, "internal static TraitReplaceResult TryReplaceTrait(") + method(
    reward_api, "internal static bool TryExecuteCounterRewards(") + """
    public static bool Enabled;
    static bool IsExperienceTrait(TraitDef def) => def.defName == "QING_EXP";
""" + section(growth, "internal static bool ShouldExclude(", "        /// <summary>") + """
    public static List<TraitDef> Pick(TraitRewardConfig config) => BuildTraitRandomCandidates(config, new Pawn());
""" + method(reward, "private static List<TraitDef> BuildTraitRandomCandidates(") + """
    static class TraitUtility { public static void ApplySkillGainFromTrait(Pawn pawn, Trait trait) {} }
    static void ApplyForcedPassions(Pawn pawn, Trait trait) {}
    public static void Give(Pawn pawn, TraitDef def) => ExecuteTraitGiveReward(new() {traitDef=def}, [pawn]);
""" + method(reward, "private static void ExecuteTraitGiveReward(") + """
    class QING_PoolDef {}
    static readonly Dictionary<string,QING_PoolDef> poolDefs = new() {["All"] = new()};
    static bool MatchesPool(QING_PoolDef pool, TraitDef def, TraitDegreeData data) => true;
    static List<string> resolveStack = [];
    static bool warnedCycle, warnedDepth;
    const int MaxRefDepth = 5;
    const string TagPoolPrefix = "Tag:";
    static string GetTagNameFromPoolKey(string key) => key[4..];
    static List<string> GetTagsFor(TraitDef def) => ["Any"];
    static void EnsureIndex() {}
    static class Log {public static void Warning(string s) {}}
""" + method(pools, "public static bool PoolContains(") + """
}
"""

# 仅提取腰带状态与授予、撤销逻辑。以成员声明划界，避免图标注释改名或引入 UI 依赖。
slot_fields = section(slot, "public TraitDef traitDef;", "private static readonly Texture2D CopyIcon")
slot_methods = section(slot, "public void ApplyTraitToWearer(", "public void RemoveTraitFromWearer(")
slot_methods += method(slot, "public void RemoveTraitFromWearer(")

broadcast_methods = "\n".join(method(generator, "private void " + name + "(") for name in (
    "RetireUniqueBroadcast", "CacheTraitDataFromSlot", "StopBroadcasting",
    "ClearActiveTraitData", "RemoveTraitFromAllColonists", "TryRemoveTraitFromPawn"))
actual = policy + transfer + """
class Copier : Base {
""" + section(copier, "public TraitDef traitDef;", "public override string TransformLabel") + method(copier, "public override void PostExposeData") + """
}
class Generator {
""" + section(generator, "private bool isBroadcasting", "public bool HasSlot") + """
    Apparel_NeuralInterfaceSlot slot;
    Apparel_NeuralInterfaceSlot GetSlot() => slot;
    public void Restore(Apparel_NeuralInterfaceSlot saved, Pawn target, Pawn geneHolder) {
        slot=saved; affectedPawns.Add(target); affectedPawns.Add(geneHolder);
        isBroadcasting=true;
        UniqueCopyMigration.Schedule(RetireUniqueBroadcast, true);
    }
    public bool Stopped => !isBroadcasting && activeTraitDef==null && affectedPawns.Count==0;
""" + broadcast_methods + """
}
class Apparel_NeuralInterfaceSlot : Slot {}
class Slot : Base {
    public Pawn Wearer;
    public bool IsEnhancedTechUnlocked = true;
    public bool IsEmpty => traitDef == null;
""" + slot_fields + """
    private bool IsCooldownReady => true;
""" + method(slot, "public override void ExposeData") + slot_methods + """
    public void Legacy() {traitWasAddedByThisSlot = true;}
}
class Gun : Base {
""" + section(gun, "private sealed class Template", "// ===================== 使用入口") + section(
    gun, "public void StoreTraits", "// ===================== 基因特性判定") + """
    private static bool IsGeneTrait(Pawn pawn, Trait trait) => false;
}
enum DestroyMode {Vanish}
enum MessageTypeDefOf {RejectInput, NeutralEvent, PositiveEvent}
static class Messages {
    public static string last;
    public static object Named(this object value, string name) => value;
    public static bool NullOrEmpty(this string value) => string.IsNullOrEmpty(value);
    public static void Message(string s, Pawn pawn, MessageTypeDefOf status) => last = s;
    public static void Message(string s, MessageTypeDefOf status, bool historical = true) => last = s;
    public static string Translate(this string s,params object[] args) => s;
}
class Item {
    public bool destroyed;
    public void Destroy(DestroyMode mode) => destroyed = true;
    public void Finish(Gun gun, Pawn targetPawn) {
        var user = new Pawn();
        var parent = this;
""" + section(gun, "int count = gun.InjectAll(", "/// <summary>先保留完整模板") + """
}
class Editor {
""" + section(editor, "private sealed class Edit", "private static readonly PropertyInfo") + section(
    editor, "private static readonly ConditionalWeakTable", "static CharacterEditorPatch()") + section(
    editor, "private static void EndRandom", "private static void Sync") + method(editor, "private static void Sync") + """
    public static void Roll(Pawn p, params Trait[] traits) {
        var edit = randomEdit = new Edit(p);
        p.story.traits.allTraits.Clear();
        foreach (var t in traits) {
            bool change = true;
            BeforeAdd(p, true, ref change, out var inner);
            if (change || inner != null) throw new Exception("nested add");
            p.story.traits.GainTrait(t);
            AfterEdit(inner);
        }
        EndRandom(edit);
        if (randomEdit != null) throw new Exception("random scope");
    }
    public static void Manual(Pawn p, Trait t) {
        bool change = false;
        BeforeAdd(p, false, ref change, out var edit);
        p.story.traits.GainTrait(t);
        AfterEdit(edit);
        BeforeRemove(p, out edit);
        p.story.traits.RemoveTrait(t);
        AfterEdit(edit);
    }
}
"""

tests = """
class Tests {
    static int checks;
    static void Check(bool yes, string key) {
        if(!yes) throw new Exception(key);
        checks++;
    }
    static void Load(Action read) {
        Scribe.mode = LoadSaveMode.LoadingVars; read();
        Scribe.mode = LoadSaveMode.PostLoadInit; read();
        Scribe.mode = LoadSaveMode.Inactive;
    }
    static SkillDef skill = new();
    static TraitDef Make(string name, int amount) {
        var d = new TraitDef {defName = name, forcedPassions = [skill]};
        d.degreeDatas[0].skillGains.Add(new(skill, amount));
        return DefDatabase<TraitDef>.db[name] = d;
    }
    static Slot Belt(TraitDef d, int amount, Pawn pawn) => new() {
        traitDef = d, Wearer = pawn, storedSkillGains = new() {{skill,amount}}, storedForcedPassions = [skill]
    };
    // 同一特性在旧档写入时可复制，加载时新增唯一标记。
    static void CheckUniqueCopy() {
        var unique = Make("Unique",6);
        var holder = new Pawn();
        var old = Belt(unique,6,holder);
        old.ApplyTraitToWearer();
        Scribe.mode = LoadSaveMode.Saving; old.ExposeData();
        unique.unique = true;
        var loaded = new Slot { Wearer = holder };
        Load(loaded.ExposeData);
        Check(!TraitCopyPolicy.CanCopy(unique) && TraitCopyPolicy.CanCopy(Make("Normal", 0)), "copy policy");
        Check(holder.story.traits.HasTrait(unique), "removed during deserialization");
        UniqueCopyMigration.Run();
        Check(loaded.IsEmpty && !holder.story.traits.HasTrait(unique) &&
              holder.skills.GetSkill(skill).levelInt==0, "revoke recorded grant");
        var native = new Pawn();
        native.story.traits.GainTrait(new(unique));
        var preowned = Belt(unique,6,native);
        Scribe.mode = LoadSaveMode.Saving; preowned.ExposeData();
        var preserved = new Slot {Wearer=native, IsEnhancedTechUnlocked=false};
        Load(preserved.ExposeData);
        UniqueCopyMigration.Run();
        Check(preserved.IsEmpty && native.story.traits.HasTrait(unique), "keep original unique trait");
        Belt(unique,6,holder).ApplyTraitToWearer();
        Check(!holder.story.traits.HasTrait(unique), "blocked slot reapplied");
        var copier = new Copier {traitDef=unique,traitDegree=3,storedSkillGains=new() {{skill,6}},storedForcedPassions=[skill]};
        Scribe.mode=LoadSaveMode.Saving; copier.PostExposeData();
        var clean = new Copier();
        Load(clean.PostExposeData);
        Check(clean.traitDef==null && clean.traitDegree==0 && clean.storedSkillGains.Count==0 &&
              clean.storedForcedPassions.Count==0, "clear legacy copier");
        var receiver = new Pawn();
        receiver.story.traits.GainTrait(new(unique));
        var geneHolder = new Pawn();
        geneHolder.story.traits.GainTrait(new(unique) {sourceGene=new Gene()});
        var generator = new Generator();
        var saved = new Apparel_NeuralInterfaceSlot {traitDef=unique};
        Scribe.mode=LoadSaveMode.Saving; saved.ExposeData();
        Load(saved.ExposeData);
        generator.Restore(saved,receiver,geneHolder);
        UniqueCopyMigration.Run();
        Check(generator.Stopped && saved.IsEmpty && !receiver.story.traits.HasTrait(unique) &&
              geneHolder.story.traits.HasTrait(unique) && native.story.traits.HasTrait(unique), "old broadcast");
        var order = new List<int>();
        UniqueCopyMigration.Schedule(() => order.Add(2));
        UniqueCopyMigration.Schedule(() => order.Add(1), true);
        UniqueCopyMigration.Run(); UniqueCopyMigration.Run();
        Check(order.SequenceEqual(new[]{1,2}), "migration ordering or repeat");
        Console.WriteLine("Unique: copy veto, legacy copier, slot, broadcast, native and gene ownership, migration order");
    }
    static void Main() {
        var d = Make("A",6);
        var b = Make("B",2);
        var p = new Pawn();
        var sk = p.skills.GetSkill(skill);
        sk.levelInt = 19; sk.passion = Passion.Major;
        var implant = p.health.hediffs[0];
        for (int i=0;i<10;i++) Editor.Roll(p, new Trait(d));
        Check(TraitAbilityUtility.adds == 1 && sk.levelInt == 20, "reroll once");
        Editor.Roll(p);
        Check(sk.levelInt == 19 && sk.passion == Passion.Major && p.health.hediffs.Single()==implant, "reroll");
        Check(TraitAbilityUtility.removes == 1, "removed once");
        Editor.Manual(p, new Trait(d));
        Check(sk.passion == Passion.Major && TraitAbilityUtility.adds == 2 && TraitAbilityUtility.removes == 2,"manual");
        Console.WriteLine($"01 editor: {checks} checks, 10 rolls");
        foreach (var start in new[]{0,2,10,19,20})
        foreach (var amount in new[]{-6,6})
        foreach (var mode in new[]{true,false})
        foreach (Passion passion in Enum.GetValues<Passion>()) {
            sk.levelInt = start; sk.aptitude = 3; sk.passion = passion;
            var belt = Belt(d,amount,p); belt.IsEnhancedTechUnlocked = mode;
            for (int repeat=0;repeat<20;repeat++) {
                belt.ApplyTraitToWearer();
                belt.ApplyTraitToWearer();
                Check(sk.levelInt == Math.Clamp(start + amount,0,20), "apply");
                Check(sk.passion == (passion==Passion.Major ? passion : passion+1), "passion");
                belt.RemoveTraitFromWearer(); belt.RemoveTraitFromWearer();
                Check(sk.levelInt == start && sk.passion == passion && !p.story.traits.HasTrait(d), "round trip");
            }
        }
        sk.levelInt = 10; sk.passion = Passion.Minor; sk.aptitude = 0;
        var slot = Belt(d,6,p);
        slot.ApplyTraitToWearer(); sk.levelInt++;
        Scribe.mode = LoadSaveMode.Saving; slot.ExposeData();
        var restored = new Slot {Wearer=p}; Load(restored.ExposeData);
        restored.RemoveTraitFromWearer(new Pawn());
        Check(sk.levelInt == 17,"owner");
        restored.RemoveTraitFromWearer();
        Check(sk.levelInt == 11 && sk.passion == Passion.Minor, "learn + reload");
        p.story.traits.GainTrait(new(d));
        slot = Belt(d,6,p); slot.ApplyTraitToWearer(); slot.RemoveTraitFromWearer();
        Check(p.story.traits.HasTrait(d) && sk.levelInt == 11,"preowned");
        slot.Legacy(); slot.RemoveTraitFromWearer();
        Check(!p.story.traits.HasTrait(d) && sk.levelInt == 11 && sk.passion == Passion.Minor,"legacy");
        p.story.traits.reject = true; slot.ApplyTraitToWearer();
        Check(sk.levelInt==11 && sk.passion==Passion.Minor,"veto");
        p.story.traits.reject = false;
        Console.WriteLine("05 slot: 60 combinations x 20 cycles, learned level, simulated load, ownership, veto");
        CheckUniqueCopy();
        var gun = new Gun();
        gun.StoreTraits([new(d)]);
        var receiver = new Pawn();
        var level = receiver.skills.GetSkill(skill);
        receiver.story.traits.GainTrait(new(d));
        Check(gun.InjectAll(receiver)==0 && gun.StoredCount==1 && level.levelInt==0 && level.passion==Passion.None,"duplicate");
        var other = new Pawn();
        other.story.traits.reject = true;
        Check(gun.InjectAll(other)==0 && gun.IsLoaded && other.skills.GetSkill(skill).levelInt==0,"veto");
        other.story.traits.reject = false;
        Check(gun.InjectAll(other)==1 && !gun.IsLoaded && other.skills.GetSkill(skill).levelInt==6,"success");
        gun.StoreTraits([new(d),new(b)]);
        d.conflicts.Add(b);
        Check(gun.InjectAll(receiver)==0 && gun.StoredCount==2 && level.levelInt==0,"reverse conflict");
        d.conflicts.Clear();
        Check(gun.InjectAll(receiver)==1 && gun.StoredCount==1 && level.levelInt==2 && level.passion==Passion.Minor,"partial");
        Check(gun.InjectAll(receiver)==0 && level.levelInt==2,"no repeat");
        Check(gun.InjectAll(new Pawn())==1 && !gun.IsLoaded,"remainder");
        Scribe.bag = new() {{"storedTraitDefs",new List<string>{"missing","B"}},{"storedTraitDegrees",new List<int>{0,0}}};
        Load(gun.PostExposeData);
        Check(gun.InjectAll(new Pawn())==1 && gun.StoredCount==1,"missing def");
        Scribe.mode=LoadSaveMode.Saving; gun.PostExposeData();
        var recovered = new Gun(); Load(recovered.PostExposeData); Make("missing",1);
        Check(recovered.InjectAll(new Pawn())==1 && !recovered.IsLoaded,"restore def");
        var hacker = Make("QING_HK", 4);
        var gunItem = new Item();
        var holder = new Pawn();
        holder.story.traits.GainTrait(new(hacker));
        holder.skills.GetSkill(skill).levelInt = 5;
        gun.StoreTraits([new(hacker)]);
        gunItem.Finish(gun,holder);
        Check(!gunItem.destroyed && holder.skills.GetSkill(skill).levelInt == 5 &&
            Messages.last == "QING_MolecularGun_NoInjection","zero retains item");
        gun.StoreTraits([new(hacker),new(b)]);
        gunItem.Finish(gun,holder);
        Check(!gunItem.destroyed && holder.skills.GetSkill(skill).levelInt == 7 &&
            Messages.last == "QING_MolecularGun_Partial","partial retains item");
        gunItem.Finish(gun,new Pawn());
        Check(gunItem.destroyed && !gun.IsLoaded && Messages.last == "QING_MolecularGun_InjectSuccess","destroy after last");
        var belt2 = Belt(hacker,4,p);
        sk.levelInt = 19; sk.passion = Passion.Major;
        belt2.ApplyTraitToWearer(); belt2.RemoveTraitFromWearer();
        Check(sk.levelInt == 19 && sk.passion == Passion.Major,"hacker upper bound");
        belt2.Wearer = holder;
        belt2.ApplyTraitToWearer(); belt2.RemoveTraitFromWearer();
        Check(holder.story.traits.HasTrait(hacker) && holder.skills.GetSkill(skill).levelInt==7,"switch owner");
        Console.WriteLine("06 gun: duplicate, veto, success, partial, conflict, retry, legacy, missing def, item and messages");
        EXTRA_TESTS
        {
            var pawn = new Pawn();
            var traits = pawn.story.traits;
            var old = new Trait(Make("QING_WXSS", 0));
            var blank = Make("QING_KB_SR", 0);
            var reward = new TraitRewardConfig {sourceTraitDef=old.def, traitDef=blank};
            var counter = new HediffCompProperties_QING_EventCounter {
                rewards=[new() {rewardType=TraitRewardType.SkillBoost}, reward]};
            bool Run() => Policy.TryExecuteCounterRewards(counter, pawn);
            Check(!Run(), "missing source");
            traits.GainTrait(old);
            old.sourceGene = new();
            Check(!Run() && traits.HasTrait(old.def), "protect source gene");
            old.sourceGene = null;
            old.Suppressed = true;
            Check(!Run(), "suppressed");
            old.Suppressed = false;
            pawn.story.Childhood = old.def;
            Check(!Run(), "backstory");
            pawn.story.Childhood = null;
            reward.traitDegree = 9;
            Check(!Run(), "missing degree");
            reward.traitDegree = 0;
            counter.rewards.Add(reward);
            Check(!Run(), "multiple replacements");
            counter.rewards.RemoveAt(2);
            reward.target = TraitRewardTarget.AllParticipants;
            Check(!Run(), "multi target counter");
            reward.target = TraitRewardTarget.Self;
            var existing = new Trait(blank);
            traits.GainTrait(existing);
            Check(!Run() && traits.HasTrait(old.def), "already held");
            traits.RemoveTrait(existing);
            blank.conflicts.Add(old.def);
            Check(!Run(), "conflict");
            blank.conflicts.Clear();
            traits.reject = true;
            Check(!Run() && traits.HasTrait(old.def), "gain veto");
            traits.reject = false;
            traits.rejectRemoval = old;
            Check(!Run() && traits.allTraits.Single() == old && Policy.extras == 0, "remove veto compensation");
            traits.rejectRemoval = null;
            var quantity = new CounterProbe(pawn,counter);
            quantity.AdvanceCounter(1, 0);
            quantity.AdvanceCounter(1, 21);
            Check(quantity.remainingCount == 9, "result counter applies units once");
            var progress = new CounterProbe(pawn,counter);
            pawn.health.hediffs.Add(progress.parent);
            for (int i=0; i<29; i++) progress.OnEventTriggered(1);
            Check(progress.remainingCount == 1 && traits.HasTrait(old.def), "29 kills");
            traits.reject = true;
            progress.OnEventTriggered(1);
            Check(progress.remainingCount == 0 && pawn.health.hediffs.Contains(progress.parent) &&
                  Messages.last != "success" && Policy.extras == 0, "retain pending counter");
            traits.reject = false;
            progress.OnEventTriggered(1);
            Check(!pawn.health.hediffs.Contains(progress.parent) && Messages.last == "success" &&
                  traits.allTraits.Single().def == blank && Policy.extras == 1, "retry commits once");
            Check(!Run() && Policy.extras == 1, "no replay");
            reward.sourceTraitDef = blank;
            reward.traitDef = Make("QING_KB_UR", 0);
            Check(!Run(), "no other internal target");
            reward.traitDef = old.def;
            Check(Run() && traits.allTraits.Single().def == old.def, "ordinary target");
            Console.WriteLine("TraitReplace: protection, conflicts, veto, compensation, retry and extras");
        }
        var shooter = new Pawn();
        var normal = new Pawn();
        var shooterDef = Make("QING_WXSS", 0);
        shooter.story.traits.GainTrait(new(shooterDef));
        int before = checks;
        var cfg = new TestSettings();
        var legacy = new Pawn();
        var recipient = new Pawn();
        string[] names = INTERNAL_NAMES;
        var blocked = names.Select(name => Make(name, 0)).ToList();
        var near = Make("QING_KB_NEW", 0);
        foreach (var def in blocked.Append(near)) cfg.TraitCommonalities[def.defName + "_0"] = 9;
        cfg.ApplySettings();
        foreach (var def in blocked) {
            var data = def.degreeDatas[0];
            legacy.story.traits.GainTrait(new(def));
            Policy.Give(normal, def);
            Policy.Give(shooter, def);
            Policy.Give(shooter, def);
            Check(!normal.story.traits.HasTrait(def), "no ordinary grant");
            Check(shooter.story.traits.allTraits.Count(t => t.def == def) == (def.defName == "QING_KB_SR" ? 1 : 0),
                  "only Flawless Shooter receives one epic blank");
            Check(def.commonality == 0 && cfg.GetCommonality(def, data) == 0, "saved weight");
            Check(!cfg.SetCommonality(def, data, 4), "set forbidden weight");
            Check(!Policy.PoolContains("Tag:Any", def, data) && !Policy.PoolContains("All", def, data), "pool");
            Check(Policy.ShouldExclude(def), "growth with experience setting off");
            Check(!Gun.CanExtract(legacy, new Trait(def)), "old trait extraction");
            Check(TraitTransfer.TryGain(recipient, def, 0) == null, "old trait transfer");
        }
        Batch2.Inherit(recipient, legacy, null, false, 7);
        Check(legacy.story.traits.allTraits.Count == 7 && recipient.story.traits.allTraits.Count == 0, "legacy retained");
        Check(Policy.Pick(new() {traitRandomFromAll = true}).All(t => !blocked.Contains(t)), "full database");
        Check(Policy.Pick(new() {traitRandomPool = [.. blocked, near]}).SequenceEqual([near]), "explicit whitelist");
        Check(near.commonality == 9 && cfg.SetCommonality(near, near.degreeDatas[0], 2) && near.commonality == 2, "near match");
        Check(!Policy.ShouldExclude(near) && Policy.PoolContains("All", near, near.degreeDatas[0]), "regular pool");
        var experience = Make("QING_EXP",0);
        Check(!Policy.ShouldExclude(experience), "experience disabled");
        Policy.Enabled = true;
        Check(Policy.ShouldExclude(experience) && !Policy.ShouldExclude(near), "experience enabled");
        Console.WriteLine($"Internal traits: {checks - before} checks, saved weights, pools, rewards, growth and transfer");
        Console.WriteLine($"PASS {checks} assertions");
    }
}
"""

inheritance = read("Patch_特性遗传.cs")
shield = read("HediffComp_Shield_护盾系统.cs")
extra = """
class MPSafeRandom {
    public static float Value(Pawn p,string key,int index) => 0.1f;
    public static int Range(int min,int max,Pawn p,string key,int index) => min;
}
class TargetInfo { public TargetInfo(object pos,object map) {} }
class Sound { public void PlayOneShot(TargetInfo t) {} }
class Settings {public bool useCrystalShader; public float damageAbsorbFactor = 1; public Sound absorbSound, breakSound;}
class GenTicks {public static int TicksGame = 1;}
class EmergencyExpansionUtility {public static void OnModShieldBroken(Hediff_Shield shield) {}}
class Hediff_Shield(float energy) {
    public Settings Props = new();
    public bool IsShieldActive => currentEnergy > 0;
    public bool IsShieldInCooldown;
    public float Energy => currentEnergy;
    float currentEnergy = energy;
    int lastDamageTick, shieldBrokenTick;
    public int VisualHitTick = -1;
    public float VisualHitAngle;
    Pawn pawn = new();
    public int breaks, hits;
    void ShowAbsorbEffect() {}
    void ShowBreakEffect() {}
    void ConsumeHitResource() => hits++;
    void OnShieldBroken() => breaks++;
""" + method(shield, "public bool TryAbsorbDamage(") + """
}
struct DamageInfo {
    public float Angle;
    public float Amount;
    public void SetAmount(float value) => Amount = value;
}
class Batch2 {
""" + section(inheritance, "private static Dictionary<TraitDef, int> Candidates", "    }\n\n    /// <summary>") + method(
    inheritance, "internal static void Repair(") + method(shield, "public static void PreApplyDamagePrefix(") + method(
    shield, "public static void PreApplyDamagePostfix(") + """
    public static (float, bool) Hit(float amount, params Hediff_Shield[] shields) {
        var pawn = new Pawn();
        pawn.health.hediffs.AddRange(shields);
        DamageInfo info = new() { Amount = amount, Angle = 90 };
        PreApplyDamagePrefix(pawn, ref info, out bool full);
        bool absorbed = false;
        PreApplyDamagePostfix(full, ref info, ref absorbed);
        return (info.Amount, absorbed);
    }
}
"""
extra_tests = """
        var mom = new Pawn(); var dad = new Pawn();
        var shared = Make("Shared",0);
        var gene = Make("Gene",0); var hidden = Make("Hidden",0);
        mom.story.traits.GainTrait(new(shared));
        dad.story.traits.GainTrait(new(shared));
        mom.story.traits.GainTrait(new(gene) {sourceGene = new Gene {pawn = mom}});
        mom.story.traits.GainTrait(new(hidden) {Suppressed = true});
        dad.story.traits.GainTrait(new(b));
        var twin1 = new Pawn(); var twin2 = new Pawn();
        Batch2.Inherit(twin1,mom,dad,true,1);
        Batch2.Inherit(twin2,mom,dad,true,1);
        var group = new[]{mom,dad,twin1,twin2};
        Check(group.Select(x=>x.story.traits.allTraits.First(t=>t.def==shared)).Distinct().Count()==4,"unique twins");
        Check(group.All(x=>x.story.traits.allTraits.All(t=>t.pawn==x)), "owners");
        Check(twin1.story.traits.allTraits.Count==2 && twin1.story.traits.HasTrait(b), "shared free + father");
        twin1.story.traits.RemoveTrait(twin1.story.traits.allTraits[0]);
        Check(mom.story.traits.HasTrait(shared) && twin2.story.traits.HasTrait(shared),"independent removal");
        var baby = new Pawn(); Batch2.Inherit(baby,mom,null,true,5);
        Check(baby.story.traits.allTraits.Count==1 && baby.story.traits.HasTrait(shared),"ignore genes and suppressed");
        baby = new Pawn(); Batch2.Inherit(baby,null,null,true,2);
        Check(!baby.story.traits.allTraits.Any(),"no parents");
        b.conflicts.Add(shared);
        Batch2.Inherit(baby,mom,dad,true,1);
        Check(baby.story.traits.allTraits.Count==1 && !baby.story.traits.HasTrait(b),"conflict between new traits");
        b.conflicts.Clear();
        var ownedGene = new Gene {pawn=baby};
        var foreign = new Gene {pawn=mom};
        var legit = new Trait(d) {pawn=baby, sourceGene=ownedGene};
        var damaged = new List<Trait> {mom.story.traits.allTraits[0],new(gene){pawn=baby,sourceGene=foreign,suppressedByGene=foreign},legit};
        Batch2.Repair(baby,damaged);
        Check(damaged.All(t=>t.pawn==baby) && mom.story.traits.allTraits[0].pawn==mom,"repair ownership");
        Check(damaged[1].sourceGene==null && damaged[1].suppressedByGene==null && damaged[2]==legit && legit.sourceGene==ownedGene,"gene isolation");
        var once = damaged.ToArray(); Batch2.Repair(baby,damaged);
        Check(once.SequenceEqual(damaged),"idempotent");
        Console.WriteLine("02 inheritance: twins, parent selection, exclusion, ownership, recovery");
        Check(Batch2.Hit(100)==(100f,false), "no shield");
        Check(Batch2.Hit(100,new Hediff_Shield(30))==(70f,false),"one shield");
        Check(Batch2.Hit(100,new(30),new(20))==(50f,false),"two shields");
        Check(Batch2.Hit(100,new(60),new(40))==(0f,true),"full");
        Check(Batch2.Hit(100,new(60),new(15),new(5))==(20f,false),"three shields");
        var crystal = new Hediff_Shield(15) {Props = new(){damageAbsorbFactor = 2}};
        var potion = new Hediff_Shield(5) {Props = new(){damageAbsorbFactor = 4}};
        Check(Batch2.Hit(100,potion,crystal)==(50f,false) && potion.breaks==1 && crystal.breaks==1,"factors and break");
        Check(crystal.VisualHitTick==-1 && potion.VisualHitTick==-1,"plain shield skips visual");
        var visual = new Hediff_Shield(10) {Props = new(){useCrystalShader=true}};
        Check(Batch2.Hit(4,visual)==(0f,true) && visual.VisualHitTick==GenTicks.TicksGame && visual.VisualHitAngle==90 && visual.hits==1,"full visual");
        visual.VisualHitTick=-1;
        Check(Batch2.Hit(9,visual)==(3f,false) && visual.VisualHitTick==GenTicks.TicksGame && visual.hits==2,"partial visual");
        visual.VisualHitTick=-1;
        Check(Batch2.Hit(1,visual)==(1f,false) && visual.VisualHitTick==-1,"inactive visual");
        var intact = new Hediff_Shield(10);
        Check(Batch2.Hit(100,intact,new(120))==(0f,true) && intact.hits==0,"stop after full");
        foreach(float factor in new[]{0f,-1f,float.NaN,float.PositiveInfinity}) {
            var broken = new Hediff_Shield(5) {Props = new(){damageAbsorbFactor = factor}};
            Check(Batch2.Hit(100, broken)==(100f,false) && broken.hits==0,"invalid factor");
        }
        for(int x=1;x<=100;x+=3)
        for(int y=0;y<=60;y+=4)
        for(int z=0;z<=50;z+=5) {
            var first = new Hediff_Shield(y); var second = new Hediff_Shield(z);
            var (remaining,full)=Batch2.Hit(x,first,second);
            Check(remaining==Math.Max(0,x-y-z) && full==(remaining==0) &&
                remaining+y+z-first.Energy-second.Energy==x, "conservation");
        }
        Console.WriteLine("03 shields: 5,984 combinations, exact absorption, break counts, invalid factors");
"""

with tempfile.TemporaryDirectory(prefix="qing_trait_checks_") as tmp:
    folder = Path(tmp)
    project = folder / "Probe.csproj"
    project.write_text("""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <NoWarn>CS0649</NoWarn>
  </PropertyGroup>
</Project>""", encoding="utf8")
    (folder / "Program.cs").write_text(
        stubs + actual + extra + tests.replace("EXTRA_TESTS", extra_tests).replace("INTERNAL_NAMES", json.dumps(internal_names)), encoding="utf8")
    subprocess.run(["dotnet", "run", "--project", str(project), "-c", "Release"], check=True)
