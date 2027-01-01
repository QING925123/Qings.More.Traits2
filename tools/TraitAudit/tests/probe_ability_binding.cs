#:property PublishAot=false
// 独立进程用真实程序集检查单步边界，再装配 Harmony 做完整的技能存读档往返。
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Linq;

static string Source([CallerFilePath] string file = "") => file;
Directory.SetCurrentDirectory(Path.Combine(Path.GetDirectoryName(Source())!, "../../.."));
var game = Assembly.LoadFrom(Path.Combine(Directory.GetParent(Path.GetFullPath(args.Single()))!.FullName, "Assembly-CSharp.dll"));
var mod = Assembly.LoadFrom(Path.GetFullPath("source/bin/Release/QING_Traits.dll"));
var abilityType = game.GetType("RimWorld.Ability", true)!;
var custom = mod.GetType("QING_Traits.Verb_RecheckTraitAbility", true)!;
var vanilla = game.GetType("RimWorld.Verb_CastAbility", true)!;
var mode = game.GetType("Verse.Scribe", true)!.GetField("mode")!;
var patch = mod.GetType("QING_Traits.Patch_AbilityVerbBinding", true)!.GetMethod("Postfix")!;
var binding = vanilla.GetField("ability")!;
game.GetType("Verse.DeepProfiler", true)!.GetField("enabled")!.SetValue(null, false);
var saver = mode.DeclaringType!.GetField("saver")!.GetValue(null)!;
string? SavedReference(object verb)
{
    var path = Path.GetTempFileName();
    try
    {
        mode.SetValue(null, Enum.Parse(mode.FieldType, "Inactive"));
        saver.GetType().GetMethod("InitSaving")!.Invoke(saver, [path, "verb"]);
        verb.GetType().GetMethod("ExposeData")!.Invoke(verb, null);
        saver.GetType().GetMethod("FinalizeSaving")!.Invoke(saver, null);
        return XElement.Load(path).Element("ability")?.Value;
    }
    finally { File.Delete(path); }
}
void Set(object obj, string field, object? value) => obj.GetType().GetField(field)!.SetValue(obj, value);
void Check(bool ok, string message)
{
    if (!ok) throw new Exception(message);
}
void Run(object ability, string stage = "PostLoadInit")
{
    mode.SetValue(null, Enum.Parse(mode.FieldType, stage));
    patch.Invoke(null, [ability]);
}

