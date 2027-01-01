#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using QING_Traits.PatchSystem.UI;
using QING_Traits.TraitPool;
using QING_Traits.TraitRaritySystem;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits.EventSystem;

/// <summary>仅供事件信使用。窗口打开后才首次访问贴图，缺少基本组件时沿用旧信纸。</summary>
internal static class QingTraitCardDrawing
{
    private static Texture2D? Load(string path) => ContentFinder<Texture2D>.Get("UI/DestinyLetter/" + path, false);
    private static readonly Texture2D? Paper = Load("Letter/Parchment");
    private static readonly Texture2D? Frame = Load("Letter/LetterFrame");
    internal static readonly Texture2D? Ribbon = Load("Letter/TitleRibbon");
    internal static readonly Texture2D? Portrait = Load("Letter/PortraitFrame");
    internal static readonly Texture2D? Compass = Load("Letter/CompassWatermark");
    internal static readonly Texture2D? Divider = Load("Decorations/Divider");
    internal static readonly Texture2D? Star = Load("Decorations/Star");
    internal static readonly Texture2D? Primary = Load("Buttons/Primary");
    internal static readonly Texture2D? Secondary = Load("Buttons/Secondary");
    internal static readonly Texture2D? CloseIcon = Load("Buttons/Close");
    private static readonly Texture2D? Seal = Load("Decorations/WaxSeal");
    private static readonly Texture2D? Glow = Load("Effects/Glow");
    private static readonly Texture2D? Sparkle = Load("Effects/Sparkle");
    private static readonly Texture2D? Light = Load("Effects/LightSweep");
    private static readonly Texture2D? Universal = Load("Illustrations/Categories/Universal");
    private static readonly Texture2D? Phoenix = Load("Illustrations/Unique/Phoenix");
    private static readonly Dictionary<RarityType, Texture2D?> Faces = new();
    private static readonly string[] Categories =
        ["Combat", "Industrial", "Production", "Social", "Spiritual", "Survival", "Constitution", "Experience", "Personality"];

    static QingTraitCardDrawing()
    {
        foreach (var rank in new[] { RarityType.B, RarityType.N, RarityType.R, RarityType.SR, RarityType.SSR, RarityType.UR })
            Faces[rank] = Load("Cards/Card_" + rank);
    }

    internal static bool Ready => Paper != null && Frame != null && Ribbon != null && Primary != null &&
        Secondary != null && Seal != null && Faces[RarityType.N] != null;

    internal static readonly Color Gold = new(1f, .84f, .49f);
    internal static readonly Color Cream = new(1f, .94f, .81f);
    internal static readonly Color Ink = new(.25f, .13f, .06f);

    internal static void Paint(Rect area, Texture? image, Color tint)
    {
        if (image == null || Event.current.type != EventType.Repaint) return;
        Color old = GUI.color;
        try
        {
            GUI.color = tint;
            GUI.DrawTexture(area, image);
        }
        finally { GUI.color = old; }
    }

    // 360×512 信框按源图四角切片，横向只延长直边。中心透明区无需绘制。
    internal static void Background(Rect rect)
    {
        if (Event.current.type != EventType.Repaint) return;
        Paint(rect.ContractedBy(5f), Paper, Color.white);
        const float corner = 92f;
        const float u = 86f / 360f, v = 86f / 512f;
        Span<float> x = [rect.x, rect.x + corner, rect.xMax - corner, rect.xMax];
        Span<float> y = [rect.y, rect.y + corner, rect.yMax - corner, rect.yMax];
        ReadOnlySpan<float> s = [0f, u, 1f-u, 1f];
        ReadOnlySpan<float> t = [0f, v, 1f-v, 1f];
        for (int row = 0; row < 3; row++)
            for (int col = 0; col < 3; col++)
            {
                if (row == 1 && col == 1) continue;
                GUI.DrawTextureWithTexCoords(new Rect(x[col], y[row], x[col+1]-x[col], y[row+1]-y[row]), Frame!,
                    new Rect(s[col], 1f-t[row+1], s[col+1]-s[col], t[row+1]-t[row]), true);
            }
    }

