#nullable enable
using System;
using System.Runtime.InteropServices;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Verse;
using RimWorld;

namespace QING_Traits;

/// <summary>
/// 当前地图共用一份无地图引用的绘制缓冲。只在主线程绘制，地图切换时重新填充。
/// MoteGlow 使用顶点色，白色纹理允许不同技能共用同一材质。
/// </summary>
[StaticConstructorOnStartup]
internal static class AbilityFxRenderer
{
    private static readonly VertexAttributeDescriptor[] Layout =
    [
        new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
        new(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4)
    ];

    private static AbilityFxGeometry? buffer;
    private static AbilityFxGeometry Geometry => buffer ??= new AbilityFxGeometry();
    // 同一帧内不能覆盖已经提交的 Mesh。每批独立保留顶点快照，暂停时跳过重复上传。
    private sealed class Batch
    {
        internal readonly AbilityFxGeometry.Vertex[] Uploaded = new AbilityFxGeometry.Vertex[AbilityFxGeometry.BatchVertices];
        internal int UploadedCount;
        internal Mesh? Mesh;
    }

    private static readonly Batch?[] Batches = new Batch[AbilityFxGeometry.MaxBatches];

    // 所有批次从局部顶点 0 起算。拓扑只生成一次，尾批只复制需要的前缀。
    private static ushort[]? indices;
    private static ushort[] QuadIndices => indices ??= CreateQuadIndices();

    // 网格是模组独占的渲染资源。地图之间可复用，换档时在加载完成后统一释放。
    internal static void Release()
    {
        AbilityFxMaterials.Clear();
        CrystalFx.Release();
        buffer = null;
        indices = null;
        for (int i = 0; i < Batches.Length; i++)
        {
            var mesh = Batches[i]?.Mesh;
            Batches[i] = null;
            if (mesh != null) UnityEngine.Object.Destroy(mesh);
        }
    }

    private static ushort[] CreateQuadIndices()
    {
        var indices = new ushort[AbilityFxGeometry.BatchVertices / 4 * 6];
        for (int i = 0, j = 0; i < AbilityFxGeometry.BatchVertices; i += 4)
        {
            indices[j++] = (ushort)i;
            indices[j++] = (ushort)(i + 1);
            indices[j++] = (ushort)(i + 2);
            indices[j++] = (ushort)i;
            indices[j++] = (ushort)(i + 2);
            indices[j++] = (ushort)(i + 3);
        }
        return indices;
    }

    internal static AbilityFxGeometry Begin(CameraZoomRange zoom)
    {
        Geometry.Reset(zoom);
        return Geometry;
    }

    internal static void Append(in AbilityFxContext context, QingCastCue cue, float progress,
        float alpha, float seconds, CellRect view)
    {
        if (context.Target.Thing is Pawn target &&
            (target.Position.Fogged(context.Map) || target.IsPsychologicallyInvisible())) return;
        Vector3 from = context.Caster.DrawPos;
        Vector3 to = cue.caster || !context.Target.IsValid ? from :
            context.Target.Thing?.DrawPos ?? context.Target.Cell.ToVector3Shifted();
        to.z += cue.offset;
        // 连线两端都可能在屏幕外。包围盒包含控制点，不能仅凭目标格裁剪。
        float pad = Math.Clamp(cue.radius, 0.01f, 100f) + Math.Clamp(cue.width, 0.002f, 4f) + 1f;
        if (cue.visual is not (QingFxVisual.Trail or QingFxVisual.Beam or QingFxVisual.Graft)) from = to;
        if (Math.Max(from.x, to.x) + pad < view.minX || Math.Min(from.x, to.x) - pad > view.maxX ||
            Math.Max(from.z, to.z) + pad < view.minZ || Math.Min(from.z, to.z) - pad > view.maxZ)
        {
            PerfMonitor.Add(PerfCounter.FxCulled);
            return;
        }
        Geometry.Append(cue, new Vector2(from.x, from.z), new Vector2(to.x, to.z), progress, alpha, seconds);
    }

