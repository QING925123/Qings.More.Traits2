#nullable enable
using System;
using UnityEngine;

namespace QING_Traits;

/// <summary>范围预览只显示候选者，实际落定由治疗、传送和伤口转移事件驱动。</summary>
internal sealed partial class AbilityFxGeometry
{
    private static readonly Color Sky = new(.18f, .75f, 1f);
    private static readonly Color Ice = new(.68f, 1f, 1f);
    private static readonly Color Amber = new(1f, .65f, .15f);
    private static readonly Color Mint = new(.18f, 1f, .53f);

    private void Spark(Vector2 p, float r, Color color)
    {
        Stroke(p - Ray(0, r * .6f), p + Ray(0, r * .6f), r * .19f, color);
        Stroke(p - Ray(90, r), p + Ray(90, r), r * .19f, color);
    }

    private void Plus(Vector2 p, float r, Color color)
    {
        Stroke(p - Ray(0, r), p + Ray(0, r), r * .65f, color);
        Stroke(p - Ray(90, r), p + Ray(90, r), r * .65f, color);
    }

    internal void Rally(Vector2 center, float radius, float p, float alpha, bool recall)
    {
        if (recall)
        {
            int outer = Segments(18, 48);
            int inner = Segments(16, 57);
            if (!Fits(6 * (outer + inner))) return;
            for (int i = 0; i < 6; i++)
            {
                DrawBand(center, radius, i * 60 + p * 100, 48, .064f, Fade(Sky, alpha), outer);
                DrawBand(center, radius - .22f, i * 60 - p * 100, 57 * p, .041f, Fade(Ice, alpha), inner);
            }
        }
        else
        {
            if (!Fits(Segments(64, 360) + Segments(80, 360) + Segments(28, 360) + 2)) return;
            Band(center, radius, 0, 360, .045f, Fade(Mint, .38f * alpha), 64);
            Band(center, radius, 90 - 360 * p, 360 * p, .053f, Fade(Mint, alpha), 80);
            Plus(center + new Vector2(0, .93f), .21f, Fade(Ice, alpha));
            Band(center, .61f, 0, 360, .055f, Fade(Mint, alpha), 28);
        }
    }

    internal void Beacon(Vector2 caster, float p, float alpha)
    {
        if (!Fits(Segments(40, 360) + Segments(56, 360))) return;
        Band(caster, 1.03f, 0, 360, .055f, Fade(Amber, alpha), 40);
        Band(caster, 1.32f, 90 - 360 * p, 360 * p, .08f, Fade(Amber, alpha), 56);
    }

    internal void Candidate(Vector2 source, Vector2 point, float progress, float alpha, bool recall)
    {
        if (recall)
        {
            // 每个目标保留完整标记，极远景仅去掉旋转装饰弧。
            int ring = Detail(32, 22, 11, 8);
            int arc = Detail(8, 6, 3, 0);
            if (!Fits(ring + 3 * arc)) return;
            DrawBand(point, .83f + .8f * (1 - progress), 0, 360, .05f, Fade(Ice, alpha), ring);
            for (int k = 0; arc > 0 && k < 3; k++)
                DrawBand(point, 1.14f, 120 * k + 400 * progress, 53, .08f, Fade(Sky, alpha), arc);
        }
        else
        {
            int sparks = Detail(7, 6, 4, 2);
            if (!Fits(sparks * 2)) return;
            Vector2 delta = point - source;
            Vector2 bend = new(-delta.y, delta.x);
            for (int i = 0; i < sparks; i++)
            {
                int j = i * 6 / (sparks - 1);
                float t = (progress * 7 + j * .017f) % 1;
                Spark(source + delta * t + bend * (t * (1 - t) * .52f),
                    .043f + j * .009f, Fade(Mint, .14f * j * alpha));
            }
        }
    }

    internal void Arrival(Vector2 from, Vector2 to, float phase, bool recall)
    {
        if (!Fits(64)) return;
        float alpha = 1 - phase;
        if (!recall)
        {
            Band(to, .46f + .5f * phase, 0, 360, .052f, Fade(Mint, alpha), 36);
            Plus(to + new Vector2(0, .71f + phase * .46f), .21f, Fade(Ice, alpha));
            Stroke(from, to, .053f, Fade(Mint, alpha));
            return;
        }
        Band(to, .8f + phase * .49f, 0, 360, .095f, Fade(Amber, alpha), 48);
        for (int k = -2; k <= 2; k++)
        {
            Vector2 v = to + new Vector2(k * .24f, -.4f);
            Stroke(v, v + new Vector2(0, alpha * (2.8f - Math.Abs(k) * .5f)), .094f, Fade(Ice, alpha * .7f));
        }
        for (int k = 0; k < 8; k++)
            Stroke(from + Ray(k * 45, .3f + phase), from + Ray(k * 45, .9f + phase), .05f, Fade(Ice, alpha));
    }

    /// <summary>三道丝线在两个实际端点之间摆动。只在实际转移后显示流动亮点。</summary>
    internal void Graft(Vector2 from, Vector2 to, int tick, float alpha, int transferAge)
    {
        if (!Fits(300)) return;
        Vector2 delta = to - from;
        float distance = delta.magnitude;
        if (distance < .05f) return;
        Vector2 normal = new Vector2(-delta.y, delta.x) * Math.Min(.15f, 1f / distance);
        Color blood = new(1f, .09f, .18f, alpha);
        Vector2 Point(float f, int strand) => from + delta * f + normal * (MathF.Sin(f * MathF.PI) *
            (.48f * MathF.Sin(f * 12 - tick * .042f + strand * 2) + (strand - 1) * .55f));
        for (int k = 0; k < 3; k++)
        {
            Vector2 prev = from;
            for (int i = 1; i <= 52; i++)
            {
                Vector2 next = Point(i / 52f, k);
                Stroke(prev, next, .049f, Fade(blood, k == 1 ? .9f : .52f));
                prev = next;
            }
        }
        for (int i = 0; i < 4; i++)
        {
            Band(from, .85f, i * 90 + tick * .5f, 61, .055f, Fade(Mint, alpha), 12);
            Band(to, .85f, i * 90 - tick * .5f, 64, .07f, blood, 12);
        }
        if (transferAge < 0 || transferAge >= 45) return;
        float p = Math.Min(1, transferAge / 24f);
        for (int i = 0; i < 4 && transferAge <= 24; i++)
            Spark(Point(Math.Max(0, p - i * .034f), 1), .19f - i * .03f, new Color(1f, .45f, .82f, alpha));
        Plus(from + new Vector2(0, .86f + .31f * p), .13f, Fade(Mint, alpha * (1 - p)));
        if (transferAge >= 24)
        {
            float u = (transferAge - 24) / 21f;
            Band(to, .92f + u * .48f, 0, 360, .055f, Fade(blood, 1 - u), 36);
        }
    }
}
