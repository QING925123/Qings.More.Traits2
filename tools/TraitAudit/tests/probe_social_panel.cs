#:property PublishAot=false
// 独立进程验证已编译的布局和索引。这里只注入测试所需的 Def，最终补丁和翻译仍需游戏验证。
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Linq;

static string Source([CallerFilePath] string file = "") => file;
Directory.SetCurrentDirectory(Path.Combine(Path.GetDirectoryName(Source())!, "../../.."));
var game = Assembly.LoadFrom(Path.Combine(Directory.GetParent(Path.GetFullPath(args.Single()))!.FullName, "Assembly-CSharp.dll"));
var mod = Assembly.LoadFrom(Path.GetFullPath("source/bin/Release/QING_Traits.dll"));
const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;
Type Mod(string name) => mod.GetType("QING_Traits." + name, true)!;
static void Check(bool ok, string reason) { if (!ok) throw new Exception(reason); }
object Get(object o,string key) => o.GetType().GetProperty(key, flags)!.GetValue(o)!;
var fit = Mod("TraitPanelLayout").GetMethod("Fit",flags)!;
foreach (float space in new float[]{240, 380, 639, 640, 768, 1300})
foreach (var (main, social) in new[]{(true,false),(false,true),(true,true)})
{
    var layout = fit.Invoke(null,[space,main,social])!;
    Check((float)Get(layout,"Width") <= space, "窗口超出可用范围");
    Check((bool)Get(layout,"Tabs") == (main && social && space < 640), "页签临界值");
    Check(((float)Get(layout,"Main") > 0) == main && ((float)Get(layout,"Social") > 0) == social, "空栏");
}

var trait = game.GetType("RimWorld.TraitDef",true)!;
var thought = game.GetType("RimWorld.ThoughtDef",true)!;
var stage = game.GetType("RimWorld.ThoughtStage",true)!;
var db = game.GetType("Verse.DefDatabase" + (char)96 + "1",true)!.MakeGenericType(thought);
var defs = (IList)db.GetProperty("AllDefsListForReading",flags)!.GetValue(null)!;
object New(Type type) => Activator.CreateInstance(type)!;
void Set(object o,string field,object value) => o.GetType().GetField(field,flags)!.SetValue(o,value);
void Append(object o,string field,object value)
{
    var f = o.GetType().GetField(field,flags)!;
    var list = (IList)(f.GetValue(o) ?? New(f.FieldType));
    list.Add(value);
    f.SetValue(o,list);
}
var traits = new Dictionary<string,object>();
object Trait(string name)
{
    if (!traits.TryGetValue(name,out var t)) { traits[name] = t = New(trait); Set(t,"defName",name); }
    return t;
}
var expected = new List<(string Trait, object Thought, string Role)>();
var count = new Dictionary<string,int>();
foreach (var node in Directory.EnumerateFiles("MoreTraits/1.7/Defs", "*.xml", SearchOption.AllDirectories)
    .SelectMany(f => XDocument.Load(f).Root!.Elements("ThoughtDef")))
{
    var worker = ((string?)node.Element("workerClass"))?.Split('.').Last();
    var spec = worker switch {
        "ThoughtWorker_SocialByTrait" => ("ObservedTraits","traits","Incoming"),
        "ThoughtWorker_CombinedTraits" => ("CombinedTraits","allOf","Combo"),
        "ThoughtWorker_TraitPeers" => ("TraitPeers","trait","Peers"),
        "ThoughtWorker_OpinionSocial" => ("OpinionThreshold","requiredTrait","Threshold"),
        _ => default
    };
    if (spec.Item1 == null) continue;
    var t = New(thought);
    Set(t,"workerClass",Mod(worker!));
    Append(t,"stages",New(stage));
    var ext = New(Mod("ThoughtExtension_" + spec.Item1));
    Append(t,"modExtensions",ext);
    var data = node.Element("modExtensions")!.Elements("li").Single(x => (string?)x.Attribute("Class") == ext.GetType().FullName);
    var target = data.Element(spec.Item2)!;
    foreach (var item in target.HasElements ? target.Elements() : new[]{target})
    {
        if (target.HasElements) Append(ext,spec.Item2,Trait(item.Value));
        else Set(ext,spec.Item2,Trait(item.Value));
        expected.Add((item.Value,t,spec.Item3));
    }
    foreach (var observer in node.Element("requiredTraits")?.Elements() ?? [])
    {
        Append(t,"requiredTraits",Trait(observer.Value));
        expected.Add((observer.Value,t,"Outgoing"));
    }
    defs.Add(t);
    count[spec.Item3] = count.GetValueOrDefault(spec.Item3)+1;
}
var immune = New(thought);
Append(immune,"stages",null!);
Append(immune,"stages",New(stage));
Append(immune,"nullifyingTraits",Trait("QING_A"));
var requirement = New(game.GetType("Verse.TraitRequirement",true)!);
Set(requirement,"def",Trait("QING_B"));
Set(requirement,"degree",2);
Append(immune,"nullifyingTraitDegrees",requirement);
Append(immune,"nullifyingTraits",Trait("OtherMod_Passive"));
defs.Add(immune);
// 外部名称不要求前缀。一个特性的正负程度只能收到各自的规则。
foreach (int degree in new[]{-2,2})
{
    var natural = New(thought);
    Append(natural,"stages",New(stage));
    Append(natural,"requiredTraits",Trait("NaturalMood"));
    Set(natural,"requiredTraitsDegree",degree);
    defs.Add(natural);
}
var external = New(thought);
Append(external,"stages",New(stage));
Append(external,"requiredTraits",Trait("OtherMod_Conditional"));
defs.Add(external);
var linked=New(thought);
Append(linked,"stages",New(stage));
Set(linked,"producesMemoryThought",external);
defs.Add(linked);
var index = (IDictionary)Mod("TraitThoughtIndex").GetMethod("Build",flags)!.Invoke(null,null)!;
object[] Rules(string name) => ((IEnumerable)index[Trait(name)]!).Cast<object>().ToArray();
foreach (var (name,t,role) in expected)
    Check(Rules(name).Count(x => Get(x,"Thought")==t && Get(x,"Role").ToString()==role)==1,name+" "+role);
