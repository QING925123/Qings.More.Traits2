using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using RimWorld;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Collections;
using Verse;

namespace Qing.ShaderLab;

// 仅观察已经结算的伤害，不改写原版吸收、护甲和伤势。
public sealed class HitObserver : Hediff
{
    internal int Hits;
    internal float Amount, Angle;
    internal int HitTick;
    public override void Notify_PawnPostApplyDamage(DamageInfo info,float totalDamageDealt)
    {
        base.Notify_PawnPostApplyDamage(info,totalDamageDealt);
        if(totalDamageDealt<=0) return;
        Hits++;
        Amount=totalDamageDealt;
        Angle=info.Angle;
        HitTick=Find.TickManager.TicksGame;
    }
}

public sealed partial class ShaderLabMap
{
    private readonly bool batching=GenCommandLine.CommandLineArgPassed("QingBatch");
    private readonly bool fault=GenCommandLine.CommandLineArgPassed("QingBatchFault");
    private Material combined, ring;
    private bool safeRing;
    private Mesh dynamicMesh;
    private HitObserver observer;
    private int hitStage;
    private const int Limit=2048;
    [StructLayout(LayoutKind.Sequential)]
    private struct Corner { public Vector3 Pos; public Color Data; public Vector2 Uv; }
    private Corner[] corners;
    private ushort[] order;
    private static readonly VertexAttributeDescriptor[] Format =
    [
        new(VertexAttribute.Position,VertexAttributeFormat.Float32,3),
        new(VertexAttribute.Color,VertexAttributeFormat.Float32,4),
        new(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,2)
    ];

    private void PrepareBatch()
    {
        var texture=new Texture2D(64,64,TextureFormat.RGBA32,false);
        var pixels=new Color[4096];
        for(int i=0;i<pixels.Length;i++)
        {
            float x=i%64-31.5f,y=i/64-31.5f;
            pixels[i]=new Color(.25f,.9f,1f,Math.Clamp(2.1f-MathF.Abs(MathF.Sqrt(x*x+y*y)-27),0,1));
        }
        texture.SetPixels(pixels);
        texture.Apply(false);
        ring=MaterialPool.MatFrom(texture,ShaderDatabase.Transparent,Color.white);
        var type=DefDatabase<ShaderTypeDef>.GetNamedSilentFail("QING_CrystalBatchType");
        if(type?.Shader==null) { safeRing=true; Report("missing batch definition"); return; }
        combined=MaterialPool.MatFrom(texture,type.Shader,Color.white);
        dynamicMesh=new Mesh();
        dynamicMesh.MarkDynamic();
        corners=new Corner[4*Limit];
        order=new ushort[6*Limit];
        for(int i=0,j=0;i<4*Limit;i+=4)
        {
            order[j++]=(ushort)i; order[j++]=(ushort)(i+1); order[j++]=(ushort)(i+2);
            order[j++]=(ushort)i; order[j++]=(ushort)(i+2); order[j++]=(ushort)(i+3);
        }
    }

    private void Quad(int i,Vector3 pos,float diameter,Color data)
    {
        float h=diameter*.5f;
        int k=i*4;
        corners[k++]=new Corner{Pos=pos+new Vector3(-h,0,-h),Data=data,Uv=new Vector2(0,0)};
        corners[k++]=new Corner{Pos=pos+new Vector3(-h,0,h),Data=data,Uv=new Vector2(0,1)};
        corners[k++]=new Corner{Pos=pos+new Vector3(h,0,h),Data=data,Uv=new Vector2(1,1)};
        corners[k]=new Corner{Pos=pos+new Vector3(h,0,-h),Data=data,Uv=new Vector2(1,0)};
    }

