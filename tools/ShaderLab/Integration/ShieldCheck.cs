using System;
using System.IO;
using System.Reflection;
using Verse;
using RimWorld;
using UnityEngine;
using QING_Traits;

namespace Qing.Integration;

// 只在快速测试副本运行。直接调用正式渲染入口，避免把实验 Shader 当成成品验证。
public sealed class ShieldCheck : GameComponent
{
    private readonly bool enabled = GenCommandLine.CommandLineArgPassed("QingShieldCheck") &&
        GenCommandLine.CommandLineArgPassed("quicktest") && GenCommandLine.TryGetCommandLineArg("savedatafolder",out _);
    private readonly bool fault = GenCommandLine.CommandLineArgPassed("QingBroken");
    private Pawn actor;
    private Hediff_Shield shield;
    private int frame, warmup;
    public ShieldCheck(Game game) {}
    private bool finished;
    private string Dir => GenFilePaths.SaveDataFolderPath;
    private void LogLine(string line) => File.AppendAllText(Path.Combine(Dir,"check.txt"),frame+" "+line+"\n");
    private void Snap(int n) => ScreenCapture.CaptureScreenshot(Path.Combine(Dir,"proof-"+n+".png"));
    private const BindingFlags Static = BindingFlags.NonPublic|BindingFlags.Static;
    private const BindingFlags Instance = BindingFlags.NonPublic|BindingFlags.Instance;
    private readonly Type fx = typeof(Qing_Mod).Assembly.GetType("QING_Traits.CrystalFx",true);
    private Action begin,end;
    private Func<Hediff_Shield,Vector3,int,float,string,bool> queue;
    private void Assert(bool ok,string message) { if(!ok) throw new InvalidOperationException(message); }

    public override void GameComponentUpdate()
    {
        if (!enabled || finished || Current.ProgramState!=ProgramState.Playing ||
            Find.CurrentMap is not { } map || LongEventHandler.ShouldWaitForEvent || ++warmup<60) return;
        try
        {

            if(actor==null)
            {
                LogLine($"scene {GenTicks.TicksGame} pawns={map.mapPawns.FreeColonistsSpawned.Count}");
                Find.TickManager.Pause();
                foreach(var p in map.mapPawns.FreeColonistsSpawned)
                {
                    if(p.Downed || p.drafter==null) continue;
                    actor=p;
                    break;
                }
                if(actor==null)
                {
                    actor=PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist,Faction.OfPlayer);
                    GenSpawn.Spawn(actor,CellFinder.RandomClosewalkCellNear(map.Center,map,5),map);
                    map.fogGrid.Unfog(actor.Position);
                }
                Find.TickManager.Pause();
                actor.drafter.Drafted=true;
                Find.CameraDriver.SetRootPosAndSize(actor.DrawPos,11);
                shield=(Hediff_Shield)actor.health.AddHediff(DefDatabase<HediffDef>.GetNamed("QING_EnergyShield_RemnantCrystalBarrier"));
                Assert(shield.Props.useCrystalShader && !Qing_Mod.Settings.CustomShaderFx,"bad defaults");
                begin=fx.GetMethod("Begin",Static).CreateDelegate<Action>();
                end=fx.GetMethod("End",Static).CreateDelegate<Action>();
                queue=fx.GetMethod("TryQueue",Static).CreateDelegate<Func<Hediff_Shield,Vector3,int,float,string,bool>>();
                LogLine("added "+shield.Energy);
            }
            frame++;
            // 全新实验配置会自动打开公告和日志，只在专用快速测试中清除遮挡。
            if(frame<=20)
            {
                var windows=Find.WindowStack;
                for(int i=windows.Count-1;i>=0;i--)
                {
                    var window=windows[i];
                    if(window.GetType().Name is "Window_NoticeBoard" or "EditWindow_Log" or "Dialog_MessageBox")
                        window.Close(false);
                }
            }
            var settings=Qing_Mod.Settings;
            if(frame==30) Snap(0);
            if(frame==40) { settings.FxQuality=3; settings.CustomShaderFx=true; }
            if(frame==350)
            {
                var program=fx.GetField("Program",Static).GetValue(null);
                bool ready=(bool)program.GetType().GetProperty("Ready",Instance).GetValue(program);
                bool failed=(bool)program.GetType().GetField("failed",Instance).GetValue(program);
                LogLine($"ready={ready} failed={failed}");
                Assert(fault ? failed&&!ready : ready&&!failed,"unexpected shader status");
                Snap(1);
            }
            if(frame==380)
            {
                float hp=actor.health.hediffSet.GetPartHealth(actor.RaceProps.body.corePart);
                float energy=shield.Energy;
                var result=actor.TakeDamage(new DamageInfo(DamageDefOf.Blunt,4,10,90,null,actor.RaceProps.body.corePart));
                int hit=(int)typeof(Hediff_Shield).GetField("VisualHitTick",Instance).GetValue(shield);
                LogLine($"absorbed {energy}->{shield.Energy} injury={result.totalDamageDealt} hit={hit} now={GenTicks.TicksGame}");
                Assert(hit==GenTicks.TicksGame && shield.Energy<energy && hp==actor.health.hediffSet.GetPartHealth(actor.RaceProps.body.corePart),"full absorb");
            }
            if(frame==390) Snap(2);
            if(frame==410) settings.FxQuality=0;
            if(frame==430) Snap(3);
            if(frame==450) settings.FxQuality=3;
            if(!fault && frame>=470 && frame<=570)
            {
                long start=GC.GetAllocatedBytesForCurrentThread();
                begin();
                for(int i=0;i<48;i++)
                {
                    var pos=actor.DrawPos+new Vector3((i%8-3.5f)*2.4f+(frame>=540?.4f:0),0,(i/8-2.5f)*2.4f);
                    Assert(queue(shield,pos,GenTicks.TicksGame,.5f+i*.01f,shield.Props.shieldGraphicPath),"queue");
                }
                end();
                long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
                if(frame is 510 or 540 or 560) LogLine("batch bytes="+bytes);
                if(frame==525) Snap(4);
            }
            if(frame==600)
            {
                float damage=shield.Energy*shield.Props.damageAbsorbFactor+2;
                bool ok=shield.TryAbsorbDamage(new DamageInfo(DamageDefOf.Blunt,damage,10,270),ref damage);
                LogLine($"partial remaining={damage} energy={shield.Energy}");
                Assert(ok && MathF.Abs(damage-2)<.001f && shield.Energy==0,"partial absorb");
            }
            if(frame==620) Snap(5);
            if(frame>=675) { finished=true; LogLine("done"); Application.Quit(); }
        }
        catch(Exception ex) { finished=true; LogLine(ex.ToString()); Application.Quit(1); }
    }
}