Check(Rules("QING_A").Length==1 && (int)Get(Rules("QING_B").Single(),"Degree")==2,"空首档及免疫程度");
Check(Rules("NaturalMood").Select(x => (int)Get(x,"Degree")).Order().SequenceEqual(new[]{-2,2}),"原版多程度");
Check(Get(Rules("OtherMod_Passive").Single(),"Role").ToString()=="Immune","外部免疫");
Check(Get(Rules("OtherMod_Conditional").Single(),"Role").ToString()=="Related","外部心情");
Check(count["Incoming"]>=21 && count["Combo"]>=4 && count["Peers"]>=3 && count["Threshold"]>=2,"关联规则缺失");
// 普通周期以配置下标计时，随机组以间隔计时。界面查询不得补建计时器或消耗抽取。
var clock = New(Mod("HediffComp_QING_PeriodicEffect"));
var periodic = New(Mod("HediffCompProperties_QING_PeriodicEffect"));
foreach (var shared in new[] {false,true,true})
{
    var entry = New(Mod("PeriodicEffectConfig"));
    Set(entry,"useRandomSelection",shared);
    Set(entry,"intervalTicks",60000);
    Append(periodic,"effectConfigs",entry);
}
Set(clock,"props",periodic);
var single = (IDictionary)clock.GetType().GetField("remainingTicksDict",flags)!.GetValue(clock)!;
var clocks = (IDictionary)clock.GetType().GetField("groupRemainingTicksDict",flags)!.GetValue(clock)!;
int? Remaining(int i) => (int?)clock.GetType().GetMethod("PanelRemaining",flags)!.Invoke(clock,[i]);
Check(Remaining(-1)==null && Remaining(3)==null && Remaining(0)==null && Remaining(1)==null &&
      single.Count==0 && clocks.Count==0,"读取空计时器产生了副作用");
single.Add(0,45000);
clocks.Add(60000,1500);
Check(Remaining(0)==45000 && Remaining(1)==1500 && Remaining(2)==1500 &&
      single.Count==1 && clocks.Count==1,"同周期与独立周期混淆");
var resolver=Mod("TraitBehaviorResolver");
string? Condition(string key) => (string?)resolver.GetMethod("Check",flags)!.Invoke(null,[key,null]);
Check(Condition("NotARegisteredChecker")==null && Condition("PawnLight")==null,
    "未知或缺少条件参数时应回退");