    // 一帧只提交一次此网格。容量外的组由调用方改走逐盾路径，禁止截断。
    private void Flush(int count,Vector3 center,float t)
    {
        var data=Mesh.AllocateWritableMeshData(1);
        try
        {
            var part=data[0];
            part.SetVertexBufferParams(count*4,Format);
            part.SetIndexBufferParams(count*6,IndexFormat.UInt16);
            NativeArray<Corner>.Copy(corners,0,part.GetVertexData<Corner>(),0,count*4);
            NativeArray<ushort>.Copy(order,part.GetIndexData<ushort>(),count*6);
            part.subMeshCount=1;
            part.SetSubMesh(0,new SubMeshDescriptor(0,count*6){vertexCount=count*4});
            Mesh.ApplyAndDisposeWritableMeshData(data,dynamicMesh);
        }
        catch { data.Dispose(); throw; }
        dynamicMesh.bounds=new Bounds(center,new Vector3(100,4,100));
        SetCommon(t);
        Graphics.DrawMesh(dynamicMesh,Matrix4x4.identity,combined,0,null,0,block);
    }

    private void SetCommon(float t)
    {
        block.Clear();
        block.SetColor("_Color",Color.white);
        block.SetFloat("_Energy",1);
        block.SetFloat("_QingTime",t);
        block.SetFloat("_Dissolve",0);
        block.SetFloat("_Intensity",1);
    }

    private void DrawSet(Vector3 center,int count,bool merge,float t)
    {
        merge=merge && !safeRing && combined!=null && count<=Limit;
        for(int i=0;i<count;i++)
        {
            int j=i*197%512;
            float off=(i/512)*.12f;
            Vector3 pos=center+new Vector3(((j%32)-15.5f+off)*.93f,0,((j/32)-7.5f+off)*1.14f);
            float seed=(i%31)/31f, age=t+seed;
            age-=MathF.Floor(age);
            float x=i%2==0 ? .56f : -.56f;
            if(safeRing)
            {
                Graphics.DrawMesh(MeshPool.plane10,Matrix4x4.TRS(pos,Quaternion.identity,
                    new Vector3(Diameter,1,Diameter)),ring,0,null,0,(MaterialPropertyBlock)null);
            }
            else if(merge) Quad(i,pos,Diameter,new Color(.5f+.5f*x,.73f,age,seed));
            else
            {
                SetCommon(t);
                block.SetFloat("_Seed",seed);
                block.SetFloat("_Progress",age);
                block.SetFloat("_HitStrength",(1-age)*(1-age));
                block.SetVector("_HitPosition",new Vector4(x,.46f,0,0));
                Graphics.DrawMesh(MeshPool.plane10,Matrix4x4.TRS(pos,Quaternion.identity,
                    new Vector3(Diameter,1,Diameter)),material,0,null,0,block);
            }
        }
        if(merge) Flush(count,center,t);
    }

    private void Snap(int index) =>
        ScreenCapture.CaptureScreenshot(Path.Combine(folder,$"batch-{index}.png"));

    private void RunBatch(Vector3 center)
    {
        long now=Stopwatch.GetTimestamp();
        if(frame==1)
        {
            PrepareBatch();
            Find.CameraDriver.SetRootSize(11);
            metrics.AppendLine("pass,count,mode,frameMs,submitMs,bytes");
        }
        // 故障注入时由外部监视器识别引擎日志，不依赖 Shader.name 判断编译结果。
        if(fault)
        {
            // 先等预热结果。未收到信号时不提交自定义绘制，避免将洋红错误材质提交给地图。
            if(endFrame==0 && (frame==1 || frame%10==0) && File.Exists(Path.Combine(folder,"batch.failed")))
            {
                safeRing=true;
                combined=null;
                Report("compile failure latched");
                endFrame=frame+140;
            }
            if(safeRing) DrawSet(center,32,true,.1f);
            if(endFrame>0 && frame==endFrame-60) Snap(0);
            if(endFrame>0 && frame>=endFrame) { Report("fallback done"); finished=true; Application.Quit(); }
            if(frame>=600) throw new InvalidOperationException("无编译故障信号");
            return;
        }
        if(safeRing) throw new InvalidOperationException("基准测试缺失合批程序");
        if(frame<=180)
        {
            // 固定时间，依次对照稀疏、重叠、超出容量三个场景。
            int pair=(frame-1)/60;
            DrawSet(center,pair==0 ? 32 : pair==1 ? 512 : Limit+1,(frame-1)%60>=30,.13f);
            if(frame%30==20) Snap(frame/30);
            return;
        }
        const int span=131,total=16*span;
        int n=frame-181;
        if(n>=total)
        {
            if(n==total)
            {
                File.WriteAllText(Path.Combine(folder,"batch.csv"),metrics.ToString());
                startTick=Find.TickManager.TicksGame;
                Find.TickManager.CurTimeSpeed=TimeSpeed.Normal;
            }
            DamageScene();
            return;
        }
        int group=n/span, step=n%span, pass=group/8;
        int count=Counts[1+group%8/2];
        bool merge=group%2!=pass;
        if(step>30)
        {
            double k=1000.0/Stopwatch.Frequency;
            metrics.AppendLine(FormattableString.Invariant($"{pass},{count},{(merge?"batch":"single")},{(now-last)*k:F5},{submit*k:F5},{allocated}"));
        }
        last=now;
        long mem=GC.GetAllocatedBytesForCurrentThread();
        long before=Stopwatch.GetTimestamp();
        DrawSet(center,count,merge,step/60f);
        submit=Stopwatch.GetTimestamp()-before;
        allocated=GC.GetAllocatedBytesForCurrentThread()-mem;
    }

