#:property PublishAot=false
// 从仓库根运行 dotnet run --file tools/TraitAudit/tests/probe_ideology.cs -- <游戏 Data 目录>
// 手动装配 XML 字段，在独立进程调用本机 Verse.PatchOperation.Apply。无需启动游戏。
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;
using System.Collections;

static string Source([System.Runtime.CompilerServices.CallerFilePath] string file = "") => file;
var data = Path.GetFullPath(args.Single());
Directory.SetCurrentDirectory(Path.Combine(Path.GetDirectoryName(Source())!, "../../.."));
var dll = Path.GetFullPath("参考文档/gamedll_1.7/Assembly-CSharp.dll");
var assembly = Assembly.LoadFrom(dll);
Type GameType(string name) => assembly.GetType("Verse." + name, true)!;
GameType("DeepProfiler").GetField("enabled")!.SetValue(null, false);
var apply = GameType("PatchOperation").GetMethod("Apply")!;
var patch = XElement.Load("MoreTraits/1.7/Patches/Qing_IdeologyPatches.xml");
var path = new Regex(@"(defName|@ParentName)\s*=\s*""([^""]+)""");
var mapping = new HashSet<(string attr, string target, string trait)>();

void Assert(bool ok, string detail)
{
    if (!ok) throw new InvalidDataException(detail);
}

foreach (var op in patch.Elements("Operation"))
{
    var add = op.Element("match")!.Element("operations")!.Elements("li").ToArray();
    var key = add[1].Element("value")!.Element("li")!.Value;
    var filters = add.Select(x => path.Matches(x.Element("xpath")!.Value)
        .Select(m => (field: m.Groups[1].Value, name: m.Groups[2].Value)).ToArray()).ToArray();
    Assert(filters[0].Length > 0 && filters[0].SequenceEqual(filters[1]), "目标不一致 " + key);
    foreach (var item in filters[0])
        Assert(mapping.Add((item.field, item.name, key)), "重复映射 " + key + "/" + item.name);
}
foreach (var xp in patch.Descendants("xpath")) XPathExpression.Compile(xp.Value);

