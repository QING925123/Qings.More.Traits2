#nullable enable
using System;
using UnityEngine;

namespace QING_Traits;

/// <summary>时钟和灵眼由施法进度驱动。护盾区分施法、持有、受击和破碎，绝不由动画推断伤害。</summary>
internal sealed partial class AbilityFxGeometry
{
    private static Vector2 Ray(float degrees, float length) => Polar(degrees * Rad) * length;

    private static Color Fade(Color color, float factor)
    {
        color.a *= Math.Clamp(factor, 0f, 1f);
        return color;
    }

    private void Clock(Vector2 center, float progress, float release, float alpha)
    {
        if (!Fits(340)) return;
        Color gold = new(1f, .59f, .12f, alpha);
        Color ivory = new(1f, .92f, .60f, alpha);
        float radius = 2.03f + .6f * release;
        Band(center, radius, 0, 360, .037f, gold, 64);
        Band(center, radius - .12f, 0, 360, .018f, ivory, 64);
        Band(center, radius + .13f, 90 - 360 * progress, 360 * progress, .065f, ivory, 64);
        for (int i = 0; i < 60; i++)
        {
            float angle = 90 - 6 * i - 40 * release;
            float r = radius - .21f + release * (i % 4) * .24f;
            bool major = i % 5 == 0;
            Stroke(center + Ray(angle, r), center + Ray(angle, r - (major ? .26f : .09f)),
                major ? .061f : .026f, i <= 60 * progress ? ivory : gold);
            if (i % 15 == 0)
                Band(center + Ray(angle, radius + .14f), .115f, 45, 360, .08f, ivory, 4);
        }
        // 两根指针在落定时回到十二点。残影也从当前进度计算，读档后无需重放。
        for (int hand = 0; hand < 2; hand++)
        {
            float angle = 90 - (hand == 0 ? 360 : 2160) * progress * (.15f + .85f * progress);
            for (int trail = 0; trail < 7; trail++)
                Stroke(center + Ray(angle, -.23f), center + Ray(angle + trail * 4, hand == 0 ? .94f : 1.51f),
                    hand == 0 ? .088f : .046f, Fade(hand == 0 ? gold : ivory, trail == 0 ? 1 : .32f - trail * .05f));
        }
        Band(center, .16f, 0, 360, .13f, ivory, 12);
        for (int i = 0; i < 3; i++)
            Band(center, 1.24f + release, progress * 348 + release * 24 + 120 * i,
                43, .035f, new Color(.12f, .82f, 1f, alpha), 12);
    }

    private void SpiritEye(Vector2 center, float progress, float release, float alpha)
    {
        if (!Fits(340)) return;
        Color iris = new(.63f, .30f, 1f, alpha);
        Color lid = new(1f, .5f, .94f, alpha);
        Color light = new(.68f, 1f, 1f, alpha);
        float open = Math.Min(1f, progress * 4) * (1f - release);
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 last = center + new Vector2(-2.48f, 0);
            for (int i = 1; i <= 32; i++)
            {
                float x = i / 16f - 1;
                Vector2 next = center + new Vector2(2.48f * x, side * open * 1.37f * (1 - x * x));
                Stroke(last, next, .066f, lid);
                last = next;
            }
        }
        if (open > .1f)
        {
            float r = open * 1.13f;
            Band(center, r, 0, 360, .057f, iris, 48);
            Band(center, .76f * r, 0, 360, .035f, light, 40);
            for (int i = 0; i < 28; i++)
            {
                float angle = i * 360f / 28 + progress * 198 + release * 14;
                Stroke(center + Ray(angle, r * .81f), center + Ray(angle, r * (i % 2 == 0 ? .97f : .89f)), .035f, iris);
            }
            for (int i = 0; i < 4; i++)
                Stroke(center + Ray(90 + i * 90, (i % 2 == 0 ? .63f : .18f) * open),
                    center + Ray(180 + i * 90, (i % 2 == 0 ? .18f : .63f) * open), .071f, light);
        }
        for (int i = 0; i < 2; i++)
        {
            Band(center, 2.8f, 10 + 180 * i, 160 * progress, .044f, iris, 32);
            for (int j = 0; j < 9; j++)
            {
                float angle = 18 + j * 18 + i * 180;
                Stroke(center + Ray(angle, 2.45f), center + Ray(angle, 2.45f + .23f * (j % 2 + 1)), .04f, Fade(lid, .6f));
            }
        }
        if (release > 0) Band(center, .15f + 2.85f * Math.Min(1, release * 1.4f), 0, 360, .12f, light, 64);
    }

    /// <summary>常驻时只画六片外框，避免遮住角色。破盾时才绘制治疗十字。</summary>
    internal void Crystal(Vector2 center, float formation, float alpha, float hit = 0, float broken = 0, int facet = 0)
    {
        bool idle = formation == 1 && hit == 0 && broken == 0;
        if (!Fits(idle ? 36 : 192)) return;
        Color glass = new(.20f, .9f, 1f, alpha * (idle ? .30f : 1f));
        Color white = new(.78f, 1f, 1f, alpha);
        for (int i = 0; i < 6; i++)
        {
            float phase = Math.Clamp(formation * 2 - i * .19f, 0, 1);
            if (phase <= 0) continue;
            Vector2 pivot = center + Ray(60 * i + 30 + broken * 32,
                1.30f + (1 - phase) * 1.22f + broken * (1 + i % 3 * .55f));
            for (int j = 0; j < 6; j++)
            {
                Vector2 corner = pivot + Ray(j * 60 + broken * 75, .72f * phase);
                Vector2 next = pivot + Ray((j + 1) * 60 + broken * 75, .72f * phase);
                Stroke(corner, next, .042f, Fade(i == facet && hit > 0 ? white : glass, phase));
                if (!idle) Stroke(pivot, corner, .027f, Fade(glass, .4f));
            }
        }
        if (idle) return;
        if (hit > 0)
            Band(center + Ray(30 + 60 * facet, 1.6f), .15f + hit * 1.13f, 0, 360, .08f, Fade(white, 1 - hit), 32);
        if (broken <= 0) return;
        Color heal = new(.32f, 1f, .62f, alpha);
        Band(center, 1 + broken * 1.6f, 0, 360, .075f, heal, 64);
        for (int i = 0; i < 5; i++)
        {
            Vector2 point = center + Ray(i * 72, 1.4f) + new Vector2(0, broken * 1.2f);
            Stroke(point - Ray(0, .17f), point + Ray(0, .17f), .085f, heal);
            Stroke(point - Ray(90, .17f), point + Ray(90, .17f), .085f, heal);
        }
    }
}
