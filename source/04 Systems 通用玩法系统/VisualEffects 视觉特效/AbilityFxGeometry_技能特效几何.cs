#nullable enable
using System;
using System.Runtime.InteropServices;
using UnityEngine;
using Verse;

namespace QING_Traits;

/// <summary>XML 可选的持续图形。Beam 连接施法者与目标，Trail 沿二次贝塞尔曲线移动。</summary>
public enum QingFxVisual
{
    None, Ring, Arc, Beam, Trail, Ticks, LockOn, LockConfirm, Scan, ScanConfirm,
    Clock, ClockRelease, SpiritEye, Reveal, CrystalForm, StormCharge, Emp, EmpBurst, Overclock, Overdrive,
    Recall, RecallEnd, Aid, AidEnd, Graft, Mirror, MirrorEnd, Dive, Gift,
    Flash, Shockwave, Shatter, ParticleBurst, ParticleInward, Spiral, Cloud, Rays, Wing, Rune,
    Wriggle, SoulRise, Rupture
}

/// <summary>以地图平面为坐标系。只生成顶点，便于独立验证几何、裁剪与预算。</summary>
internal sealed partial class AbilityFxGeometry
{
    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct Vertex(Vector3 position, Color32 color)
    {
        internal readonly Vector3 Position = position;
        internal readonly Color32 Tint = color;
    }

    // 每个网格独立使用 16 位局部索引。常态只分配一批，密集战斗按需增长并复用。
    internal const int BatchVertices = 2048 * 4;
    internal const int MaxBatches = 8;
    private const int VertexLimit = BatchVertices * MaxBatches;
    internal Vertex[] Vertices = new Vertex[BatchVertices];

    private bool Fits(int quads)
    {
        if ((uint)quads > (uint)(VertexLimit - Count) / 4)
        {
            Rejected++;
            return false;
        }
        int required = Count + quads * 4;
        if (required > Vertices.Length)
            Array.Resize(ref Vertices, Math.Min(VertexLimit, Math.Max(Vertices.Length * 2, required)));
        return true;
    }

    internal int Count { get; private set; }
    internal int Rejected { get; private set; }
    private CameraZoomRange zoom;
    internal AbilityFxQuality Quality { get; private set; }
    private int templateQuads;

    // 整个绘制轮次固定一个档位。只改变几何密度，不改变半径、角度、时间轴或目标选择。
    internal void Reset(CameraZoomRange range)
    {
        Count = Rejected = templateQuads = 0;
        Quality = AbilityFxQuality.Current;
        zoom = range;
    }

    private int Detail(int near, int middle, int far, int furthest) => zoom switch
    {
        CameraZoomRange.Middle => middle,
        CameraZoomRange.Far => far,
        CameraZoomRange.Furthest => furthest,
        _ => near
    };

    // 闭环至少保留十二段，小弧保留端点。原本更短的刻度不增段。
    private int Segments(int steps, float degrees)
    {
        if (steps <= 2) return steps;
        int minimum = Math.Min(steps, Math.Max(2, (int)MathF.Ceiling(MathF.Abs(degrees) / 30f)));
        return Math.Max(minimum, Detail(steps, (steps * 3 + 3) / 4, (steps * 3 + 7) / 8, (steps * 3 + 15) / 16));
    }

    private static Vector2 Polar(float angle) => new(MathF.Cos(angle), MathF.Sin(angle));

