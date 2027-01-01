#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using static QING_Traits.TraitThoughtFormatter;

namespace QING_Traits;

/// <summary>第三栏独立保存滚动与折叠状态。只有开窗和折叠变化时重测行高。</summary>
internal sealed class TraitThoughtPanel
{
    private readonly TraitThoughtFacts facts;
    private readonly HashSet<string> opened = [];
    private readonly List<(string Text, float Height, Color Color, string? Button)> lines = [];
    private Vector2 scroll;
    private readonly float width;
    internal float Height { get; private set; }
    internal static readonly Color Violet = new(.79f,.72f,1f);
    private static readonly Color Normal = new(.94f,.92f,.85f);

    internal TraitThoughtPanel(TraitThoughtFacts facts, float width)
    {
        this.facts = facts;
        this.width = width;
        Measure();
    }

    private void Measure()
    {
        lines.Clear();
        Height = 4;
        void Line(string text, Color color, string? button = null, float padding = 8f)
        {
            float h = Text.CalcHeight(text,width-48f-(button != null && text.StartsWith("[") ? 19f : 0f)) + padding;
            lines.Add((text,h,color,button));
            Height += h;
        }
        foreach (var group in facts.Groups)
        {
            Color ink = group.Key switch {
                "Good" => new(.49f,.88f,.84f),
                "Lost" => new(.97f,.79f,.49f),
                _ => Violet
            };
            if (group.Cards is { } cards)
            {
                bool collapsed = opened.Contains("hide:" + group.Key);
                Line((collapsed ? "[+]" : "[−]") + group.Title,ink,"hide:" + group.Key,12);
                if (collapsed) continue;
                for (int i=0;i<cards.Length;i++)
                {
                    var card = cards[i];
                    string? id = card.Detail.Length == 0 ? null : group.Key + ":" + i;
                    bool show = id != null && opened.Contains(id);
                    Line((id == null ? "" : show ? "[−]" : "[+]") + card.Heading, Normal,id,4);
                    if (card.Hint.Length != 0) Line(card.Hint,new Color(.73f,.79f,.84f),null,10);
                    if (show)
                        foreach (var part in card.Detail.Split('\n'))
                            Line(part,new Color(.78f,.84f,.89f),null,6);
                }
                continue;
            }
            Line(group.Title,ink,null,12);
            bool expanded = opened.Contains(group.Key);
            int total = group.Rows.Length;
            int count = group.Foldable && !expanded ? Math.Min(4,total) : total;
            for (int i = 0; i < count; i++)
                Line((group.Foldable && group.Rows[i].Length < 28 ? "· " : "") + group.Rows[i], Normal);
            if (group.Foldable && total > 4)
                Line(expanded ? L("Less") : L("More",(total-4).ToString()),ink,group.Key);
        }
    }

    // 折叠后限制旧偏移，避免收起长列表时留下空白页。
    private void Toggle(string key, float h)
    {
        if (!opened.Add(key)) opened.Remove(key);
        Measure();
        scroll.y = Math.Clamp(scroll.y,0,Math.Max(0,Height-h+112));
    }

    internal bool Draw(float h)
    {
        string? toggle = null;
        float y = 4;
        Widgets.BeginScrollView(new Rect(16,77,width-20,h-112),ref scroll,new Rect(0,0,width-48,Height));
        try
        {
            foreach (var row in lines)
            {
                var rect = new Rect(0,y,width-48,row.Height);
                GUI.color = row.Button != null && Mouse.IsOver(rect) ? Color.white : row.Color;
                Text.Anchor = TextAnchor.UpperLeft;
                // 标记单独占位，长标题换行时不会只剩一个孤立的加减号。
                if (row.Button != null && row.Text.StartsWith("["))
                {
                    Widgets.Label(new Rect(0,y,19,row.Height),row.Text[1].ToString());
                    Widgets.Label(new Rect(19,y,rect.width-19,row.Height),row.Text.Substring(3));
                }
                else Widgets.Label(rect,row.Text);
                if (row.Button != null && Widgets.ButtonInvisible(rect)) toggle = row.Button;
                y += row.Height;
            }
        }
        finally { GUI.color = Color.white; Widgets.EndScrollView(); }
        if (toggle == null) return false;
        Toggle(toggle,h);
        return true;
    }
}
