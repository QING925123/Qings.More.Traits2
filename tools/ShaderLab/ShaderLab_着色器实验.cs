using System;
using System.IO;
using UnityEngine;
using Verse;

namespace Qing.ShaderLab;

// 仅独立快速测试存档工作。普通地图不暂停、不截图、不退出。
public sealed partial class ShaderLabMap(Map map) : MapComponent(map)
{
    private readonly bool enabled = GenCommandLine.CommandLineArgPassed("QingShaderLab") &&
        GenCommandLine.CommandLineArgPassed("quicktest") && GenCommandLine.TryGetCommandLineArg("savedatafolder", out _);
    private readonly bool crystal = GenCommandLine.CommandLineArgPassed("QingCrystal");
    private Material material, baseline;
    private MaterialPropertyBlock block;
    private int frame;
    private bool finished;
    private string folder;
    private void Report(string message) =>
        File.AppendAllText(Path.Combine(folder, "lab.txt"), $"{DateTime.UtcNow:O} {frame} {message}\n");

    public override void MapComponentUpdate()
    {
        if (!enabled || finished || Find.CurrentMap != map || Find.CameraDriver == null) return;
        try
        {
            if (++frame == 1)
            {
                folder = GenFilePaths.SaveDataFolderPath;
                Find.TickManager.Pause();
                Report("scene");
                var type = DefDatabase<ShaderTypeDef>.GetNamed((crystal || stress || batching) ? "QING_CrystalType" : "QING_LabType");
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                texture.SetPixels([Color.red, Color.green, Color.blue, Color.yellow]);
                texture.Apply(false);
                baseline = MaterialPool.MatFrom(texture, ShaderDatabase.Transparent, Color.white);
                material = MaterialPool.MatFrom(texture, type.Shader, Color.white);
                if (stress) lite = MaterialPool.MatFrom(texture, DefDatabase<ShaderTypeDef>.GetNamed("QING_CrystalLiteType").Shader, Color.white);
                block = new MaterialPropertyBlock();
                Report($"registered={DefDatabase<ShaderDef>.GetNamedSilentFail((crystal || stress || batching) ? "QING_Crystal" : "QING_LabProbe") != null} shader={type.Shader.name}");
            }
            var center = Find.CameraDriver.MapPosition.ToVector3Shifted();
            center.y = AltitudeLayer.MoteOverhead.AltitudeFor();
            if (batching) { RunBatch(center); return; }
            if (stress) { RunStress(center); return; }
            float size = Math.Clamp(Find.CameraDriver.CurrentViewRect.Width / 6f, 3f, 12f);
            if (crystal)
            {
                DrawCrystal(center,size);
                return;
            }
            var scale = new Vector3(size,1f,size);
            // 同帧复用同一属性块，第二张图循环换色，验证提交时是否独立取值。
            for (int i=0;i<3;i++)
            {
                var pos = center + new Vector3((i-1)*size*1.08f,0f,0f);
                int k = (i + (frame >= 100 ? 1 : 0))%3;
                float r = k==0 ? 1 : 0, g = k==1 ? 1 : 0, b = k==2 ? 1 : 0;
                block.Clear();
                block.SetColor("_Color",new Color(r,g,b,1));
                // 末次采样分别缩放各通道，避免相同的开关值掩盖字段接错。
                bool graded = frame >= 250;
                block.SetFloat("_Energy",graded ? r*.10f : r);
                block.SetFloat("_Progress",graded ? g*.20f : g);
                block.SetFloat("_QingTime",graded ? b*.30f : b);
                block.SetVector("_HitPosition",new Vector4(graded ? g*.40f : g,graded ? b*.50f : b,0,0));
                block.SetFloat("_HitStrength",graded ? r*.60f : r);
                block.SetFloat("_Dissolve",graded ? b*.70f : b);
                block.SetFloat("_Intensity",graded ? r*.80f : r);
                block.SetFloat("_Seed",graded ? g*.90f : g);
                Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(pos, Quaternion.identity,scale),material,0,null,0,block);
            }
            // 原版材质作独立 UV 对照。
            Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(center+new Vector3(0,0,size*.72f),
                Quaternion.identity,scale*.32f),baseline,0,null,0,(MaterialPropertyBlock)null);
            if (frame is 60 or 145 or 360)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(folder, $"scene-{frame}.png"));
                Report("capture");
            }
            if (frame==70 && GenCommandLine.CommandLineArgPassed("WatchShaders"))
            {
                // 只写由启动脚本创建且带专用标记的临时实验副本。
                var shader = Path.Combine(GenFilePaths.ModsFolderPath,"QING_ShaderLab","1.7","Shaders","Map","QING_LabProbe.frag.glsl");
                if (File.Exists(Path.Combine(folder,"watch.flag")) && File.Exists(shader))
                {
                    File.WriteAllText(shader, File.ReadAllText(shader).Replace("vec3(1.0, 0.0, 0.8)","vec3(0.0, 1.0, 1.0)"));
                    Report("watch edit");
                }
            }
            if (frame>=415) { finished=true; Report("done"); Application.Quit(); }
        }
        catch(Exception ex)
        {
            finished=true;
            if(folder!=null) Report(ex.ToString());
            Application.Quit(1);
        }
    }

    // 固定时间步，暂停地图后仍能重复采集同一段演示。正式接入时改由护盾事件和游戏时钟驱动。
    private void DrawCrystal(Vector3 center,float size)
    {
        for (int i=0;i<3;i++)
        {
            int step = (frame+120+i*39)%120;
            float t = step/24f;
            float energy = Math.Clamp(t/1.05f,0f,1f);
            float dissolve = Math.Clamp((t-3.75f)/1.05f,0f,1f);
            if (energy<=0 || dissolve>=1) continue;
            bool second = step>=68;
            float age = Math.Clamp((step-(second ? 68 : 36))/24f,0f,1f);
            float hit = step<36 ? 0 : (1-age)*(1-age);
            var pos = center + new Vector3(i==0 ? 0 : (i==1 ? -1.55f : 1.55f)*size,0,0);
            float diameter = size*(i==0 ? 2.15f : i==1 ? .64f : .32f);
            block.Clear();
            block.SetColor("_Color",Color.white);
            block.SetFloat("_Energy",energy);
            block.SetFloat("_Progress",age);
            block.SetFloat("_QingTime",t);
            block.SetVector("_HitPosition",second ? new Vector4(-.62f,-.36f,0,0) : new Vector4(.56f,.46f,0,0));
            block.SetFloat("_HitStrength",hit);
            block.SetFloat("_Dissolve",dissolve);
            block.SetFloat("_Intensity",1f);
            block.SetFloat("_Seed",.27f*i);
            Graphics.DrawMesh(MeshPool.plane10,Matrix4x4.TRS(pos,Quaternion.identity,
                new Vector3(diameter,1,diameter)),material,0,null,0,block);
        }
        if (frame>=120 && frame<240)
            ScreenCapture.CaptureScreenshot(Path.Combine(folder,$"crystal-{frame-120:D3}.png"));
        if (frame>=275) { finished=true; Report("crystal done"); Application.Quit(); }
    }
}
