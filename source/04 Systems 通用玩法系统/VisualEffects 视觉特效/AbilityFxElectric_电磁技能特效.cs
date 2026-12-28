#nullable enable
using System;
using UnityEngine;

namespace QING_Traits;

/// <summary>电弧按游戏时间和落点生成，避免使用游戏随机流或在暂停时闪烁。</summary>
internal sealed partial class AbilityFxGeometry
{
    private void ArcPath(Vector2 start, Vector2 end, int seed, float width, Color color, int steps = 10)
    {
        Vector2 delta = end - start;
        Vector2 normal = new Vector2(-delta.y, delta.x) * .055f;
        Vector2 previous = start;
        for (int i = 1; i <= steps; i++)
        {
            Vector2 next = i == steps ? end : start + delta * ((float)i / steps) +
                normal * MathF.Sin(i * 32.6f + seed * 7.9f);
            Stroke(previous, next, width, color);
            previous = next;
        }
    }

    private void StormCharge(Vector2 center, float progress, int tick, float alpha)
    {
        if (!Fits(244)) return;
        for (int i = 0; i < 3; i++)
        {
            Band(center, 3.4f, i * 120 + tick, 99, .065f, new Color(.18f, .38f, 1f, alpha), 26);
            Band(center, 3.2f, i * 120 - tick, 118 * progress, .045f, new Color(.68f, 1f, 1f, alpha), 32);
        }
        for (int j = 0; j < 7; j++)
            ArcPath(center + Ray(j * 51 + tick, 3.2f), center + Ray(j * 51 + tick + 29, 3.2f),
                j + tick / 5, .042f, new Color(.12f, .82f, 1f, alpha));
    }

    /// <summary>每个真实天气事件独立绘制一道雷。主干和高亮共用相同的折线种子。</summary>
    internal bool Lightning(Vector2 point, int age, int seed, float radius)
    {
        if (age < 0 || age >= 29 || !Fits(128)) return false;
        float phase = age / 29f;
        Color white = new(.65f, .89f, 1f, 1 - phase);
        Color blue = new(.27f, .38f, 1f, 1 - phase);
        Band(point, .16f + phase * Math.Max(0f, radius - .16f), 0, 360, .098f, blue, 40);
        if (age < 12)
        {
            Vector2 high = point + new Vector2((seed & 1) == 0 ? -1 : 1, 10);
            ArcPath(high, point, seed + age / 2, .21f, blue, 19);
            ArcPath(high, point, seed + age / 2, .088f, white, 19);
            for (int k = 0; k < 4; k++)
                ArcPath(point + new Vector2(0, 1 + k), point + Ray(32 + 41 * k, 2.9f),
                    seed + k + age / 6, .048f, white);
        }
        for (int j = 0; j < 10; j++)
            Stroke(point + Ray(36 * j, phase * 1.2f), point + Ray(36 * j, .45f + phase * 1.42f), .047f, white);
        return true;
    }

    private void Emp(Vector2 center, float progress, float release, int tick, float alpha)
    {
        if (!Fits(400)) return;
        Color cyan = new(.12f, .82f, 1f, alpha);
        Color ice = new(.68f, 1f, 1f, alpha);
        for (int i = 0; i < 3; i++)
        {
            float angle = 120 * i + 90 + progress * 240;
            float radius = 2.45f - progress * .92f + .8f * release;
            Band(center, radius, angle - 43, 86, .096f, cyan, 20);
            Band(center, radius + .18f, angle - 35, 70, .04f, new Color(.18f, .38f, 1f, alpha), 20);
            for (int j = -1; j <= 1; j += 2)
                Stroke(center + Ray(angle + j * 12, radius - .13f), center + Ray(angle, radius - .43f), .069f, ice);
            ArcPath(center + Ray(angle + 43, radius), center + Ray(angle + 77, radius), i + tick / 6, .042f, ice);
        }
        if (release <= 0) return;
        Band(center, .4f + release * 2.55f, 0, 360, .14f, ice, 72);
        Band(center, .3f + release * 2.34f, 0, 360, .053f, cyan, 72);
        for (int i = 0; i < 10; i++)
            ArcPath(center + Ray(i * 36, .32f), center + Ray(i * 36 + 18, 1.85f), tick / 4 + i, .045f, cyan);
    }

    private void Overclock(Vector2 center, float progress, float release, int tick, float alpha)
    {
        if (!Fits(208)) return;
        Color cyan = new(.12f, .82f, 1f, alpha);
        Color heat = Color.Lerp(cyan, new Color(1f, .16f, .04f, alpha), Math.Min(1, progress * 1.35f));
        Color ivory = new(1f, .92f, .60f, alpha);
        float angle = 1080 * progress * progress;
        for (int i = 0; i < 6; i++)
        {
            Band(center, 1.34f + release, angle + i * 60, 40, .12f, heat, 12);
            Band(center, 1.66f + release, -angle + i * 60, 55, .06f, new Color(1f, .59f, .12f, alpha), 14);
        }
        for (int i = 0; i < 36; i++)
        {
            float mark = 225 - i * 7.5f;
            Stroke(center + Ray(mark, 1.94f), center + Ray(mark, 2.3f), .139f, i <= progress * 36 ? heat : Fade(cyan, .18f));
        }
        for (int i = 0; i < 12; i++)
        {
            float phase = (i * .43f + tick / 31f) % 1;
            Vector2 point = center + Ray(i * 30, 1.1f + phase * .85f);
            Stroke(point, point + Ray(i * 30, .12f + .26f * phase), .047f, Fade(ivory, progress * (1 - phase)));
        }
        for (int j = 0; j < 2; j++)
        {
            Vector2 tip = center + new Vector2(0, 1.36f + j * .38f + progress * .42f);
            for (int k = -1; k <= 1; k += 2)
                Stroke(tip, tip + new Vector2(.35f * k, -.27f), .105f, ivory);
        }
    }
}