    internal static void AppendLanes(MapComponent_FireLane lanes, CellRect view) =>
        lanes.Append(Geometry, view);

    internal static void Flush()
    {
        int count = Geometry.Count;
        if (PerfMonitor.Enabled)
        {
            PerfMonitor.Add(PerfCounter.FxQuads, count / 4);
            PerfMonitor.Maximum(PerfCounter.FxPeakQuads, count / 4);
            PerfMonitor.Add(PerfCounter.FxRejected, Geometry.Rejected);
        }
        if (count == 0) return;
        using var submit = PerfMonitor.Measure(PerfModule.FxSubmit);
        var material = AbilityFxMaterials.Glow;

        var position = new Vector3(0f, AltitudeLayer.MoteOverhead.AltitudeFor(), 0f);
        for (int offset = 0; offset < count; offset += AbilityFxGeometry.BatchVertices)
        {
            var batch = Batches[offset / AbilityFxGeometry.BatchVertices] ??= new Batch();
            if (batch.Mesh == null)
            {
                batch.Mesh = new Mesh { name = "QING Ability FX" };
                batch.Mesh.MarkDynamic();
                batch.UploadedCount = 0;
            }

            int length = Math.Min(AbilityFxGeometry.BatchVertices, count - offset);
            var current = Geometry.Vertices.AsSpan(offset, length);
            if (batch.UploadedCount != length || !MemoryMarshal.AsBytes(current).SequenceEqual(
                MemoryMarshal.AsBytes(batch.Uploaded.AsSpan(0, length))))
            {
                batch.UploadedCount = 0;
                using var upload = PerfMonitor.Measure(PerfModule.FxUpload);
                Upload(batch.Mesh, offset, length);
                current.CopyTo(batch.Uploaded);
                batch.UploadedCount = length;
                PerfMonitor.Add(PerfCounter.FxUploads);
                PerfMonitor.Add(PerfCounter.FxVertices, length);
            }
            else
            {
                PerfMonitor.Add(PerfCounter.FxReuse);
            }
            Graphics.DrawMesh(batch.Mesh, position, Quaternion.identity, material, 0);
            PerfMonitor.Add(PerfCounter.FxBatches);
        }
    }

    private static void Upload(Mesh mesh, int offset, int count)
    {
        var source = Geometry.Vertices.AsSpan(offset, count);
        int indices = count / 4 * 6;
        // 上传后再调用 RecalculateBounds 会让 1.7 兼容层重新读取网格缓存。
        float minX = float.MaxValue, minZ = float.MaxValue;
        float maxX = float.MinValue, maxZ = float.MinValue;
        var data = Mesh.AllocateWritableMeshData(1);
        try
        {
            var part = data[0];
            part.SetVertexBufferParams(count, Layout);
            part.SetIndexBufferParams(indices, IndexFormat.UInt16);
            // 兼容层的 NativeArray.Copy 直接复制内存，必须限制在本批刚申请的缓冲长度内。
            NativeArray<AbilityFxGeometry.Vertex>.Copy(Geometry.Vertices, offset,
                part.GetVertexData<AbilityFxGeometry.Vertex>(), 0, count);
            NativeArray<ushort>.Copy(QuadIndices, part.GetIndexData<ushort>(), indices);
            for (int i = 0; i < count; i++)
            {
                var vertex = source[i];
                minX = Math.Min(minX, vertex.Position.x);
                minZ = Math.Min(minZ, vertex.Position.z);
                maxX = Math.Max(maxX, vertex.Position.x);
                maxZ = Math.Max(maxZ, vertex.Position.z);
            }
            part.subMeshCount = 1;
            part.SetSubMesh(0, new SubMeshDescriptor(0, indices) { vertexCount = count });
            Mesh.ApplyAndDisposeWritableMeshData(data, mesh);
        }
        catch
        {
            data.Dispose();
            throw;
        }
        mesh.bounds = new Bounds(new Vector3((minX + maxX) * 0.5f, 0f, (minZ + maxZ) * 0.5f),
            new Vector3(maxX - minX + 0.01f, 0.05f, maxZ - minZ + 0.01f));
    }
}
