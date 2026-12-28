"""提取当前批处理和读权重方法。UI 只模拟启用统计，排除绘制和全局应用，参数可指定原始 CSV。"""
from pathlib import Path
import sys
import tempfile, subprocess, os

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from source_paths import read_source


def part(pattern, start, end):
    text = read_source(pattern)
    i = text.index(start)
    return text[i:text.index(end, i) if end else None] + "\n"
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

class TraitDegreeData {public int degree=0; public float commonality=1;}
static class DefDatabase<T> {public static List<T> AllDefs=[];}
enum MessageTypeDefOf {NeutralEvent,RejectInput}
static class Messages {
 public static string Translate(this string t, params object[] args)=>t;
 public static void Message(string t,MessageTypeDefOf type,bool hist){}
}
static class SoundDefOf {public static class Click {public static void PlayOneShotOnCamera(){}}}
class TraitPool {public static class TraitPoolRegistry {public static int invalidations; public static void InvalidateCache(){invalidations++;}}}
record TraitRowData(TraitDef Def,TraitDegreeData Data,float OriginalCommonality){public string Key = $"{Def.defName}_{Data.degree}";}
#nullable enable annotations
'''+part('TraitAvailability_*.cs','internal static class TraitAvailability',None)+'''
#nullable restore
class Bench {
 Dictionary<TraitDegreeData,float> originalCommonalities=[];
 Dictionary<string,float> TraitCommonalities=[];
 Bench Settings=>this;
 int applied; void ApplySettings(){applied++;}
 void EnsureInitialized(){}
'''+part('ModSettings_Application_*.cs','public float GetCommonality(', 'public bool IsTraitFullyDisabled(')+part('ModSettings_Traits_Operations_*.cs','private void ToggleAll(', 'private void SortTraitRows(').split('///')[0]+'''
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
    Measure("ui",n,100,()=>{sink=0; foreach(var x in rows) if(GetCommonalityForKey(x.Def,x.Data,x.Key)>0)sink+=2;},()=>{});
    if(sink!=2*n)throw new Exception();
    Measure("bulk",n,1,()=>ToggleAll(rows,false),()=>TraitCommonalities.Clear());
    if(CountActiveTraits()!=5)throw new Exception();
    DefDatabase<TraitDef>.AllDefs.Clear();
 }

 void Check(){
    var rows=new List<TraitRowData>();
    foreach (var name in new[]{"A","B","C","D","E","F","QING_KB_SR","QING_CSTX"}) {
        var def=new TraitDef{defName=name};
        if(name=="A")def.degreeDatas.Add(new(){degree=1});
        DefDatabase<TraitDef>.AllDefs.Add(def);
        foreach(var d in def.degreeDatas)rows.Add(new(def,d,1));
    }
    void Assert(bool ok){if(!ok)throw new Exception("batch regression");}
    var a=rows[0];
    var second=rows[1];
    var b=rows[2];
    ToggleAll([second,second,a,b,rows[^1]],false);
    Assert(CountActiveTraits()==5 && applied==1 && TraitPool.TraitPoolRegistry.invalidations==1);
    Assert(GetCommonalityForKey(second.Def,second.Data,second.Key)==1 && TraitCommonalities["A_0"]==0 && TraitCommonalities["B_0"]==0);
    ToggleAll(rows,false);
    Assert(!SetCommonality(second.Def,second.Data,0) && applied==1);
    ToggleAll([a,rows[^2]],true);
    Assert(CountActiveTraits()==6 && applied==2);
    ToggleAll([a,b,second],false);
    Assert(CountActiveTraits()==5 && TraitCommonalities["A_0"]==1 && TraitCommonalities["A_1"]==0);
    ToggleAll(rows,true);
    Assert(CountActiveTraits()==7 && applied==4 && TraitPool.TraitPoolRegistry.invalidations==4);
    Assert(!TraitCommonalities.ContainsKey("QING_CSTX_0") && !TraitCommonalities.ContainsKey("QING_KB_SR_0"));
    ToggleAll(rows,true);
    Assert(applied==4);
    DefDatabase<TraitDef>.AllDefs.Clear();
 }
 static void Main(){
    new Bench().Check();
    System.Globalization.CultureInfo.CurrentCulture=System.Globalization.CultureInfo.InvariantCulture;
    Console.WriteLine("scenario,n,sample,iterations,bytes_per_op,us_per_op");
    foreach(int n in new[]{360,720,1440})new Bench().Run(n);

 }
}
'''
with tempfile.TemporaryDirectory() as tmp:
    p=Path(tmp)
    (p/'Bench.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>')
    (p/'Program.cs').write_text(program,encoding='utf8')
    subprocess.run(['dotnet','build',str(p/'Bench.csproj'),'-c','Release','-v:q'],check=True)
    data=subprocess.check_output(['dotnet',str(p/'bin/Release/net10.0/Bench.dll')],env=dict(os.environ,DOTNET_TieredCompilation='0'))
    if len(sys.argv)>1:
        Path(sys.argv[1]).write_bytes(data)
    print("PASS batch order, five-active floor, duplicate degrees, filtered rows, no-op and one invalidation")
    import csv,statistics
    samples=list(csv.DictReader(data.decode().splitlines()))
    for case in ("ui","bulk"):
        for n in ("360","720","1440"):
            batch=[row for row in samples if row["scenario"]==case and row["n"]==n]
            assert len(batch)==7
            print(case,n,statistics.median(float(r["us_per_op"]) for r in batch),"us",batch[0]["bytes_per_op"],"B")
