#nullable enable
using System;
using System.Runtime.InteropServices;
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

    private static readonly AbilityFxGeometry Geometry = new();
    // 比较实际顶点，避免暂停或静止时重复上传，也不会因同 tick 换地图、接管、移除而误用旧画面。
    private static readonly AbilityFxGeometry.Vertex[] Uploaded = new AbilityFxGeometry.Vertex[AbilityFxGeometry.MaxQuads * 4];
    private static int uploadedCount;
    private static Mesh? mesh;
    private static Material? material;

    internal static AbilityFxGeometry Begin()
    {
        Geometry.Reset();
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
            Math.Max(from.z, to.z) + pad < view.minZ || Math.Min(from.z, to.z) - pad > view.maxZ) return;
        Geometry.Append(cue, new Vector2(from.x, from.z), new Vector2(to.x, to.z), progress, alpha, seconds);
    }

    internal static void AppendLanes(MapComponent_FireLane lanes, CellRect view) =>
        lanes.Append(Geometry, view);

    internal static void Flush()
    {
        int count = Geometry.Count;
        if (count == 0) return;
        if (mesh == null)
        {
            mesh = new Mesh { name = "QING Ability FX" };
            mesh.MarkDynamic();
            uploadedCount = 0;
        }
        if (material == null)
            material = MaterialPool.MatFrom(Texture2D.whiteTexture, ShaderDatabase.MoteGlow, Color.white);
        var current = Geometry.Vertices.AsSpan(0, count);
        if (uploadedCount != count || !MemoryMarshal.AsBytes(current).SequenceEqual(
            MemoryMarshal.AsBytes(Uploaded.AsSpan(0, count))))
        {
            uploadedCount = 0;
            Upload(mesh, count);
            current.CopyTo(Uploaded);
            uploadedCount = count;
        }
        Graphics.DrawMesh(mesh, new Vector3(0f, AltitudeLayer.MoteOverhead.AltitudeFor(), 0f),
            Quaternion.identity, material, 0);
    }

    private static void Upload(Mesh mesh, int count)
    {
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
            var vertices = part.GetVertexData<AbilityFxGeometry.Vertex>();
            for (int i = 0; i < count; i++)
            {
                var vertex = Geometry.Vertices[i];
                vertices[i] = vertex;
                minX = Math.Min(minX, vertex.Position.x);
                minZ = Math.Min(minZ, vertex.Position.z);
                maxX = Math.Max(maxX, vertex.Position.x);
                maxZ = Math.Max(maxZ, vertex.Position.z);
            }
            var triangles = part.GetIndexData<ushort>();
            for (int i = 0, j = 0; i < count; i += 4)
            {
                triangles[j++] = (ushort)i;
                triangles[j++] = (ushort)(i + 1);
                triangles[j++] = (ushort)(i + 2);
                triangles[j++] = (ushort)i;
                triangles[j++] = (ushort)(i + 2);
                triangles[j++] = (ushort)(i + 3);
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
