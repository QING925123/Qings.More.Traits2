#nullable enable
using System;
using UnityEngine;
using Verse;

namespace QING_Traits;

internal sealed class Gizmo_Perception : Gizmo
{
    private readonly HediffComp_Perception owner;
    private float trail;
    private int lastDraw;
    private int lastValue = -1, lastMax = -1;
    private string amount = "";
    private static readonly Color Ink = new(0.97f, 0.94f, 1f);
    private static readonly Color Lilac = new(0.82f, 0.73f, 1f);
    private static readonly Color Rose = new(1f, 0.63f, 0.75f);

    internal Gizmo_Perception(HediffComp_Perception owner)
    {
        this.owner = owner;
        Order = 9f;
    }

    public override float GetWidth(float maxWidth) => Math.Min(216f, maxWidth);
    public override bool GroupsWith(Gizmo other) => false;
    public override void ProcessInput(Event ev) => owner.Toggle();
    private static string T(string key) => ("QING_Perception_" + key).Translate().ToString();

    public override GizmoResult GizmoOnGUI(Vector2 topLeft, float maxWidth, GizmoRenderParms parms)
    {
        var r = owner.Reserve;
        int now = Find.TickManager.TicksGame;
        bool locked = r.Locked(now);
        bool active = r.active;
        float w = GetWidth(maxWidth), x = topLeft.x, y = topLeft.y;
        Rect box = new(x, y, w, 75f);
        bool hover = Mouse.IsOver(box);
        bool available = !locked && (active || (r.charge > 0 && owner.Available));
        float points = Math.Max(0, r.charge) / 60f;
        float ratio = locked ? 1f - (r.unlockAt - now) / (float)owner.Config.cooldownTicks
            : Math.Clamp(points / Math.Max(1, r.Maximum), 0f, 1f);
        bool low = active && ratio <= 0.25f;
        Color accent = low ? Rose : Lilac;
        float pulse = 0.5f + 0.5f * MathF.Sin(now * 0.065f);
        var oldColor = GUI.color;
        var oldFont = Text.Font;
        var oldAnchor = Text.Anchor;
        try
        {
            GUI.color = new Color(1f, 1f, 1f);
            GUI.DrawTexture(box, PerceptionArt.Sky);
            Widgets.DrawBoxSolid(new Rect(x, y, w, 1f), new Color(accent.r, accent.g, accent.b,
                hover ? 1f : active ? 0.55f + pulse * 0.4f : 0.38f));
            GUI.color = locked ? new Color(0.62f, 0.57f, 0.74f) : accent;
            GUI.DrawTexture(new Rect(x + 6, y + 2, 29, 29), PerceptionArt.Iris);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = Ink;
            Widgets.Label(new Rect(x + 38, y + 1, w - 110, 29), T("Name"));
            Text.Anchor = TextAnchor.MiddleRight;
            int value = (int)Math.Ceiling(points);
            if (lastValue != value || lastMax != r.Maximum)
            {
                lastValue = value;
                lastMax = r.Maximum;
                amount = $"{value} / {r.Maximum}";
            }
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(x + w - 84, y + 2, 74, 28),
                locked ? $"{(r.unlockAt - now) / 2500f:0.00} h" : amount);

            float width = w - 22;
            float left = x + 11, top = y + 34;
            Widgets.DrawBoxSolid(new Rect(left - 1, top - 1, width + 2, 13), new Color(0.06f, 0.04f, 0.12f));
            trail = locked ? ratio : Math.Max(ratio, trail - Math.Max(0, now - lastDraw) / 90f);
            lastDraw = now;
            if (trail > ratio)
                Widgets.DrawBoxSolid(new Rect(left, top, width * trail, 11), new Color(0.52f, 0.39f, 0.68f));
            GUI.color = low ? Rose : locked ? new Color(0.65f, 0.6f, 0.8f) : Ink;
            if (ratio > 0f) GUI.DrawTexture(new Rect(left, top, width * ratio, 11), PerceptionArt.Ramp);
            for (int i = 1; i < 8; i++)
                Widgets.DrawBoxSolid(new Rect(left + width * i / 8f, top, 1, 11),
                    new Color(0.13f, 0.09f, 0.24f, i % 2 == 0 ? 0.55f : 0.24f));
            if (!locked && ratio > 0f)
            {
                GUI.color = new Color(1, 1, 1, active ? 0.72f + 0.28f * pulse : 0.85f);
                GUI.DrawTexture(new Rect(left + width * ratio - 10, top - 4.5f, 20, 20), PerceptionArt.Star);
            }
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = accent;
            string status = locked ? T("Cooling") : low ? T("Low") : active ? $"-{owner.Config.drainPerSecond}/s"
                : now < r.recoverAt ? $"{(r.recoverAt - now) / 60f:0.0} s"
                : ratio < 1 ? $"+{r.Maximum * owner.Config.recoveryPercent / 100f:0.##}/s" : T("Ready");
            Widgets.Label(new Rect(left, y + 48, width * 0.55f, 24), status);
            Rect button = new(x + w - 79, y + 50, 69, 20);
            Widgets.DrawBoxSolid(button, new Color(0.76f, 0.62f, 1f, hover && available ? 0.35f : 0.16f));
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = available ? Ink : Lilac;
            Widgets.Label(button, T(locked ? "Locked" : active ? "Off" : available ? "On" : "Disabled"));
            if (hover)
                TooltipHandler.TipRegion(box, T("Name") + "  " + amount + "\n\n" + T("Tip") +
                    (locked ? "\n" + T("Cooling") + $"  {(r.unlockAt - now) / 2500f:0.00} h" : ""));
            if (available && Widgets.ButtonInvisible(box, false))
                return new GizmoResult(GizmoState.Interacted, Event.current);
            return new GizmoResult(GizmoState.Clear);
        }
        finally
        {
            GUI.color = oldColor;
            Text.Font = oldFont;
            Text.Anchor = oldAnchor;
        }
    }
}

