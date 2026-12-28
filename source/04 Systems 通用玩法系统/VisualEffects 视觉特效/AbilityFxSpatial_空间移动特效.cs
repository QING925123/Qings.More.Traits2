#nullable enable
using System;
using UnityEngine;

namespace QING_Traits;

internal sealed partial class AbilityFxGeometry
{
    /// <summary>镜面只在本体前摇时展开。碎片中心由分身的实际生成位置提供。</summary>
    internal void Mirror(Vector2 center, float formation, float split, float alpha)
    {
        if (!Fits(42)) return;
        Vector2 Corner(int index)
        {
            Vector2 direction = Ray(45 * index + 22.5f, 1);
            return center + new Vector2(direction.x * (.09f + 1.02f * formation), direction.y * 1.69f);
        }
        for (int i = 0; i < 8; i++)
        {
            Vector2 offset = Ray(i * 45 + 45, split * (1.6f + i % 3 * .6f));
            Vector2 x = Corner(i) + offset, y = Corner(i + 1) + offset;
            Vector2 inner = center + offset + Ray(i * 45 + 45, .63f);
            Stroke(x, y, .066f, Fade(Ice, alpha));
            Stroke(x, inner, .05f, Fade(Sky, .55f * alpha));
            Stroke(y, inner, .05f, Fade(Sky, .55f * alpha));
            Spark(x, .11f, Fade(Ice, alpha));
        }
        if (formation < 1)
        {
            float height = 3 * formation - 1.5f;
            Stroke(center + new Vector2(-formation, height - .28f),
                center + new Vector2(formation, height + .28f), .076f, Fade(Ice, .7f * alpha));
        }
    }

    internal void MirrorOrigin(Vector2 center, float phase, float alpha)
    {
        if (!Fits(52)) return;
        Band(center, .61f + phase, 0, 360, .055f, Fade(Sky, alpha), 40);
        for (int i = 0; i < 6; i++)
            Spark(center + Ray(60 * i + phase * 27, .97f + phase * .3f), .16f, Fade(Ice, alpha));
    }

    private void Dive(Vector2 center, float progress, float release, float alpha)
    {
        if (!Fits(450)) return;
        Color purple = new(.64f, .27f, 1f, alpha);
        Color pink = new(1f, .45f, .82f, alpha);
        // 长前摇按相对进度加速。收尾延续最后角度，避免奖励生效时旋涡跳回原点。
        float phase = progress * 100 + release * 30;
        for (int j = 0; j < 5; j++)
        {
            Vector2 previous = default;
            for (int i = 0; i < 55; i++)
            {
                float f = i / 54f;
                Vector2 q = Ray(j * 72 + f * 194 - phase * (2 + 2 * progress),
                    .49f + (1 - f) * 2.39f + release * 1.4f);
                q.y *= .62f;
                q += center;
                if (i > 0) Stroke(previous, q, .02f + f * .065f, Fade(j % 2 == 0 ? purple : pink, Math.Min(1, f * 2) * .76f));
                if (i % 11 == 1) Spark(q, .11f, Fade(Ice, alpha));
                previous = q;
            }
        }
        for (int j = 0; j < 38; j++)
        {
            float f = (j * .37f + phase * .018f) % 1;
            Spark(center + Ray(j * 137 + phase, 3.13f - 2.39f * f), .045f + .067f * f, Fade(Ice, alpha * f));
        }
        if (release > 0)
        {
            Band(center, .52f + release * 2.62f, 0, 360, .055f, purple, 48);
            Spark(center + new Vector2(0, 1 + release * .64f), .51f, Fade(Amber, alpha));
        }
    }

    internal void DashLine(Vector2 from, Vector2 to, float alpha)
    {
        if (!Fits(3)) return;
        Vector2 delta = to - from;
        float length = delta.magnitude;
        if (length < .001f || length > 1.6f) return;
        Vector2 side = new Vector2(-delta.y, delta.x) * (.22f / length);
        for (int k = -1; k <= 1; k++)
            Stroke(from + side * k, to + side * k, k == 0 ? .073f : .027f, Fade(k == 0 ? Ice : Sky, alpha));
    }

    internal void DashRing(Vector2 point, float phase, bool arrived)
    {
        if (Fits(36)) Band(point, .39f + phase * .88f, 0, 360, .06f, Fade(arrived ? Ice : Sky, 1 - phase), 36);
    }
}
