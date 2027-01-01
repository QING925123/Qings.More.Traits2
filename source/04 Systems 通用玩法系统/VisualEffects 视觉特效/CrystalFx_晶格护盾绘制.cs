#nullable enable
using System;
using System.Runtime.InteropServices;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Verse;

namespace QING_Traits;

/// <summary>复用原有可见性筛选。小组逐盾提交，大组共用网格，时间推进不使网格失效。</summary>
internal static class CrystalFx
{
    private const int Threshold = 32, Limit = 2048;
    private const float Size = 1.72f;
    private static readonly ShaderFx Program = new("QING_FxCrystalShield");
    private static Material? material;
    private static MaterialPropertyBlock? block;
    private static int count, detail, tick, meshFrame = -1;
    private static bool checkedFrame;
    private static Item[] items = [];
    private static Batch? batch;
    private readonly record struct Item(Vector3 Position, Vector4 State, string Path);

    internal static void Begin()
    {
        count = 0;
        checkedFrame = false;
    }

    private static bool Enabled()
    {
        if (Qing_Mod.Settings is not { CustomShaderFx:true, ShowPassiveFx:true }) return false;
        var quality = AbilityFxQuality.Current;
        if (!quality.Advanced || quality.Level == 0 || Find.CameraDriver == null) return false;
        detail = ShaderFx.Detail(quality.Level, Size * Screen.height / (2f * Find.CameraDriver.RootSize));
        if (detail < 0) return false;
        material = Program.Resolve();
        return material != null;
    }

    internal static bool TryQueue(Hediff_Shield shield, Vector3 pos, int now, float energy, string path)
    {
        if (!checkedFrame)
        {
            checkedFrame = true;
            material = null;
            tick = now;
            if (!Enabled()) return false;
        }
        if (material == null || count == Limit || !float.IsFinite(energy)) return false;
        if (items.Length == count) Array.Resize(ref items, Math.Max(Threshold, count * 2));

        var state = new Vector4(0, 0, -1, Mathf.Clamp01(energy));
        int hit = shield.VisualHitTick;
        if (hit >= 0 && (uint)(now - hit) < 60)
        {
            state.z = hit & 65535;
            float angle = shield.VisualHitAngle;
            if (angle >= 0 && float.IsFinite(angle))
            {
                float radians = angle * (MathF.PI / 180f);
                state.x = -.66f * MathF.Sin(radians);
                state.y = -.66f * MathF.Cos(radians);
            }
        }
        items[count++] = new Item(pos, state, path);
        return true;
    }

    internal static void End()
    {
        if (count == 0) return;
        using var submit = PerfMonitor.Measure(PerfModule.ShieldSubmit);
        int sent = 0;
        try
        {
            block ??= new MaterialPropertyBlock();
            block.Clear();
            block.SetFloat("_Tick", tick & 65535);
            block.SetFloat("_Seconds", (tick % 216000) / 60f);
            block.SetFloat("_Detail", detail);
            // 同帧第二张地图不能覆盖前一张地图已经提交的网格。
            if (count >= Threshold && meshFrame != Time.frameCount)
            {
                batch ??= new Batch();
                batch.Update();
                block.SetFloat("_Batched", 1);
                meshFrame = Time.frameCount;
                Graphics.DrawMesh(batch.Mesh, Matrix4x4.identity, material!, 0, null, 0, block);
                sent = count;
                PerfMonitor.Add(PerfCounter.ShieldDraw);
                return;
            }
            block.SetFloat("_Batched", 0);
            while (sent < count)
            {
                ref readonly var item = ref items[sent];
                block.SetVector("_State", item.State);
                var matrix = Matrix4x4.TRS(item.Position + new Vector3(0,.2f,0), Quaternion.identity, new Vector3(Size,1,Size));
                Graphics.DrawMesh(MeshPool.plane10, matrix, material!, 0, null, 0, block);
                sent++;
                PerfMonitor.Add(PerfCounter.ShieldDraw);
            }
        }
        catch (Exception ex)
        {
            Program.Disable(ex);
            for (; sent < count; sent++)
            {
                ref readonly var item = ref items[sent];
                ShieldRendererPatch.RenderOriginal(item.Path, item.Position, tick, item.State.w);
            }
        }
        finally { count = 0; }
    }

    internal static void Release()
    {
        if (batch?.Mesh != null) UnityEngine.Object.Destroy(batch.Mesh);
        batch = null;
        block = null;
        material = null;
        items = [];
        meshFrame = -1;
        Begin();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Vertex { public Vector3 Pos; public Color Data; public Vector2 Uv; }

    private sealed class Batch
    {
        internal readonly Mesh Mesh = new() { name = "QING crystal shields" };
        private readonly VertexAttributeDescriptor[] layout =
        [
            new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
            new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2)
        ];
        private Item[] uploaded = [];
        private int length;

        internal Batch() => Mesh.MarkDynamic();

        internal void Update()
        {
            // 精确比较。Unity 的向量 == 有容差，可能漏掉小幅移动。
            if (length == count && items.AsSpan(0,count).SequenceEqual(uploaded.AsSpan(0,count))) return;
            length = 0;
            if (uploaded.Length < count) uploaded = new Item[items.Length];
            var data = UnityEngine.Mesh.AllocateWritableMeshData(1);
            Vector3 min = items[0].Position, max = min;
            try
            {
                var part = data[0];
                part.SetVertexBufferParams(count*4, layout);
                part.SetIndexBufferParams(count*6, IndexFormat.UInt16);
                var vertices = part.GetVertexData<Vertex>();
                var indices = part.GetIndexData<ushort>();
                const float h = Size/2;
                for (int i=0, j=0; i<count; i++)
                {
                    var p = items[i].Position;
                    min = Vector3.Min(min,p);
                    max = Vector3.Max(max,p);
                    var s = items[i].State;
                    var c = new Color(s.x,s.y,s.z,s.w);
                    int k = i*4;
                    vertices[k] = new Vertex { Pos=p+new Vector3(-h,.2f,-h), Data=c, Uv=new Vector2(0,0) };
                    vertices[k+1] = new Vertex { Pos=p+new Vector3(-h,.2f,h), Data=c, Uv=new Vector2(0,1) };
                    vertices[k+2] = new Vertex { Pos=p+new Vector3(h,.2f,h), Data=c, Uv=new Vector2(1,1) };
                    vertices[k+3] = new Vertex { Pos=p+new Vector3(h,.2f,-h), Data=c, Uv=new Vector2(1,0) };
                    indices[j++] = (ushort)k;
                    indices[j++] = (ushort)(k+1);
                    indices[j++] = (ushort)(k+2);
                    indices[j++] = (ushort)k;
                    indices[j++] = (ushort)(k+2);
                    indices[j++] = (ushort)(k+3);
                }
                part.subMeshCount = 1;
                part.SetSubMesh(0,new SubMeshDescriptor(0,count*6) { vertexCount=count*4 });
                UnityEngine.Mesh.ApplyAndDisposeWritableMeshData(data, Mesh);
            }
            catch { data.Dispose(); throw; }
            Mesh.bounds = new Bounds((min+max)*.5f, max-min+new Vector3(Size,1,Size));
            Array.Copy(items,uploaded,count);
            length = count;
            PerfMonitor.Add(PerfCounter.FxUploads);
            PerfMonitor.Add(PerfCounter.FxVertices, count*4);
        }
    }
}
