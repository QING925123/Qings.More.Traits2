from pathlib import Path
import tempfile, subprocess, os
def part(pattern, start, end):
    path, = Path("source").glob("[0-6] */**/"+pattern)
    return '\n'.join(path.read_text(encoding="utf8").splitlines()[start-1:end])+'\n'
program = '''
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
enum Gender {None}
class TraitDef {
 public string defName;
 public List<TraitDegreeData> degreeDatas=[new()];
 public float GetGenderSpecificCommonality(Gender g)=>1;
}
class Pawn {}
class TraitDegreeData {public int degree=0; public float commonality=1;}
static class DefDatabase<T> {public static List<T> AllDefs=[];}
enum MessageTypeDefOf {NeutralEvent,RejectInput}
static class Messages {
 public static string Translate(this string t, params object[] args)=>t;
 public static void Message(string t,MessageTypeDefOf type,bool hist){}
}
static class SoundDefOf {public static class Click {public static void PlayOneShotOnCamera(){}}}
class TraitPool {public static class TraitPoolRegistry {public static void InvalidateCache(){}}}
record TraitRowData(TraitDef Def,TraitDegreeData Data,float OriginalCommonality);
#nullable enable annotations
'''+part('TraitAvailability_*.cs',10,16)+'''
#nullable restore
class Bench {
 Dictionary<TraitDegreeData,float> originalCommonalities=[];
 Dictionary<string,float> TraitCommonalities=[];
 Bench Settings=>this;
 void ApplySettings(){}
 void EnsureInitialized(){}
'''+part('ModSettings_模组设置.cs',752,802)+part('ModSettings_Traits_Operations_*.cs',22,68)+part('Patch_ShieldRenderer_*.cs',357,362)+'''
 int sink;
 void Measure(string name,int n,int runs,Action op,Action reset){
    for(int j=0;j<3;j++){reset();op();}
    for(int j=1;j<=7;j++){
      long bytes=0,ticks=0;
      for(int i=0;i<runs;i++){
        reset();
        long a=GC.GetAllocatedBytesForCurrentThread(), t=Stopwatch.GetTimestamp();
        op();
        ticks+=Stopwatch.GetTimestamp()-t;
        bytes+=GC.GetAllocatedBytesForCurrentThread()-a;
      }
      Console.WriteLine($"{name},{n},{j},{runs},{bytes/runs},{1e6*ticks/Stopwatch.Frequency/runs:F3}");
    }
 }
 void Run(int n){
    List<TraitRowData> rows=[];
    foreach(int i in Enumerable.Range(0,n)){
        var d=new TraitDef{defName=$"QING_MOCK_{i:D4}"};
        DefDatabase<TraitDef>.AllDefs.Add(d);
        rows.Add(new(d,d.degreeDatas[0],1));
    }
    Measure("ui",n,100,()=>{sink=CountActiveTraits(); foreach(var x in rows) if(GetCommonality(x.Def,x.Data)>0)sink++;},()=>{});
    if(sink!=2*n)throw new Exception();
    Measure("bulk",n,1,()=>ToggleAll(rows,false),()=>TraitCommonalities.Clear());
    if(CountActiveTraits()!=5)throw new Exception();
    DefDatabase<TraitDef>.AllDefs.Clear();
 }
 void Shield(int n){
    var all=Enumerable.Range(0,n).Select(_=>new Pawn()).ToList();
    var owners=all.Where((_,i)=>i%3==2).ToList();
    HashSet<Pawn> index=new(ReferenceEqualityComparer.Instance);
    Measure("current",n,100,()=>{sink=0;foreach(var p in owners)if(IsMember(all,p))sink++;},()=>{});
    if(sink!=owners.Count)throw new Exception();
    Measure("index",n,100,()=>{sink=0;index.Clear();foreach(var p in all)index.Add(p);foreach(var p in owners)if(index.Contains(p))sink++;},()=>{});
    if(sink!=owners.Count)throw new Exception();
 }
 static void Main(){
    System.Globalization.CultureInfo.CurrentCulture=System.Globalization.CultureInfo.InvariantCulture;
    Console.WriteLine("scenario,n,sample,iterations,bytes_per_op,us_per_op");
    foreach(int n in new[]{360,720,1440})new Bench().Run(n);
    foreach(int n in new[]{30,300,900})new Bench().Shield(n);
 }
}
'''
with tempfile.TemporaryDirectory() as tmp:
    p=Path(tmp)
    (p/'Bench.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>')
    (p/'Program.cs').write_text(program,encoding='utf8')
    subprocess.run(['dotnet','build',str(p/'Bench.csproj'),'-c','Release','-v:q'],check=True)
    data=subprocess.check_output(['dotnet',str(p/'bin/Release/net10.0/Bench.dll')],env=dict(os.environ,DOTNET_TieredCompilation='0'))
    Path(__file__).with_name("samples.csv").write_bytes(data)

