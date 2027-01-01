#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits;

/// <summary>建筑本体仍由地图网格绘制。仅在可见建筑的主线程 Draw 阶段提交舱内角色。</summary>
internal static class BioChamberRenderer
{
    // 只缓存图集格子的几何，不持有角色、地图或图集纹理。各张原版图集共用同一套 UV。
    private static readonly Dictionary<Rect, Mesh> windows = new();
    private static int refreshFrame, refreshCount;

    internal static void Draw(Building_ContainerBase<Pawn> chamber, Vector3 center, bool battery)
    {
        if (Qing_Mod.Settings?.ShowBioChamberOccupants == false ||
            chamber.GetSubject() is not { Destroyed: false, Dead: false } pawn || !chamber.Spawned)
            return;

        if (!GlobalTextureAtlasManager.TryGetPawnFrameSet(pawn, out var frames, out _))
            return;

        Rot4 facing = Rot4.South;
        int index = frames.GetIndex(facing, PawnDrawMode.BodyAndHead);
        if (frames.isDirty[index])
        {
            if (!TakeRefreshSlot(Time.frameCount)) return;

            // 与 PawnRenderer 共用南向全身帧。不要将舱内颜色、旋转或缩放写入原版图集。
            pawn.Drawer.renderer.EnsureGraphicsInitialized();
            var camera = Find.PawnCacheCamera;
            Rect previous = camera.rect;
            try
            {
                camera.rect = frames.uvRects[index];
                Find.PawnCacheRenderer.RenderPawn(pawn, frames.atlas, Vector3.zero, 1f, 0f, facing);
                frames.isDirty[index] = false;
            }
            finally
            {
                camera.rect = previous;
            }
        }

        Rect uv = frames.uvRects[index];
        if (!windows.TryGetValue(uv, out Mesh? mesh))
        {
            // 取中央 54% 宽度，裁掉可能伸出窗框的装备。与下方的宽高比例配对，保持人物比例。
            mesh = TextureAtlasHelper.CreateMeshForUV(new Rect(uv.x + .23f * uv.width,
                uv.y + .02f * uv.height, .54f * uv.width, .96f * uv.height));
            windows.Add(uv, mesh);
        }

        // 透出原图的玻璃高光。材质池按图集与两种固定颜色复用。
        Color tint = battery ? new Color(1f, .93f, .74f, .82f) : new Color(.76f, .95f, 1f, .82f);
        var material = MaterialPool.MatFrom(new MaterialRequest(frames.atlas, ShaderDatabase.Transparent, tint));
        center += chamber.def.graphicData.drawOffset;
        var matrix = Placement(center, chamber.Rotation, battery, chamber.thingIDNumber, GenTicks.TicksGame);
        Graphics.DrawMesh(mesh, matrix, material, 0);
    }

    // 镜头移入密集区时分帧生成缺失的图像，已缓存的角色不占预算。
    internal static bool TakeRefreshSlot(int frame)
    {
        if (refreshFrame != frame)
        {
            refreshFrame = frame;
            refreshCount = 0;
        }
        if (refreshCount >= 4) return false;
        refreshCount++;
        return true;
    }

    internal static Matrix4x4 Placement(Vector3 center, Rot4 rotation, bool battery, int id, int ticks)
    {
        // 按 512px 原图的玻璃中心校准。东西向窗口相对建筑中心有镜像偏移。
        int side = battery ? 0 : rotation == Rot4.East ? 1 : rotation == Rot4.West ? -1 : 0;
        int period = 240 + (int)((uint)id % 121);
        float phase = (ticks % period) * (2f * MathF.PI / period) + (id & 255) * 2.399963f;
        center.x -= side * .075f;
        center.y += .015f;
        center.z += battery ? -.115f : .16f;
        center.z += MathF.Sin(phase) * (battery ? .025f : .05f);
        // 横舱的浮动沿玻璃短边，给上下边框多留出余量。
        float size = battery ? .325f : side == 0 ? .56f : .51f;
        return Matrix4x4.TRS(center, Quaternion.AngleAxis(side * 90f, Vector3.up),
            new Vector3(size * .54f, 1f, size * .96f));
    }
}
