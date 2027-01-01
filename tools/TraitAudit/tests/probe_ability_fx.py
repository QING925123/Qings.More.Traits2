"""先构建 Release。真实模组测网格和空闲分配，渲染器替身测动画归属、材质缓存及清理。"""
from pathlib import Path
from tempfile import TemporaryDirectory
import subprocess
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from source_paths import read_source, CS

TEST = r"""
using System.Reflection;
using QING_Traits;
using UnityEngine;
using Verse;

const BindingFlags Flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
System.Runtime.Loader.AssemblyLoadContext.Default.Resolving += (ctx, name) => {
    var dll = Path.Combine(args[0], name.Name + ".dll");
    return File.Exists(dll) ? ctx.LoadFromAssemblyPath(dll) : null;
};
var mod = typeof(QingCastCue).Assembly;
Type Fx(string name) => mod.GetType("QING_Traits.AbilityFx" + name, true);
void Check(bool ok, string label) { if (!ok) throw new Exception(label); }
var settings = (Qing_ModSettings)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Qing_ModSettings));
Qing_Mod.Settings = settings;
settings.AdvancedFx = settings.ShowAllFx = true;
settings.FxQuality = 1;
var life = Activator.CreateInstance(Fx("Lifecycle"), Flags, null, new object[]{null}, null);
var tick = Fx("Lifecycle").GetMethod("Tick", Flags).CreateDelegate<Action>(life);
var draw = Fx("Lifecycle").GetMethod("Draw", Flags).CreateDelegate<Action>(life);
for (int i=0; i<100; i++) { tick(); draw(); }
long before = GC.GetAllocatedBytesForCurrentThread();
for (int i=0; i<100000; i++) { tick(); draw(); }
long idle = GC.GetAllocatedBytesForCurrentThread()-before;
Check(idle==0 && Fx("Renderer").GetField("buffer",Flags).GetValue(null)==null, "idle");
var geo = Fx("Geometry");
var g = Activator.CreateInstance(geo);
var reset = geo.GetMethod("Reset",Flags).CreateDelegate<Action<CameraZoomRange>>(g);
var append = geo.GetMethod("Append",Flags).CreateDelegate<Action<QingCastCue,Vector2,Vector2,float,float,float>>(g);
var count = geo.GetProperty("Count",Flags).GetMethod.CreateDelegate<Func<int>>(g);
var cue = new QingCastCue {visual=QingFxVisual.ParticleInward, count=64};
void Paint() => append(cue,default,default,.45f,1f,.25f);
int[] density = [16,32,64,96], budgets = [256,512,1024,1536];
for (int level=0;level<4;level++){
    settings.FxQuality=level;
    reset(CameraZoomRange.Close); Paint();
    Check(count()==4*density[level],"density");
    for (int j=0;j<100;j++) Paint();
    Check(count()==4*budgets[level],"budget");
    reset(CameraZoomRange.Furthest); Paint();
    Check(count()==density[level],"far LOD");
}
settings.FxQuality=-5;
reset(CameraZoomRange.Close); Paint();
Check(count()==128,"invalid quality fallback");
settings.AdvancedFx=false;
reset(CameraZoomRange.Close); Paint();
Check(count()==0,"off");
cue.visual=QingFxVisual.Ring; Paint();
Check(count()>0,"base ring");
settings.AdvancedFx=true;
settings.FxQuality=1;
cue.count=65; cue.visual=QingFxVisual.Shatter;
reset(CameraZoomRange.Close); Paint();
Check(count()==0,"invalid template size");
cue.count=8;
for(int i=(int)QingFxVisual.Flash;i<=(int)QingFxVisual.Rupture;i++){
    cue.visual=(QingFxVisual)i;
    reset(CameraZoomRange.Close); Paint();
    Check(count()>0 && count()<=512*4,"template "+cue.visual);
}
cue.visual=QingFxVisual.Spiral;
before=GC.GetAllocatedBytesForCurrentThread();
for(int i=0;i<10000;i++){reset(CameraZoomRange.Close);Paint();}
long warm=GC.GetAllocatedBytesForCurrentThread()-before;
Check(warm==0,"warm particles");
Fx("Renderer").GetMethod("Begin",Flags).Invoke(null,[CameraZoomRange.Close]);
Fx("Renderer").GetMethod("Release",Flags).Invoke(null,null);
Check(Fx("Renderer").GetField("buffer",Flags).GetValue(null)==null,"release");
Harness.Tests.Run();
Console.WriteLine($"PASS idle x100000 {idle} B, templates x10000 {warm} B, 4 tiers, 13 templates, budget, LOD, ownership, release");

namespace Harness {
class Material {}
class Texture2D { public static Texture2D whiteTexture=new(); }
record struct Color(float r,float g,float b,float a) { public static Color white=>default; }
class ShaderDatabase { public const int MoteGlow=1,Transparent=2; }
class MaterialPool {
    public static int Calls;
    public static Material MatFrom(Texture2D t,int shader,Color c){Calls++;return new();}
}
class AnimationDef { public int durationTicks=20; }
class PawnRenderer {
    public PawnRenderer renderTree=>this;
    public AnimationDef CurAnimation;
    public int animationStartTick;
    public bool HasAnimation=>CurAnimation!=null;
    public void SetAnimation(AnimationDef def){CurAnimation=def;animationStartTick++;}
}
class Actor { public Actor Drawer=>this; public PawnRenderer renderer=new(); }
record struct AbilityFxContext(Actor Caster,int Map,bool Valid);
static class Find { public static int CurrentMap=1; }
static class Log { public static void WarningOnce(string text,int id)=>throw new Exception(text); }
static class Tests {
    public static void Run(){
        var t=new Texture2D();
        Material a=AbilityFxMaterials.Ghost(t,2);
        if(a!=AbilityFxMaterials.Ghost(t,2)||a==AbilityFxMaterials.Ghost(t,1)||MaterialPool.Calls!=2)
            throw new Exception("material keys");
        for(int i=0;i<40;i++) AbilityFxMaterials.Ghost(new Texture2D(),1);
        if(AbilityFxMaterials.Ghost(t,2)!=a) throw new Exception("bounded cache churn");
        AbilityFxMaterials.Clear();
        if(a==AbilityFxMaterials.Ghost(t,2)) throw new Exception("material reset");
        var c=new AbilityFxContext(new(),1,true);
        var r=c.Caster.renderer;
        var def=new AnimationDef();
        AbilityFxAnimation slot=default;
        slot.Start(c with {Map=2},def);
        if(slot.Active) throw new Exception("off-map animation");
        Qing_Mod.Settings.FxQuality=0;
        slot.Start(c,def);
        if(slot.Active)throw new Exception("low tier animation");
        Qing_Mod.Settings.FxQuality=1;
        slot.Start(c,def);
        if(!slot.Active||r.CurAnimation!=def) throw new Exception("start");
        r.SetAnimation(def);
        slot.Stop();
        if(!r.HasAnimation)throw new Exception("takeover");
        slot.Start(c,new AnimationDef());
        if(slot.Active)throw new Exception("busy");
        r.SetAnimation(null);
        slot.Start(c,def);slot.Stop();slot.Stop();
        if(r.HasAnimation)throw new Exception("stop");
        Qing_Mod.Settings.AdvancedFx=false;
        slot.Start(c,def);
        if(slot.Active)throw new Exception("disabled");
    }
}
"""

if __name__ == "__main__":
    refs = [CS / "bin/Release/QING_Traits.dll", *sorted((CS.parent / "参考文档/gamedll_1.7").glob("*.dll"))]
    with TemporaryDirectory() as temp:
        root = Path(temp)
        entries = "".join(f'<Reference Include="{x.stem}"><HintPath>{x}</HintPath></Reference>' for x in refs)
        (root / "Check.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
            '<TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><ImplicitUsings>enable</ImplicitUsings>'
            '</PropertyGroup><ItemGroup>'+entries+'</ItemGroup></Project>', encoding="utf-8")
        classes = [read_source("AbilityFx"+key+"_*.cs").split("namespace QING_Traits;",1)[1]
                   for key in ("Quality","Materials","Animation")]
        (root / "Program.cs").write_text(TEST + "\n#nullable enable\n" + "\n".join(classes) + "\n}", encoding="utf-8")
        game = Path(sys.argv[1]).resolve().parent if len(sys.argv)>1 else Path("D:/SteamLibrary/steamapps/common/RimWorld")
        subprocess.run(["dotnet","run","-c","Release","--",str(game)],cwd=root,check=True)