    private void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 start, Color32 end)
    {
        // 部分复合动作的预算是估算值，最后一道边界检查避免整张地图停绘。
        if (Count == Vertices.Length && !Fits(1)) return;
        Vertices[Count++] = new(new Vector3(a.x, 0f, a.y), start);
        Vertices[Count++] = new(new Vector3(b.x, 0f, b.y), start);
        Vertices[Count++] = new(new Vector3(c.x, 0f, c.y), end);
        Vertices[Count++] = new(new Vector3(d.x, 0f, d.y), end);
    }

    private void Line(Vector2 a, Vector2 b, float width, Color32 start, Color32 end)
    {
        Vector2 delta = b - a;
        float length = delta.magnitude;
        if (length < 0.0001f) return;
        Vector2 normal = new Vector2(-delta.y, delta.x) * (width * 0.5f / length);
        Quad(a - normal, a + normal, b + normal, b - normal, start, end);
    }

    internal void Append(QingCastCue cue, Vector2 source, Vector2 target, float progress, float alpha, float seconds)
    {
        if (cue.visual >= QingFxVisual.Flash)
        {
            AppendTemplate(cue, target, progress, alpha, seconds);
            return;
        }
        float radius = Math.Clamp(cue.radius, 0.01f, 100f);
        float width = Math.Clamp(cue.width, 0.002f, 4f);
        float angle = (cue.angle + cue.spin * seconds) * (MathF.PI / 180f);
        Color tint = Color.Lerp(cue.tint, cue.endTint ?? cue.tint, progress);
        tint.a *= Math.Clamp(alpha, 0f, 1f);
        if (!(tint.a > 0f)) return;
        if (cue.visual is QingFxVisual.LockOn or QingFxVisual.LockConfirm)
        {
            Reticle(target, progress, tint.a, cue.visual == QingFxVisual.LockConfirm);
            return;
        }
        if (cue.visual is QingFxVisual.Scan or QingFxVisual.ScanConfirm)
        {
            Scanner(target, progress, tint.a, cue.visual == QingFxVisual.ScanConfirm);
            return;
        }
        // 释放段的进度独立从零开始，蓄力保持在完成态，防止图形突然缩回起点。
        int tick = (int)MathF.Round(seconds * 60);
        switch (cue.visual)
        {
            case QingFxVisual.Recall: Rally(target, radius, progress, tint.a, true); return;
            case QingFxVisual.RecallEnd: Beacon(source, 1, tint.a); return;
            case QingFxVisual.Aid: Rally(source, radius, progress, tint.a, false); return;
            case QingFxVisual.AidEnd: Rally(source, radius, 1, tint.a, false); return;
            case QingFxVisual.Graft: Graft(source, target, tick, tint.a, -1); return;
            case QingFxVisual.Mirror: Mirror(source, progress, 0, tint.a); return;
            case QingFxVisual.MirrorEnd: MirrorOrigin(source, progress, tint.a); return;
            case QingFxVisual.Dive: Dive(source, progress, 0, tint.a); return;
            case QingFxVisual.Gift: Dive(source, 1, progress, tint.a); return;
            case QingFxVisual.Clock: Clock(target, progress, 0, tint.a); return;
            case QingFxVisual.ClockRelease: Clock(target, 1, progress, tint.a); return;
            case QingFxVisual.SpiritEye: SpiritEye(target, progress, 0, tint.a); return;
            case QingFxVisual.Reveal: SpiritEye(target, 1, progress, tint.a); return;
            case QingFxVisual.CrystalForm: Crystal(target, progress, tint.a); return;
            case QingFxVisual.StormCharge: StormCharge(target, progress, tick, tint.a); return;
            case QingFxVisual.Emp: Emp(target, progress, 0, tick, tint.a); return;
            case QingFxVisual.EmpBurst: Emp(target, 1, progress, tick, tint.a); return;
            case QingFxVisual.Overclock: Overclock(target, progress, 0, tick, tint.a); return;
            case QingFxVisual.Overdrive: Overclock(target, 1, progress, tick, tint.a); return;
        }
        int steps = cue.visual switch
        {
            QingFxVisual.Beam => 1,
            QingFxVisual.Ticks => Math.Clamp(cue.divisions, 1, 96),
            QingFxVisual.Trail => Detail(20, 16, 10, 5),
            _ => Math.Clamp((int)(radius * 24f), 24, 128)
        };
        if (cue.visual is QingFxVisual.Ring or QingFxVisual.Arc)
            steps = Segments(steps, cue.visual == QingFxVisual.Ring ? 360f : cue.arc);
        if (!Fits(steps)) return;

        switch (cue.visual)
        {
            case QingFxVisual.Ring:
            case QingFxVisual.Arc:
                float sweep = cue.visual == QingFxVisual.Ring ? MathF.Tau :
                    Math.Clamp(cue.arc, 0f, 360f) * MathF.PI / 180f;
                if (sweep <= 0f) return;
                float inner = Math.Max(0f, radius - width);
                Vector2 last = Polar(angle);
                for (int i = 1; i <= steps; i++)
                {
                    Vector2 next = Polar(angle + sweep * i / steps);
                    Quad(target + last * radius, target + last * inner,
                        target + next * inner, target + next * radius, tint, tint);
                    last = next;
                }
                break;
            case QingFxVisual.Ticks:
                for (int i = 0; i < steps; i++)
                {
                    Vector2 dir = Polar(angle + MathF.Tau * i / steps);
                    Line(target + dir * (radius * (i % 3 == 0 ? 0.72f : 0.85f)),
                        target + dir * radius, width, tint, tint);
                }
                break;
            case QingFxVisual.Beam:
                Line(source, target, width, tint, tint);
                break;
            case QingFxVisual.Trail:
                Vector2 mid = (source + target) * 0.5f + Polar(angle) * radius;
                Vector2 previous = source;
                Color tail = tint;
                tail.a = 0f;
                for (int i = 1; i <= steps; i++)
                {
                    float t = progress * i / steps;
                    Vector2 point = source * ((1f - t) * (1f - t)) + mid * (2f * t * (1f - t)) + target * (t * t);
                    Color head = tint;
                    head.a *= (float)i / steps;
                    Line(previous, point, width, tail, head);
                    previous = point;
                    tail = head;
                }
                break;
        }
    }
}
