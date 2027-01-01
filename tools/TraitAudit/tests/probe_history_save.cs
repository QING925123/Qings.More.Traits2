#:property PublishAot=false
// 使用已构建的程序集和游戏自带 Scribe，只读写临时 XML，不启动或部署游戏。
using System.Collections;
using System.Reflection;

static string Source([System.Runtime.CompilerServices.CallerFilePath] string file = "") => file;
Directory.SetCurrentDirectory(Path.Combine(Path.GetDirectoryName(Source())!, "../../.."));
// ParseHelper 初始化时还会引用 Steamworks 和引擎类型，使用安装目录的完整依赖集合。
var gameDir=Directory.GetParent(Path.GetFullPath(args.Single()))!.FullName;
var verse = Assembly.LoadFrom(Path.Combine(gameDir,"Assembly-CSharp.dll"));
var mod = Assembly.LoadFrom(Path.GetFullPath("source/bin/Release/QING_Traits.dll"));
verse.GetType("Verse.DeepProfiler",true)!.GetField("enabled")!.SetValue(null,false);
var scribe = verse.GetType("Verse.Scribe",true)!;
var loader = scribe.GetField("loader")!.GetValue(null)!;
var saver = scribe.GetField("saver")!.GetValue(null)!;
Type History(string name) => mod.GetType("QING_Traits.History."+name,true)!;
object Component() => Activator.CreateInstance(History("GameComponent_TraitHistory"), new object?[]{null})!;
FieldInfo Field(object obj, string name) => obj.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance)!;
object Get(object obj, string name) => Field(obj,name).GetValue(obj)!;
void Call(object obj, string name, params object[] values) => obj.GetType().GetMethod(name)!.Invoke(obj,values);
// 独立进程没有运行模组加载器。只预注册本次反序列化使用的深层对象类型。
var cache=(IDictionary)verse.GetType("Verse.GenTypes",true)!.GetField("typeCache",BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null)!;
var keyType=cache.GetType().GetGenericArguments()[0];
foreach(string type in new[]{"PawnTraitHistory","Footprints","BondRecord","ExplorationOrigin"})
{
    var t=History(type);
    cache[Activator.CreateInstance(keyType,t.FullName,null)!]=t;
}
var header=verse.GetType("Verse.ScribeMetaHeaderUtility",true)!;
var version=verse.GetName().Version!;
header.GetField("modListChanged")!.SetValue(null,true);
header.GetField("loadedGameVersionMajor")!.SetValue(null,version.Major);
header.GetField("loadedGameVersionMinor")!.SetValue(null,version.Minor);
var path=Path.GetTempFileName();
try
{
    object Read()
    {
        var x=Component();
        Call(loader,"InitLoading",path);
        Call(x,"ExposeData");
        Call(loader,"FinalizeLoading");
        return x;
    }
    File.WriteAllText(path,"<save/>");
    var component=Read();
    var people=(IDictionary)Get(component,"people");
    if (people.Count!=0) throw new Exception("旧档默认值异常");
    // 旧版 Scribe 的实际结构。保留只在一侧出现的编号、同号不同层地块及已卸载定义。
    File.WriteAllText(path,"""
    <save><qingPersonalHistories>
      <keys><li>123</li><li>456</li></keys>
      <values>
        <li>
          <visits>
            <maps><li>0</li><li>44</li><li>2147483647</li></maps>
            <tiles><li>16</li><li>4294967312</li></tiles>
            <biomes><li>Forest</li></biomes>
            <landmarks/><mutators><li>OldModCrater</li></mutators>
          </visits>
          <away>
            <maps><li>44</li><li>77</li></maps>
            <tiles><li>4294967312</li><li>9223372036854775807</li></tiles>
            <biomes/><landmarks><li>Site</li></landmarks><mutators/><space>True</space>
          </away>
          <companions><keys><li>77</li></keys><values><li>
            <race>Dog</race><kind>Husky</kind><deaths>2</deaths><lost>True</lost>
          </li></values></companions>
        </li>
        <li><visits><maps><li>5</li></maps></visits></li>
      </values>
    </qingPersonalHistories></save>
    """);
    for(int i=0;i<=2;i++)
    {
        component=Read();
        people=(IDictionary)Get(component,"people");
        var row=people[123]!;
        var visits=Get(row,"All");
        var animals=(IDictionary)Get(row,"Bonds");
        var away=Get(row,"Away");
        // 老档无来源时禁止虚构首次到访地点。新记录应跨两次读写保留轨道层号和特殊字符。
        if (i == 0)
        {
            if (Get(row,"Origins") is IDictionary { Count: > 0 }) throw new Exception("旧档凭空生成探索来源");
            var origins=(IDictionary)Activator.CreateInstance(Field(row,"Origins").FieldType)!;
            var note=Activator.CreateInstance(History("ExplorationOrigin"))!;
            Field(note,"layer").SetValue(note,1);
            Field(note,"tile").SetValue(note,16);
            Field(note,"mapId").SetValue(note,77);
            Field(note,"ticks").SetValue(note,120001);
            Field(note,"biome").SetValue(note,"Orbit");
            Field(note,"place").SetValue(note,"A & B <轨道>");
            origins["Orbit"]=note;
            Field(row,"Origins").SetValue(row,origins);
        }
        var origin=((IDictionary)Get(row,"Origins"))["Orbit"]!;
        if ((int)Get(origin,"layer")!=1 || (int)Get(origin,"tile")!=16 || (int)Get(origin,"mapId")!=77 ||
            (int)Get(origin,"ticks")!=120001 || (string)Get(origin,"biome")!="Orbit" ||
            (string)Get(origin,"place")!="A & B <轨道>") throw new Exception("首次探索地点往返不一致");
        var pet=animals[77]!;
        if(people.Count!=2 || animals.Count!=1 || (int)Get(pet,"Deaths")!=2 ||
            !(bool)Get(pet,"Lost") || (string)Get(pet,"Race")!="Dog" || (string)Get(pet,"Kind")!="Husky" ||
            !(bool)Get(away,"Space") || !((HashSet<string>)Get(away,"Landmarks")).SetEquals(["Site"]) ||
            !((HashSet<int>)Get(visits,"Maps")).SetEquals([0,44,int.MaxValue]) ||
            !((HashSet<long>)Get(visits,"Tiles")).SetEquals([16,4294967312L]) ||
            !((HashSet<int>)Get(away,"Maps")).SetEquals([44,77]) ||
            !((HashSet<long>)Get(away,"Tiles")).SetEquals([4294967312L,long.MaxValue]) ||
            !((HashSet<string>)Get(visits,"Mutators")).SetEquals(["OldModCrater"]) ||
            !((HashSet<string>)Get(visits,"Biomes")).SetEquals(["Forest"]) ||
            !((HashSet<int>)Get(Get(people[456]!,"All"),"Maps")).SetEquals([5]) ||
            Get(people[456]!,"Away")!=null)
            throw new Exception($"履历往返不一致，第 {i} 轮");
        if(i==2) break;
        Call(saver,"InitSaving",path,"save");
        Call(component,"ExposeData");
        Call(saver,"FinalizeSaving");
        var xml=File.ReadAllText(path);
        if(xml.Contains("<maps>") || xml.Contains("<tiles>") || !xml.Contains("<mapIdsV2>") || !xml.Contains("<tileIdsV2>"))
            throw new Exception("未切换到紧凑编号格式");
    }
    Console.WriteLine("PASS Scribe missing fields, legacy migration and two compact history round trips");
}
finally { File.Delete(path); }
