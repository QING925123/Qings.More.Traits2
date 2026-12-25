#nullable enable
using System.Diagnostics;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// 从仓库根运行。使用正式项目解析出的引用和编译项，不加载游戏代码。
var project = Path.GetFullPath("source/QING_Traits.csproj");
var source = Path.GetDirectoryName(project)!;
var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true };
foreach (var arg in new[] { "msbuild", project, "-nologo", "-p:Configuration=Release",
    "-t:ResolveReferences", "-getProperty:AssemblyName,DefineConstants,LangVersion,Nullable",
    "-getItem:Compile,ReferencePath" })
    start.ArgumentList.Add(arg);
using var process = Process.Start(start)!;
var output = process.StandardOutput.ReadToEnd();
process.WaitForExit();
if (process.ExitCode != 0) throw new InvalidOperationException(output);
using var json = JsonDocument.Parse(output);
string Property(string key) => json.RootElement.GetProperty("Properties").GetProperty(key).GetString()!;
IEnumerable<string> Paths(string key) => json.RootElement.GetProperty("Items").GetProperty(key)
    .EnumerateArray().Select(item => item.GetProperty("FullPath").GetString()!);
if (!LanguageVersionFacts.TryParse(Property("LangVersion"), out var language))
    throw new InvalidOperationException("无法识别项目语言版本");
var parse = new CSharpParseOptions(language, preprocessorSymbols: Property("DefineConstants").Split(';', StringSplitOptions.RemoveEmptyEntries));
var trees = Paths("Compile").Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), parse, path)).ToArray();
var references = Paths("ReferencePath").Select(path => MetadataReference.CreateFromFile(path)).ToArray();
var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release,
    nullableContextOptions: Enum.Parse<NullableContextOptions>(Property("Nullable"), true));
var name = Property("AssemblyName");
var baseline = CSharpCompilation.Create(name, trees, references, options);
var errors = Errors(baseline);
if (errors.Length != 0) throw new InvalidOperationException(string.Join("\n", errors.Take(5)));

// 按文件归属统计显式符号引用，保留一条可回查的证据。分部成员优先定位实际声明。
string Relative(SyntaxTree t) => Path.GetRelativePath(source, t.FilePath);
string Layer(SyntaxTree t) => Relative(t).Split(Path.DirectorySeparatorChar)[0].Split(' ')[0];
var groups = trees.Where(t => Layer(t) != "Properties").GroupBy(Layer).OrderBy(g => g.Key).ToArray();
var graph = groups.ToDictionary(g => g.Key, _ => new Dictionary<string, string>());
foreach (var group in groups)
foreach (var tree in group)
{
    var model = baseline.GetSemanticModel(tree);
    foreach (var node in tree.GetRoot().DescendantNodes())
    {
        if (node is not (SimpleNameSyntax or AttributeSyntax or BaseObjectCreationExpressionSyntax)) continue;
        var symbol = model.GetSymbolInfo(node).Symbol;
        if (symbol is IAliasSymbol alias) symbol = alias.Target;
        if (symbol is not (INamedTypeSymbol or IMethodSymbol or IFieldSymbol or IPropertySymbol or IEventSymbol)) continue;
        var target = symbol.OriginalDefinition.Locations.FirstOrDefault(l => l.IsInSource)?.SourceTree;
        if (target == null) continue;
        var dest = Layer(target);
        if (dest == group.Key || !graph.ContainsKey(dest) || graph[group.Key].ContainsKey(dest)) continue;
        graph[group.Key][dest] = $"{Relative(tree)}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1} → {Relative(target)}";
    }
}

Console.WriteLine($"基线 {trees.Length} 个编译项，{graph.Sum(p => p.Value.Count)} 条跨层有向边");
foreach (var g in groups)
    Console.WriteLine($"{g.Key} ({g.Count()}) → {string.Join(" ", graph[g.Key].Keys.Order())}");

// 仅有十余层。求传递闭包，以互相可达划分强连通分量。
var reach = graph.ToDictionary(p => p.Key, p => p.Value.Keys.Append(p.Key).ToHashSet());
foreach (var via in graph.Keys)
foreach (var set in reach.Values)
    if (set.Contains(via)) set.UnionWith(reach[via]);
foreach (var layer in graph.Keys)
{
    var component = reach[layer].Where(v => reach[v].Contains(layer)).Order().ToArray();
    if (component.Length > 1 && layer == component[0])
        Console.WriteLine("循环群 " + string.Join(" ", component));
}
if (args.Contains("--edges"))
    foreach (var (from, targets) in graph)
    foreach (var (to, evidence) in targets.OrderBy(p => p.Key))
        Console.WriteLine($"{from} → {to}  {evidence}");

// 逐层独立试编。用真实 PE 引用重编其余代码，避免同一编译上下文掩盖 internal 边界。
// 候选失败是评估结果。友元特性只注入内存副本，所有试验均不输出到正式模组。
foreach (var group in groups) Probe(group.Key, group.ToArray());
Probe("02+10", trees.Where(t => Layer(t) is "02" or "10").ToArray());

void Probe(string label, SyntaxTree[] part)
{
    var library = CSharpCompilation.Create(name + ".Probe" + label.Replace("+", "_"), part, references, options);
    var rest = baseline.RemoveSyntaxTrees(part);
    using var stream = new MemoryStream();
    var result = library.Emit(stream);
    if (!result.Success)
    {
        var first = result.Diagnostics.First(d => d.Severity == DiagnosticSeverity.Error);
        Console.WriteLine($"{label} 独立编译受阻，首例 {first.Id} {Path.GetFileName(first.Location.SourceTree?.FilePath)} {first.GetMessage()}");
        return;
    }
    var consumer = Errors(rest.AddReferences(MetadataReference.CreateFromImage(stream.ToArray())));
    Console.WriteLine($"{label} 独立编译通过，主项目 {Summary(consumer)}");
    if (consumer.Length == 0) return;

    var friend = CSharpSyntaxTree.ParseText($"[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"{name}\")]", parse);
    using var test = new MemoryStream();
    if (!library.AddSyntaxTrees(friend).Emit(test).Success) throw new InvalidOperationException("友元试验构建失败");
    var withFriend = Errors(rest.AddReferences(MetadataReference.CreateFromImage(test.ToArray())));
    Console.WriteLine($"  仅试验开放友元后，主项目 {Summary(withFriend)}");
}

static Diagnostic[] Errors(CSharpCompilation compilation) => compilation.Emit(Stream.Null).Diagnostics
    .Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
static string Summary(Diagnostic[] errors) => errors.Length == 0 ? "编译通过" :
    $"{errors.Select(d => d.Location.SourceTree).Distinct().Count()} 个文件受影响，" +
    string.Join("，", errors.GroupBy(d => d.Id).OrderBy(g => g.Key).Select(g => $"{g.Key} × {g.Count()}"));