// 一次生成静态星空、虹膜和星芒。绘制时只改变大小和色调，不创建纹理。
[StaticConstructorOnStartup]
internal static class PerceptionArt
{
    internal static readonly Texture2D Sky = Create(432, 150, (x, y) =>
    {
        float glow = MathF.Exp(-4 * (x * x + (y - 0.65f) * (y - 0.65f)));
        float sparkle = 0;
        for (int i = 1; i <= 29; i++)
        {
            float dx = (x - (i * 71 % 101) / 101f) * 216;
            float dy = (y - (i * 29 % 79) / 79f) * 75;
            sparkle += Math.Max(0, 1 - (dx * dx + dy * dy) / 1.5f) * 0.45f;
        }
        float edge = x < 0.005f || x > 0.995f || y < 0.014f ? 0.24f : 0;
        float l = edge + sparkle + glow * 0.11f;
        return new Color(0.095f + l, 0.07f + l * 0.8f, 0.17f + l * 1.5f, 0.97f);
    });
    internal static readonly Texture2D Ramp = Create(256, 22, (x, y) =>
    {
        float f = x * 0.38f + y * 0.13f + (y > 0.90f ? 0.18f : 0);
        return new Color(0.49f + f, 0.34f + f, 0.92f + x * 0.08f);
    });
    internal static readonly Texture2D Star = Create(64, 64, (x, y) => Light(x, y, false));
    internal static readonly Texture2D Iris = Create(96, 96, (x, y) => Light(x, y, true));

    private static Color Light(float x, float y, bool iris)
    {
        x = Math.Abs(2 * x - 1);
        y = Math.Abs(2 * y - 1);
        float d = MathF.Sqrt(x * x + y * y);
        float a = MathF.Exp(-6 * d * d) * 0.52f + Math.Max(0, 1 - 16 * x * y - d) * 2;
        if (iris)
        {
            if (Math.Abs(d - 0.87f) < 0.027f && x > 0.12f && y > 0.12f) a = 0.8f;
            if (Math.Abs(y - 0.4f + 0.74f * x * x) < 0.047f && x < 0.76f) a = 1;
        }
        return new Color(1, 1, 1, Math.Min(1, a));
    }

    private static Texture2D Create(int w, int h, Func<float, float, Color> pixel)
    {
        var texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
        var colors = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                colors[y * w + x] = pixel((x + 0.5f) / w, (y + 0.5f) / h);
        texture.SetPixels(colors);
        texture.Apply();
        return texture;
    }
}
