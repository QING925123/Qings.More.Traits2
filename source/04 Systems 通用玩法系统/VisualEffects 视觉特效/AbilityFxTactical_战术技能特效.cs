#nullable enable
using System;
using UnityEngine;

namespace QING_Traits;

/// <summary>战术图形以格为单位，正东为零度。只消费目标与时间，不参与射击或命中判断。</summary>
internal sealed partial class AbilityFxGeometry
{
    private const float Rad = MathF.PI / 180f;

    private void Stroke(Vector2 a, Vector2 b, float width, Color c) => Line(a, b, width, c, c);

    private void Band(Vector2 center, float radius, float angle, float degrees, float width, Color c, int steps)
    {
        DrawBand(center, radius, angle, degrees, width, c, Segments(steps, degrees));
    }

    // 已按距离算过预算的路径直接使用最终段数，避免二次降级。
    private void DrawBand(Vector2 center, float radius, float angle, float degrees, float width, Color c, int steps)
    {
        Vector2 prev = Polar(angle * Rad);
        for (int i = 1; i <= steps; i++)
        {
            Vector2 next = Polar((angle + degrees * i / steps) * Rad);
            Quad(center + prev * radius, center + prev * (radius - width),
                center + next * (radius - width), center + next * radius, c, c);
            prev = next;
        }
    }

    // 只在出手成功的 finish 列表中收拢并闪白。取消前摇不会误报锁定。
    private void Reticle(Vector2 p, float t, float alpha, bool confirmed)
    {
        if (!Fits(160)) return;
        float r = confirmed ? 0.84f + t * 0.26f : 0.84f + 1.34f * (1f - t);
        Color red = new(1f, 0.14f, 0.08f, alpha);
        Color light = new(1f, 0.77f, 0.41f, alpha);
        Color dim = new(1f, 0.26f, 0.12f, alpha * 0.38f);
        if (confirmed) Band(p, r + t * 1.2f, 0, 360, 0.065f, light, 48);
        else
        {
            Band(p, 2.34f, 90, 360, 0.026f, dim, 48);
            Band(p, 2.34f, 90 - 360 * t, 360 * t, 0.057f, light, 48);
        }
        for (int i = 0; i < 4; i++)
        {
            float angle = 90 * i;
            Vector2 dir = Polar(angle * Rad);
            Band(p, r, angle + 12, 66, 0.082f, red, 10);
            Stroke(p + dir * (r - 0.23f), p + dir * (r + 0.28f), 0.055f, light);
            Stroke(p + dir * 0.16f, p + dir * 0.36f, 0.046f, red);
            Vector2 corner = p + dir * r + Polar((angle + 90) * Rad) * r;
            Stroke(corner, corner - dir * 0.31f, 0.074f, red);
            Stroke(corner, corner - Polar((angle + 90) * Rad) * 0.31f, 0.074f, red);
        }
    }

    private void Scanner(Vector2 p, float t, float alpha, bool confirmed)
    {
        if (!Fits(112)) return;
        float r = confirmed ? 1.15f + t * 0.45f : 1.55f - t * 0.40f;
        Color cyan = new(0.10f, 0.85f, 1f, alpha);
        Color bright = new(0.66f, 1f, 0.95f, alpha);
        for (int i = 0; i < 4; i++)
        {
            float x = i % 2 == 0 ? -1 : 1, y = i < 2 ? -1 : 1;
            Vector2 edge = p + new Vector2(x, y) * r;
            Stroke(edge, edge - new Vector2(x * 0.5f, 0), 0.08f, cyan);
            Stroke(edge, edge - new Vector2(0, y * 0.5f), 0.08f, cyan);
        }
        if (confirmed)
        {
            Band(p, r + 0.7f * t, 0, 360, 0.06f, cyan, 56);
            Vector2 check = p + new Vector2(0, 1.42f + t * 0.4f);
            Stroke(check + new Vector2(-0.33f, 0.25f), check, 0.10f, bright);
            Stroke(check, check + new Vector2(0.52f, 0.52f), 0.10f, bright);
            return;
        }
        for (int i = 0; i < 16; i++)
        {
            float y = r * (1f - 2f * i / 15f);
            Color c = i <= t * 15 ? cyan : new Color(0.12f, 0.58f, 1f, alpha * 0.28f);
            Stroke(p + new Vector2(r + 0.14f, y), p + new Vector2(r + (i % 5 == 0 ? 0.45f : 0.29f), y), 0.048f, c);
        }
        for (int i = 0; i < 6; i++)
        {
            float y = r * (1f - 2f * t) + 0.075f * i;
            if (y > r) break;
            Color c = i == 0 ? bright : new Color(0.04f, 0.72f, 1f, (6 - i) * 0.062f * alpha);
            Stroke(p + new Vector2(-r, y), p + new Vector2(r, y), 0.075f, c);
        }
    }

    // 只连接相邻且通透的射线。边缘为射程提示，实际覆盖格仍由游戏视线判定。
    internal void FireSector(Vector2 p, float bearing, float range, float[] rays, int tick, float sweep)
    {
        if (!Fits(200)) return;
        Color gold = new(1f, 0.58f, 0.09f, 0.85f);
        Color hot = new(1f, 0.91f, 0.51f, 1f);
        for (int i = 0; i <= 60; i++)
        {
            float a = bearing + i - 30;
            Vector2 dir = Polar(a * Rad);
            if (i == 0 || i == 60)
                for (float d = 1f; d < rays[i]; d += 1.2f)
                    Stroke(p + dir * d, p + dir * Math.Min(d + 0.8f, rays[i]), 0.055f, gold);
            if (rays[i] < range) continue;
            if (i % 3 == 0)
                Stroke(p + dir * Math.Max(0, range - (i % 15 == 0 ? 0.75f : 0.31f)), p + dir * range, 0.08f, gold);
            if (i == 60 || rays[i + 1] < range) continue;
            bool lit = Math.Abs(i - 29.5f - sweep) < 2f;
            Band(p, range, a, 1f, lit ? 0.19f : 0.068f, lit ? hot : gold, 1);
        }
        for (int i = 0; i < 3; i++) Band(p, 1.53f, tick * 1.1f + i * 120, 89, 0.105f, gold, 14);
        Band(p, 1.92f, bearing + sweep - 13, 26, 0.14f, hot, 8);
        Vector2 forward = Polar((bearing + sweep) * Rad);
        float limit = rays[Math.Clamp((int)MathF.Round(sweep + 30), 0, 60)];
        for (float d = 2; d < limit; d += 3.75f)
            Stroke(p + forward * d, p + forward * Math.Min(d + 2f, limit), 0.05f, new Color(1f, 0.62f, 0.16f, 0.26f));
    }

    internal void Pinned(Vector2 p, int tick)
    {
        if (!Fits(28)) return;
        Color red = new(1f, 0.21f, 0.07f, 0.9f);
        for (int i = 0; i < 4; i++) Band(p, 1.17f, 90 * i + 22, 46, 0.09f, red, 6);
        for (int i = 0; i < 2; i++)
        {
            Vector2 tip = p + new Vector2(0, 1.42f + i * 0.39f - tick % 12 * 0.024f);
            Stroke(tip, tip + new Vector2(-0.39f, 0.23f), 0.13f, red);
            Stroke(tip, tip + new Vector2(0.39f, 0.23f), 0.13f, red);
        }
    }
}