    private void DamageScene()
    {
        int tick=Find.TickManager.TicksGame;
        if(endFrame>0)
        {
            if(frame>=endFrame) { Report("batch done"); finished=true; Application.Quit(); }
            return;
        }
        if(tick-startTick>750) throw new InvalidOperationException("受击实验超时");
        if(actor==null)
        {
            Find.TickManager.CurTimeSpeed=TimeSpeed.Normal;
            if(tick-startTick<180) return;
            foreach(var pawn in map.mapPawns.FreeColonistsSpawned)
            {
                if(pawn.Downed || pawn.Dead) continue;
                actor=pawn;
                observer=(HitObserver)actor.health.AddHediff(DefDatabase<HediffDef>.GetNamed("QING_LabHit"));
                startTick=tick;
                break;
            }
            return;
        }
        if(!actor.Spawned || actor.Map!=map) throw new InvalidOperationException("角色离场");
        var pos=actor.DrawPos;
        Find.CameraDriver.SetRootPosAndSize(pos,11);
        pos.y=AltitudeLayer.MoteOverhead.AltitudeFor();
        int elapsed=tick-startTick;
        if(hitStage<2 && elapsed>=30+hitStage*80)
        {
            float angle=hitStage==0 ? 90 : 270;
            var part=actor.RaceProps.body.corePart;
            float hp=actor.health.hediffSet.GetPartHealth(part);
            var result=actor.TakeDamage(new DamageInfo(DamageDefOf.Blunt,2,10,angle,null,part));
            float after=actor.health.hediffSet.GetPartHealth(part);
            Report(FormattableString.Invariant($"damage angle={angle} result={result.totalDamageDealt} hp={hp}->{after} callbacks={observer.Hits} amount={observer.Amount} incoming={observer.Angle}"));
            if(observer.Hits!=hitStage+1 || observer.Amount<=0 || after>=hp || observer.Angle!=angle)
                throw new InvalidOperationException("受击结果不一致");
            hitStage++;
        }
        float age=observer.Hits==0 ? 1 : Math.Clamp((tick-observer.HitTick)/60f,0,1);
        float rad=observer.Angle*MathF.PI/180f;
        Quad(0,pos,5,new Color(.5f-.33f*MathF.Sin(rad),.5f-.33f*MathF.Cos(rad),age,.2f));
        Flush(1,pos,elapsed/60f);
        if(shot==0 && elapsed>=20) Snap(6+shot++);
        if(shot==1 && hitStage==1 && age>=.05f) Snap(6+shot++);
        if(shot==2 && hitStage==2 && age>=.05f) Snap(6+shot++);
        if(shot==3 && age>=1) { Snap(9); endFrame=frame+40; }
    }
}
