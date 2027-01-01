using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Qing.ShaderLab;

public sealed partial class ShaderLabMap
{
    private readonly bool stress = GenCommandLine.CommandLineArgPassed("QingStressShield");
    private Material lite;
    private const float Diameter = 2.4f;
    private static readonly float[] Sizes = [11,24,55];
    private static readonly int[] Counts = [0,32,128,512,2048];
    private readonly StringBuilder metrics = new();
    private readonly StringBuilder track = new();
    private long last, submit, allocated;
    private Pawn actor;
    private int startTick, shot, endFrame, zoomFrame;
    private Vector3 origin;

    // 画面直径决定细节。0 全效果，1 扫光，2 轮廓。
    private static int Level(float px) => px>=64 ? 0 : px>=30 ? 1 : 2;

    private void Shield(Vector3 pos,int lod,float t,float seed)
    {
        pos.y=AltitudeLayer.MoteOverhead.AltitudeFor();
        float age=t+seed;
        age-=MathF.Floor(age);
        block.Clear();
        block.SetColor("_Color",Color.white);
        block.SetFloat("_Energy",1);
        block.SetFloat("_Progress",age);
        block.SetFloat("_QingTime",t);
        block.SetVector("_HitPosition",new Vector4(.56f,.46f,0,0));
        block.SetFloat("_HitStrength",(1-age)*(1-age));
        block.SetFloat("_Dissolve",0);
        block.SetFloat("_Intensity",lod==2 ? 0 : 1);
        block.SetFloat("_Seed",seed);
        Graphics.DrawMesh(MeshPool.plane10,Matrix4x4.TRS(pos,Quaternion.identity,
            new Vector3(Diameter,1,Diameter)),lod==0 ? material : lite,0,null,0,block);
    }

    // 每组前 30 帧预热，随后记录前一帧的间隔与提交成本。相反顺序重复一遍。
    private void RunStress(Vector3 center)
    {
        long now=Stopwatch.GetTimestamp();
        const int span=131, total=3*2*9*span;
        if(frame==1)
        {
            metrics.AppendLine("zoom,pass,count,mode,lod,px,frameMs,submitMs,bytes");
            track.AppendLine("tick,x,z,lod,px,shot");
        }
        if(frame>total)
        {
            if(frame==total+1)
            {
                File.WriteAllText(Path.Combine(folder,"stress.csv"),metrics.ToString());
                Find.TickManager.CurTimeSpeed=TimeSpeed.Normal;
                startTick=Find.TickManager.TicksGame;
                Report("follow start");
            }
            Follow();
            return;
        }
        int group=(frame-1)/span, step=(frame-1)%span;
        int zoom=group/18, pass=group/9%2, slot=group%9;
        if(step==0) Find.CameraDriver.SetRootSize(Sizes[zoom]);
        int count=Counts[(slot+1)/2];
        bool auto=slot>0 && slot%2==pass;
        float px=Diameter*Screen.height/(2*Find.CameraDriver.RootSize);
        int lod=auto ? Level(px) : 0;
        if(step>30)
        {
            string mode=count==0 ? "base" : auto ? "auto" : "full";
            double factor=1000.0/Stopwatch.Frequency;
            metrics.AppendLine(FormattableString.Invariant($"{zoom},{pass},{count},{mode},{lod},{px:F2},{(now-last)*factor:F5},{submit*factor:F5},{allocated}"));
        }
        last=now;
        float width=Find.CameraDriver.RootSize*2.7f;
        long mem=GC.GetAllocatedBytesForCurrentThread();
        long begin=Stopwatch.GetTimestamp();
        for(int i=0;i<count;i++)
        {
            // 互质步长打散提交位置，避免小样本全部挤在视野顶部。
            int j=i*197%512;
            float offset=(i/512)*0.12f;
            var pos=center+new Vector3(((j%32)-15.5f+offset)*width/32,0,((j/32)-7.5f+offset)*width/26);
            Shield(pos,lod,step/60f,i*.037f);
        }
        submit=Stopwatch.GetTimestamp()-begin;
        allocated=GC.GetAllocatedBytesForCurrentThread()-mem;
    }

    // 仅在独立快速测试地图下发一次移动任务，镜头固定在路线中点。
    private void Follow()
    {
        int tick=Find.TickManager.TicksGame;
        if(endFrame>0)
        {
            if(frame>=endFrame)
            {
                File.WriteAllText(Path.Combine(folder,"follow.csv"),track.ToString());
                Report("stress done");
                finished=true;
                Application.Quit();
            }
            return;
        }
        if(tick-startTick>1200) throw new InvalidOperationException("跟随超时");
        if(actor==null)
        {
            Find.TickManager.CurTimeSpeed=TimeSpeed.Normal;
            if(tick-startTick<180) return;
            foreach(var pawn in map.mapPawns.FreeColonistsSpawned)
            {
                if(pawn.Downed || pawn.Dead) continue;
                foreach(int dx in new[]{18,-18,16,-16})
                {
                    var goal=pawn.Position+new IntVec3(dx,0,0);
                    if(!goal.InBounds(map) || !goal.Standable(map) ||
                        !pawn.CanReach(goal,PathEndMode.OnCell,Danger.Deadly)) continue;
                    if(!pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto,goal))) continue;
                    actor=pawn;
                    origin=actor.DrawPos;
                    Find.CameraDriver.SetRootPosAndSize(origin+new Vector3(dx*.5f,0,0),Sizes[0]);
                    Report($"ordered {dx}");
                    return;
                }
            }
            return;
        }
        if(!actor.Spawned || actor.Map!=map) throw new InvalidOperationException("角色离场");
        // 截图在渲染阶段才读取相机，隔几帧再缩放，避免截图用新镜头却沿用旧材质。
        if(frame==zoomFrame) Find.CameraDriver.SetRootSize(Sizes[shot/2]);
        var pos=actor.DrawPos;
        float px=Diameter*Screen.height/(2*Find.CameraDriver.RootSize);
        int lod=Level(px);
        Shield(pos,lod,tick/60f,0);
        int capture=-1;
        if(shot<6 && MathF.Abs(pos.x-origin.x)>=1+shot*2.5f && lod==shot/2)
        {
            capture=shot++;
            ScreenCapture.CaptureScreenshot(Path.Combine(folder,$"follow-{capture}.png"));
            if(shot==6) endFrame=frame+40;
        }
        track.AppendLine(FormattableString.Invariant($"{tick},{pos.x:F4},{pos.z:F4},{lod},{px:F2},{capture}"));
        if(capture is 1 or 3) zoomFrame=frame+4;
    }
}