foreach (var type in new[] { abilityType, mod.GetType("QING_Traits.QING_Ability", true)! })
{
    var ability = Activator.CreateInstance(type)!;
    var def = RuntimeHelpers.GetUninitializedObject(game.GetType("RimWorld.AbilityDef", true)!);
    var props = RuntimeHelpers.GetUninitializedObject(game.GetType("Verse.VerbProperties", true)!);
    Set(ability, "Id", 4437);
    Set(ability, "def", def);
    Set(def, "verbProperties", props);
    Set(props, "isPrimary", true);
    Set(props, "verbClass", vanilla);
    var tracker = type.GetProperty("VerbTracker")!.GetValue(ability)!;
    object Primary() => type.GetProperty("verb")!.GetValue(ability)!;
    var old = Primary();
    Run(ability);
    Check(binding.GetValue(old) == null, "不应接管原版施法器");
    binding.SetValue(old, ability);

    // 复用原版 InitVerbs / InitVerb 构造替换实例，检查旧实例的绑定不会转移。
    Set(props, "verbClass", custom);
    tracker.GetType().GetMethod("InitVerbsFromZero")!.Invoke(tracker, null);
    var verb = Primary();
    Check(verb.GetType() == custom && binding.GetValue(verb) == null, "未构造出升级后的空引用");
    Check(SavedReference(verb) == "null", "未复现原版写出空引用");
    var state = new Dictionary<string, object> {
        ["Id"] = 4437, ["lastCastTick"] = 234, ["inCooldown"] = true,
        ["cooldownDuration"] = 500, ["cooldownEndTick"] = 734, ["charges"] = 0, ["maxCharges"] = 3
    };
    FieldInfo Field(string name) => abilityType.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
    foreach (var (name, value) in state) Field(name).SetValue(ability, value);
    foreach (var stage in new[] { "LoadingVars", "ResolvingCrossRefs", "Saving" })
    {
        Run(ability, stage);
        Check(binding.GetValue(verb) == null, "修复时机错误");
    }
    Run(ability);
    Check(binding.GetValue(verb) == ability, "首次升级未修复");
    binding.SetValue(verb, null);
    Run(ability);
    Run(ability);
    Check(Primary() == verb && binding.GetValue(verb) == ability, "已存空引用或重复加载失败");
    Check(SavedReference(verb) == "Ability_4437", "修复后存档引用错误");
    foreach (var (name, value) in state) Check(value.Equals(Field(name).GetValue(ability)), name);
    var other = Activator.CreateInstance(type)!;
    binding.SetValue(verb, other);
    Run(ability);
    Check(binding.GetValue(verb) == other, "覆盖了已有绑定");
    binding.SetValue(verb, null);
    Set(tracker, "directOwner", other);
    Run(ability);
    Check(binding.GetValue(verb) == null, "错误接管其他技能的施法器");
}
mode.SetValue(null, Enum.Parse(mode.FieldType, "Inactive"));
var harmonyLib = Assembly.LoadFrom(Path.GetFullPath("参考文档/gamedll_1.7/0Harmony.dll"));
var harmony = Activator.CreateInstance(harmonyLib.GetType("HarmonyLib.Harmony", true)!, "qing.test.binding")!;
var auditor = mod.GetType("QING_Traits.PatchSystem.PatchOwnershipAuditor", true)!;
var entries = (IEnumerable)auditor.GetMethod("Audit")!.Invoke(null, null)!;
object? Prop(object obj, string name) => obj.GetType().GetProperty(name)!.GetValue(obj);
var entry = entries.Cast<object>().Single(e => Equals(Prop(e, "PatchType"), patch.DeclaringType));
Check(Prop(entry, "Owner")?.ToString() == "Content" && Prop(entry, "Status")?.ToString() == "Declared", "补丁归属异常");
var processor = harmony.GetType().GetMethod("CreateClassProcessor")!.Invoke(harmony, [patch.DeclaringType])!;
var patched = (IList)processor.GetType().GetMethod("Patch", Type.EmptyTypes)!.Invoke(processor, null)!;
Check(patched.Count == 1, "装配数量异常");
Console.WriteLine("Harmony 已发现并装配技能补丁");
// 无引擎窗口时把日志收集到当前进程，避免原版警告触发图形界面。错误仍使测试失败。
var log = game.GetType("Verse.Log", true)!;
var prefix = Activator.CreateInstance(harmonyLib.GetType("HarmonyLib.HarmonyMethod", true)!,
    [typeof(ProbeLog).GetMethod(nameof(ProbeLog.Capture))])!;
foreach (var level in new[] { "Warning", "Error" })
    harmony.GetType().GetMethod("Patch")!.Invoke(harmony, [log.GetMethod(level, [typeof(string)]), prefix, null, null, null]);