var leftKeys = Directory.GetFiles("MoreTraits/1.7/Languages","QING_TraitBehaviors_*.xml",SearchOption.AllDirectories)
    .Select(f=>XDocument.Load(f).Root!.Elements().ToDictionary(e=>e.Name.LocalName,
        e=>string.Join(",",System.Text.RegularExpressions.Regex.Matches(e.Value,@"\{\d+\}").Select(m=>m.Value).Order()))).ToList();
Check(leftKeys.Count>=2 && leftKeys.All(pack=>pack.OrderBy(p=>p.Key).SequenceEqual(leftKeys[0].OrderBy(p=>p.Key))),
    "行为面板语言键或占位符不一致");
Console.WriteLine($"PASS behavior timers, fallback, {leftKeys[0].Count} localized rules");
Console.WriteLine($"PASS {expected.Count} links, external thoughts, signed degrees, degree immunity, sparse stages, 18 layouts");

// TC02、TC04、TC09、TC11：回归类型注册、双向事件、语言占位符和反向记忆边。
var conditions=Mod("TraitThoughtConditions");
var workers=(IDictionary)conditions.GetField("workers",flags)!.GetValue(null)!;
var events=(IEnumerable<string>)conditions.GetField("events",flags)!.GetValue(null)!;
var sources=(IEnumerable)Mod("TraitThoughtIndex").GetMethod("Sources",flags)!.Invoke(null,[external])!;
Check(sources.Cast<object>().Single()==linked,"原情境与记忆反查");
string? Owner(string name)=>(string?)conditions.GetMethod("Owner",flags)!.Invoke(null,[name]);
Check(Owner("QING_Th_Betrayed")=="QING_JC" && Owner("QING_Tsundere_Kind")=="QING_AJ" &&
      Owner("External") is null && events.Count(x=>Owner(x)!=null)==11,"条件评价归属");
var triggerKeys=Directory.GetFiles("MoreTraits/1.7/Languages","QING_ThoughtTriggers_*.xml",SearchOption.AllDirectories)
    .Select(f=>XDocument.Load(f).Root!.Elements().ToDictionary(e=>e.Name.LocalName,
        e=>string.Join(",",System.Text.RegularExpressions.Regex.Matches(e.Value,@"\{\d+\}|\|").Select(m=>m.Value).Order()))).ToList();
Check(triggerKeys.Count==2 && triggerKeys[0].OrderBy(x=>x.Key).SequenceEqual(triggerKeys[1].OrderBy(x=>x.Key)),
    "心情条件翻译占位或档位数不一致");
foreach(string key in workers.Values.Cast<string>().Concat(events))
    Check(key is "Hediff" or "MentalState" || triggerKeys[0].ContainsKey("QING_Trigger_"+key),"心情条件缺键 "+key);
Check(!workers.Contains(game.GetType("RimWorld.ThoughtWorker")!),"未知判定器套用了原版规则");
Console.WriteLine($"PASS {workers.Count} workers, {events.Count()} events, {triggerKeys[0].Count} bilingual keys");

// 新增事件和情境时，至少确保注册表内的自有名称仍存在并且反向边没有指向已删除的记忆。
var thoughtDefs = Directory.GetFiles("MoreTraits/1.7/Defs/ThoughtDefs","*.xml",SearchOption.AllDirectories)
    .SelectMany(f=>XDocument.Load(f).Root!.Elements("ThoughtDef"))
    .Where(t=>t.Element("defName")!=null).ToDictionary(t=>t.Element("defName")!.Value);
foreach(var key in events.Where(k=>k.StartsWith("QING_")))
{
    Check(thoughtDefs.ContainsKey(key),"失效的心情事件 "+key);
    if(Owner(key)!=null)
        Check(thoughtDefs[key].Descendants("baseOpinionOffset").Any(e=>e.Value!="0"),"事件缺少评价值 "+key);
}
foreach(var t in thoughtDefs.Values)
    if(t.Element("producesMemoryThought")?.Value is string target && target.StartsWith("QING_"))
        Check(thoughtDefs.ContainsKey(target),"情境记忆定义缺失 "+target);