// 只设置本补丁使用的字段，条件、序列、写入和成功判定由当前原版实现执行。
object Build(XElement node)
{
    string typeName = (string)node.Attribute("Class")!;
    var op = Activator.CreateInstance(GameType(typeName))!;
    foreach (var xml in node.Elements())
    {
        var key = xml.Name.LocalName;
        Type? type = op.GetType();
        FieldInfo? field = null;
        while (type != null && field == null)
        {
            field = type.GetField(key, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            type = type.BaseType;
        }
        if (field == null) throw new MissingFieldException(typeName, key);
        object value;
        if (key == "operations")
        {
            var list = (IList)Activator.CreateInstance(field.FieldType)!;
            foreach (var item in xml.Elements()) list.Add(Build(item));
            value = list;
        }
        else if (key == "value")
        {
            var doc = new XmlDocument();
            doc.LoadXml(xml.ToString(SaveOptions.DisableFormatting));
            value = Activator.CreateInstance(field.FieldType)!;
            field.FieldType.GetField("node")!.SetValue(value, doc.DocumentElement);
        }
        else if (key == "success") value = Enum.Parse(field.FieldType, xml.Value);
        else if (key == "xpath") value = xml.Value;
        else value = Build(xml);
        field.SetValue(op, value);
    }
    return op;
}

var operations = patch.Elements("Operation").Select(Build).ToArray();
var dlcs = new[] { "Royalty", "Ideology", "Anomaly", "Odyssey" };
var defs = new List<(string pack, XElement def)>();
foreach (var pack in dlcs.Concat(["Core", "Biotech", "Qing"]))
{
    string dir = pack == "Qing" ? "MoreTraits/1.7/Defs" : Path.Combine(data, pack, "Defs");
    Assert(Directory.Exists(dir), dir);
    foreach (var file in Directory.EnumerateFiles(dir, "*.xml", SearchOption.AllDirectories))
        foreach (var def in XElement.Load(file).Elements())
            if (def.Name.LocalName is "ThoughtDef" or "TipSetDef" or "TraitDef") defs.Add((pack, def));
}

void Run(int mask, bool injectFaults)
{
    var active = dlcs.Where((_, i) => (mask & (1 << i)) != 0).Concat(["Core","Biotech","Qing"]).ToHashSet();
    bool Enabled(XElement def) => ((string?)def.Attribute("MayRequire"))?.Split(',')
        .All(id => active.Contains(id.Trim().Split('.').Last())) ?? true;
    var root = new XElement("Defs", defs.Where(x => active.Contains(x.pack) && Enabled(x.def))
        .Select(x => new XElement(x.def)));
    var targets = root.Elements("ThoughtDef").ToList();
    XElement Find(string name) => targets.Single(x => (string?)x.Element("defName") == name);
    if (injectFaults)
    {
        var removed = Find("AteFungus_Preferred");
        removed.Remove();
        targets.Remove(removed);
        var seeded = Find("LookChangeDesired");
        seeded.Element("nullifyingTraits")?.Remove();
        seeded.Add(XElement.Parse("<nullifyingTraits><li>External</li><li>QING_YW</li></nullifyingTraits>"));
        var mixed = targets.First(x => (string?)x.Attribute("ParentName") == "CharityBase");
        mixed.Element("nullifyingTraits")?.Remove();
        mixed.Add(XElement.Parse("<nullifyingTraits><li>External</li></nullifyingTraits>"));
        foreach (var name in new[]{"RitualDelayed","NoRecentAnimalSlaughter"})
        {
            var extra = new XElement("ThoughtDef", new XElement("defName",name));
            root.Add(extra);
            targets.Add(extra);
        }
    }
    var traits = root.Elements("TraitDef").Select(x => (string?)x.Element("defName")).ToHashSet();
    var expected = targets.Select(t => t.Elements("nullifyingTraits").Elements("li").Select(n => n.Value).ToList()).ToArray();
    int writes = 0;
    if (active.Contains("Ideology"))
    {
        for (int i = 0; i < targets.Count; i++)
        {
            string? name = (string?)targets[i].Element("defName"), parent = (string?)targets[i].Attribute("ParentName");
            foreach (var (field, key, trait) in mapping)
            {
                if ((field == "defName" ? name : parent) != key || !traits.Contains(trait) || expected[i].Contains(trait))
                    continue;
                expected[i].Add(trait);
                writes++;
            }
        }
        Assert(writes > 0, "没有写入");
    }
    var doc = new XmlDocument();
    doc.LoadXml(root.ToString(SaveOptions.DisableFormatting));
    var original = doc.OuterXml;
    string? previous = null;
    for (int pass = 0; pass < 2; pass++)
    {
        foreach (var op in operations) Assert((bool)apply.Invoke(op, [doc])!, "原版补丁返回 false");
        var result = XElement.Parse(doc.OuterXml).Elements("ThoughtDef").ToArray();
        Assert(result.Length == targets.Count, "目标数量改变");
        for (int i = 0; i < targets.Count; i++)
        {
            var actual = result[i].Elements("nullifyingTraits").Elements("li").Select(x => x.Value).Order();
            Assert(actual.SequenceEqual(expected[i].Order()), $"组合 {mask} 目标 {targets[i].Element("defName")}");
        }
        if (!active.Contains("Ideology")) Assert(original == doc.OuterXml, "无文化时改写了定义");
        if (pass == 1) Assert(previous == doc.OuterXml, "重复执行改变 XML");
        previous = doc.OuterXml;
    }
    if (active.Contains("Ideology"))
    {
        bool Has(string name, string trait) => doc.SelectSingleNode($"/Defs/ThoughtDef[defName='{name}']/nullifyingTraits/li[.='{trait}']") != null;
        if (!injectFaults) Assert(Has("AteFungus_Preferred","QING_SMZZ"),"真菌");
        Assert(Has("AteFungusAsIngredient_Preferred","QING_SMZZ"),"真菌食材");
        Assert(Has("InstalledOrgan_Abhorrent","QING_WQ"), "安装器官");
        Assert(Has("LookChangeDesired","QING_YW") && Has("LookChangeDesired","QING_XTMS") == active.Contains("Royalty"),"末项");
    }
    Console.WriteLine($"mask={mask:D2} simulatedChanges={injectFaults} writes={writes} repeat=0");
}

for (int mask = 0; mask < 16; mask++) Run(mask, false);
Run(15, true);
Console.WriteLine($"PASS {operations.Length} groups, {mapping.Count} mappings, 16 DLC sets and one modified input");
