#:property PublishAot=false
// 用当前 Release 程序集验证纯计算和缓存边界。无窗口，不替代实际渲染或 Waylith 调度器测试。
using System.Reflection;
using System.Security.Cryptography;
using System.Runtime.Loader;
using System.Runtime.CompilerServices;

static string Source([CallerFilePath] string path = "") => path;
Directory.SetCurrentDirectory(Path.Combine(Path.GetDirectoryName(Source())!, "../../.."));
string game = Directory.GetParent(Path.GetFullPath(args.Single()))!.FullName;
static void Require(bool ok, string why)
{
    if (!ok) throw new InvalidOperationException(why);
}
foreach (string file in new[] { "Assembly-CSharp.dll", "UnityStubs.dll", "Waylith.dll", "RimWorld.dll" })
{
    using var installed = File.OpenRead(Path.Combine(game, file));
    using var reference = File.OpenRead(Path.Combine("参考文档/gamedll_1.7", file));
    Require(SHA256.HashData(installed).SequenceEqual(SHA256.HashData(reference)), "参考与安装源不符 " + file);
}
AssemblyLoadContext.Default.Resolving += (ctx, name) => {
    var dll = Path.Combine(game, name.Name + ".dll");
    return File.Exists(dll) ? ctx.LoadFromAssemblyPath(dll) : null;
};
var mod = Assembly.LoadFrom(Path.GetFullPath("source/bin/Release/QING_Traits.dll"));
const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
Type T(string name) => mod.GetType("QING_Traits." + name, true)!;
var detail = T("ShaderFx").GetMethod("Detail",flags)!.CreateDelegate<Func<int,float,int>>();
foreach (var (q, full) in new[]{(1,64f),(2,46f),(3,36f)})
{
    Require(detail(q,full)==2 && detail(q,MathF.BitDecrement(full))==1 &&
        detail(q,full/2)==1 && detail(q,MathF.BitDecrement(full/2))==0, "LOD " + q);
}
foreach (float px in new[]{0f,-1f,float.NaN,float.PositiveInfinity})
    Require(detail(3,px)==-1, "无效投影应退回原贴图");
Require(detail(0,100)==-1, "低画质回退");

// 验证跨过第一批后按需扩容，超过总预算的请求不能破坏已写入的顶点。
var geo = T("AbilityFxGeometry");
object g = Activator.CreateInstance(geo)!;
int Constant(Type t, string name) => (int)t.GetField(name,flags)!.GetRawConstantValue()!;
int batch = Constant(geo,"BatchVertices"), max = Constant(geo,"MaxBatches");
Require(batch % 4 == 0 && batch is > 0 and <= 65536 && max > 1, "局部索引预算");
var fits = geo.GetMethod("Fits",flags)!.CreateDelegate<Func<int,bool>>(g);
var count = geo.GetProperty("Count",flags)!;
var vertices = geo.GetField("Vertices",flags)!;
count.SetValue(g,batch);
Require(fits(1) && ((Array)vertices.GetValue(g)!).Length >= batch+4, "跨批扩容");
int cap = checked(batch*max);
count.SetValue(g,cap-4);
Require(fits(1) && !fits(2) && !fits(-1) && (int)count.GetValue(g)! == cap-4, "容量边界");
Require((int)geo.GetProperty("Rejected",flags)!.GetValue(g)! == 2, "拒绝计数");
var crystal = T("CrystalFx");
int limit = Constant(crystal,"Limit");
Require(Constant(crystal,"Threshold") is > 0 && Constant(crystal,"Threshold") <= limit &&
    (long)limit*4 <= 65536, "护盾网格 UInt16 越界");

// 页面里的同排图片共享块。检查滚动边界与热路径分配，不依赖本机字体。
var page = T("MarkdownRenderer+PageLayout");
var layout = Activator.CreateInstance(page)!;
var field = page.GetField("Blocks",flags)!;
var block = field.FieldType.GetElementType()!;
var rows = Array.CreateInstance(block, 4);
for(int i=0;i<4;i++){
    var row = Activator.CreateInstance(block)!;
    block.GetField("End",flags)!.SetValue(row,new float[]{10,20,20,35}[i]);
    rows.SetValue(row,i);
}
field.SetValue(layout,rows);
var first = page.GetMethod("FirstVisible",flags)!.CreateDelegate<Func<float,int>>(layout);
Require(first(0)==0 && first(10)==1 && first(19)==1 && first(20)==3 && first(35)==4,"可见块定位");
int Scroll() {
    int sum=0;
    for(int i=0;i<100000;i++) sum+=first(i%36);
    return sum;
}
int expected=Scroll();
long before=GC.GetAllocatedBytesForCurrentThread();
int actual=Scroll();
long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
Require(actual==expected && bytes==0, $"滚动查找分配 {bytes} B");

// 只并行调用正式距离内核。每个序号独占输出，串行参照独立计算并比较命中顺序。
var kernel = T("RadiusGrid+Distances");
object job = Activator.CreateInstance(kernel)!;
var compute = kernel.GetMethod("Compute",flags)!.CreateDelegate<Action<int>>(job);
int threshold=Constant(T("RadiusGrid"),"JobThreshold");
Require(threshold is >= 4 and <= 2000000, "请重新评估探针数据规模");
foreach(int n in new[]{threshold-1,threshold,threshold+1}){
    int[] x=new int[n], z=new int[n];
    float[] squared=new float[n];
    for(int i=0;i<n;i++){x[i]=i%121;z[i]=(i*7)%101;}
    x[0]=23; z[0]=34;
    void Set(string key,object v)=>kernel.GetField(key,flags)!.SetValue(job,v);
    Set("x",x);Set("z",z);Set("cx",20);Set("cz",30);Set("squared",squared);
    Parallel.For(0,n,compute);
    var ids=Enumerable.Range(0,n);
    Require(squared[0]==25 && ids.All(i=>squared[i]==Math.Pow(x[i]-20,2)+Math.Pow(z[i]-30,2)) &&
        ids.Where(i=>squared[i]<=25).SequenceEqual(ids.Where(i=>Math.Pow(x[i]-20,2)+Math.Pow(z[i]-30,2)<=25)),
        "距离或顺序不符 "+n);
}
Console.WriteLine($"PASS 4 DLLs, shader LOD, mesh {max} batches, scroll x100000 {bytes} B, distance kernel {threshold}±1");