    internal sealed class Card
    {
        internal readonly Texture2D? Face, Illustration;
        internal readonly string Name;
        internal readonly Color BackgroundTint, Tint;
        internal readonly bool Radiant;
        internal Card(Trait trait)
        {
            var def = trait.def;
            var rank = TraitColorLoader.HasPanelRarity(def, trait.Degree)
                ? TraitColorLoader.GetTraitRarityType(def, trait.Degree) : RarityType.Unset;
            Face = Faces.GetValueOrDefault(rank) ?? Faces[RarityType.N];
            Radiant = rank is RarityType.SSR or RarityType.UR;
            // 沿用角色卡的逐等级颜色。压暗底色，避免白、橙等浅底吞掉版画细线。
            Color color = TraitColorCache.GetTraitColor(trait);
            if (color.a <= 0f) color = new Color(.38f,.42f,.5f);
            BackgroundTint = new Color(color.r*.43f, color.g*.43f, color.b*.43f, .88f);
            Tint = new Color(.82f+.18f*color.r, .79f+.21f*color.g, .74f+.26f*color.b);
            // 固定优先级，避免多标签特性因集合枚举顺序改变插图。
            var tags = TraitPoolRegistry.GetTagsFor(def);
            string? category = Categories.FirstOrDefault(c => tags.Contains("QING_TraitTag_" + c));
            Illustration = (def.defName == "QING_HX" ? Phoenix :
                category == null ? null : Load("Illustrations/Categories/" + category)) ?? Universal;
            Name = (trait.LabelCap ?? trait.CurrentData.label ?? def.defName).StripTags();
        }
    }

    internal static void Line(Rect r, string text, Color ink, GameFont font = GameFont.Small,
        TextAnchor anchor = TextAnchor.MiddleCenter)
    {
        using (QingUI.With(ink, font, anchor))
        {
            if (font == GameFont.Medium && Text.CalcSize(text).x > r.width) Text.Font = GameFont.Small;
            Widgets.Label(r, text.Truncate(r.width));
        }
    }

    internal static Rect DrawCard(Rect r, Card card, bool selected, bool hover, bool owned)
    {
        float w = r.width, h = r.height;
        if (selected)
        {
            Paint(r.ExpandedBy(36f), Glow, Gold);
            Paint(new Rect(r.x-5,r.y-8,w+10,20), Light, Gold);
            Paint(new Rect(r.x-5,r.yMax-12,w+10,20), Light, Gold);
        }
        Paint(r, card.Face, hover && !owned || selected ? Color.white : new Color(.94f,.94f,.94f));
        float emblem = h*.078f;
        Paint(new Rect(r.center.x-emblem/2,r.y+h*.034f,emblem,emblem), Star, Color.white);
        Rect art = new(r.x+w*.049f,r.y+h*.143f,w*.902f,h*.646f);
        Widgets.DrawBoxSolidWithOutline(art, card.BackgroundTint, QingUI.Alpha(card.Tint,.35f), 1);
        Paint(art, Glow, QingUI.Alpha(card.Tint,.14f));
        float size = art.height;
        Paint(new Rect(art.center.x-size/2,art.y,size,size), card.Illustration, card.Tint);
        if (card.Radiant || selected)
        {
            float pulse = .56f + .28f * Mathf.Sin(Time.realtimeSinceStartup * 2.5f);
            Paint(new Rect(r.x+w*.13f,r.y+h*.24f,18,18), Sparkle, QingUI.Alpha(card.Tint,pulse));
            Paint(new Rect(r.center.x-w*.31f,r.y+h*.815f-7,w*.62f,14), Light, QingUI.Alpha(card.Tint,pulse));
        }
        if (owned)
        {
            Widgets.DrawBoxSolid(r.ContractedBy(4), new Color(0,0,0,.55f));
            Line(new Rect(art.x,art.yMax-30,art.width,28),"QING_Mail_AlreadyOwned".Translate().ToString(),Gold);
        }
        Rect name = new(r.x+w*.115f,r.y+h*.821f,w*.77f,h*.142f);
        bool overName = Mouse.IsOver(name);
        Line(name, card.Name, overName ? Gold : card.Tint, GameFont.Medium);
        if (overName)
            Paint(new Rect(name.x,name.yMax-8,name.width,12), Light, Gold);
        if (selected)
        {
            float seal = w*.215f;
            Paint(new Rect(r.xMax-seal+3,r.y-4,seal,seal), Seal, Color.white);
        }
        return name;
    }
}