var header = game.GetType("Verse.ScribeMetaHeaderUtility", true)!;
header.GetField("modListChanged")!.SetValue(null, true);
var version = game.GetName().Version!;
header.GetField("loadedGameVersionMajor")!.SetValue(null, version.Major);
header.GetField("loadedGameVersionMinor")!.SetValue(null, version.Minor);
var cache = (IDictionary)game.GetType("Verse.GenTypes", true)!.GetField("typeCache", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
foreach (var t in new[] { vanilla, custom, abilityType, game.GetType("Verse.VerbTracker", true)!, mod.GetType("QING_Traits.QING_Ability", true)! })
    foreach (var name in new[] { t.FullName, t.Name })
        cache[Activator.CreateInstance(cache.GetType().GetGenericArguments()[0], name, null)!] = t;
var defType = game.GetType("RimWorld.AbilityDef", true)!;
var db = game.GetType("Verse.DefDatabase`1", true)!.MakeGenericType(defType);
var defs = (IDictionary)db.GetField("defsByName", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
var loader = mode.DeclaringType.GetField("loader")!.GetValue(null)!;
var deep = game.GetType("Verse.Scribe_Deep", true)!.GetMethods().Single(m => m.Name == "Look" && m.GetParameters().Length == 3).MakeGenericMethod(abilityType);
var xml = XElement.Load("MoreTraits/1.7/Defs/AbilityDefs/Abilities.xml");
var cases = xml.Elements().Where(x => (string?)x.Element("verbProperties")?.Element("verbClass") == custom.FullName).ToList();
Check(cases.Count > 0, "未找到受影响的技能");
var path = Path.GetTempFileName();
try
{
    foreach (var item in cases)
    {
        var name = item.Element("defName")!.Value;
        // AbilityDef 构造器会加载 UI 贴图。此处只构造存读档依赖的字段，省去渲染环境。
        var def = RuntimeHelpers.GetUninitializedObject(defType);
        Set(def, "comps", Activator.CreateInstance(defType.GetField("comps")!.FieldType));
        Set(def, "charges", 3);
        var props = RuntimeHelpers.GetUninitializedObject(game.GetType("Verse.VerbProperties", true)!);
        Set(props, "isPrimary", true);
        Set(props, "verbClass", custom);
        Set(def, "defName", name);
        Set(def, "verbProperties", props);
        defs[name] = def;
        var cls = item.Name.LocalName == "AbilityDef" ? "" : " Class=\"QING_Traits.QING_Ability\"";
        foreach (var legacy in new[] { true, false })
        {
            var verbName = legacy ? vanilla.Name : custom.FullName;
            var reference = legacy ? "Ability_4437" : "null";
            File.WriteAllText(path, $"""
                <save><skill{cls}><def>{name}</def><Id>4437</Id>
                <verbTracker><verbs><li Class="{verbName}"><loadID>Ability_4437_0</loadID><ability>{reference}</ability></li></verbs></verbTracker>
                <inCooldown>True</inCooldown><cooldownDuration>500</cooldownDuration><cooldownEndTick>734</cooldownEndTick>
                <maxCharges>3</maxCharges><charges>0</charges><lastCastTick>234</lastCastTick></skill></save>
                """);
            for (int pass = 0; pass < 2; pass++)
            {
                loader.GetType().GetMethod("InitLoading")!.Invoke(loader, [path]);
                object?[] values = [null, "skill", new object?[] { null }];
                deep.Invoke(null, values);
                loader.GetType().GetMethod("FinalizeLoading")!.Invoke(loader, null);
                var skill = values[0]!;
                var current = Prop(skill, "verb")!;
                Check(current.GetType() == custom && binding.GetValue(current) == skill, name + " 读档回绑失败");
                saver.GetType().GetMethod("InitSaving")!.Invoke(saver, [path, "save"]);
                deep.Invoke(null, values);
                saver.GetType().GetMethod("FinalizeSaving")!.Invoke(saver, null);
                var saved = XElement.Load(path).Element("skill")!;
                // 原版用 def.charges 作为两项的缺省值。满上限会省略节点，零余量必须显式保存。
                Check(saved.Descendants("ability").Single().Value == "Ability_4437" &&
                    (int?)saved.Element("lastCastTick") == 234 && (int?)saved.Element("cooldownEndTick") == 734 &&
                    (int?)saved.Element("cooldownDuration") == 500 && (bool?)saved.Element("inCooldown") == true &&
                    ((int?)saved.Element("maxCharges") ?? 3) == 3 && (int?)saved.Element("charges") == 0,
                    $"{name} 第 {pass + 1} 轮存档状态异常 {saved}");
            }
        }
    }
    Check(ProbeLog.Replacements == cases.Count, "原版重建次数异常");
}
finally { File.Delete(path); }
Console.WriteLine($"PASS {cases.Count} 个技能，Harmony 自动回绑、旧版及空引用两种档案、两轮 Scribe 存读、归属与冷却充能");

static class ProbeLog
{
    public static int Replacements;
    public static bool Capture(string __0, MethodBase __originalMethod)
    {
        if (__originalMethod.Name == "Warning" && __0.StartsWith("Replaced verb QING_Traits.Verb_RecheckTraitAbility/"))
            Replacements++;
        else throw new Exception(__0);
        return false;
    }
}
