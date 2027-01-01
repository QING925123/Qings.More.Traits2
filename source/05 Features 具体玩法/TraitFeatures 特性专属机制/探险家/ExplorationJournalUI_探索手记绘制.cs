using System;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits;

/// <summary>探索手记的绘制与交互。图鉴按可见行取卡片，三个滚动区域在切页后归零。</summary>
internal sealed partial class Window_ExplorationJournal
{
    private static readonly Color Gold = new(1f, .82f, .48f);
    private static readonly Color Jade = new(.47f, .9f, .74f);
    private static readonly Color Muted = new(.71f, .78f, .81f);
    private static readonly Color Panel = new(.085f, .13f, .15f);
    private static readonly Color Accent = new(.15f, .26f, .28f);
    private readonly string locate = T("Locate"), empty = T("Empty"), currentMax = T("CurrentMax");

    public override Vector2 InitialSize => new(Math.Min(UI.screenWidth - 20, 950), Math.Min(UI.screenHeight - 20, 720));

    private static void Line(Rect rect, string text, Color tint, string tip = null)
    {
        string visible = text.Truncate(rect.width);
        Widgets.Label(rect, visible.Colorize(tint));
        if (visible != text || tip != null)
            TooltipHandler.TipRegion(rect, visible != text ? text + (tip == null ? "" : "\n" + tip) : tip);
    }

    private static void Bar(Rect rect, float progress)
    {
        Widgets.DrawBoxSolid(rect, Accent);
        rect.width *= Math.Clamp(progress, 0, 1);
        if (rect.width > 0) Widgets.DrawBoxSolid(rect, Jade);
    }

    public override void DoWindowContents(Rect area)
    {
        if (Hediff_Exploration.For(entry.pawn) != entry) { Close(); return; }
        var font = Text.Font;
        var anchor = Text.Anchor;
        try
        {
            Text.Anchor = TextAnchor.MiddleLeft;
            float w = area.width;
            Widgets.DrawBoxSolid(new Rect(0, 0, w, 108), Panel);
            float art = Math.Min(310, w * .34f);
            ExplorationJournalArt.Draw(new Rect(w - art, 0, art, 108), 0);
            GUI.DrawTexture(new Rect(5, 3, 96, 102), PortraitsCache.Get(entry.pawn, new Vector2(96, 102), Rot4.South));
            Text.Font = GameFont.Medium;
            Line(new Rect(110, 5, w - art - 120, 36), title, Gold);
            Text.Font = GameFont.Small;
            Bar(new Rect(112, 53, w - art - 209, 7), completion);
            Line(new Rect(w - art - 84, 42, 83, 28), count, Jade);
            Line(new Rect(110, 72, w - art - 117, 27), summary, Muted);
            float step = w / 4;
            for (int i = 0; i < tabs.Length; i++)
            {
                var tab = new Rect(step * i, 117, step - 3, 36);
                Widgets.DrawBoxSolid(tab, page == i || Mouse.IsOver(tab) ? Accent : Panel);
                Line(new Rect(tab.x + 12, tab.y, tab.width - 16, 36), tabs[i], page == i ? Gold : Muted);
                if (page == i) Widgets.DrawBoxSolid(new Rect(tab.x, 151, tab.width, 2), Gold);
                if (Widgets.ButtonInvisible(tab)) { page = i; scrollPosition = Vector2.zero; }
            }
            var body = new Rect(0, 163, w, area.height - 163);
            if (page == 0) DrawInsights(body);
            else if (page == 3) DrawTotals(body);
            else DrawAtlas(body);
        }
        finally { Text.Font = font; Text.Anchor = anchor; }
    }

    private void DrawInsights(Rect body)
    {
        float left = Math.Min(310, body.width * .36f);
        for (int i = 0; i < filters.Length; i++)
        {
            float step = left / 3;
            var tab = new Rect(i * step, body.y, step - 2, 30);
            if (filter == i || Mouse.IsOver(tab)) Widgets.DrawBoxSolid(tab, Accent);
            Line(new Rect(tab.x + 5, tab.y, tab.width - 6, 30), filters[i], filter == i ? Jade : Muted);
            if (Widgets.ButtonInvisible(tab)) { filter = i; Layout(); }
        }
        Rect view = new(0, body.y + 36, left, body.height - 36);
        float width = left - 18;
        Chapter toggle = null;
        Widgets.BeginScrollView(view, ref scrollPosition, new Rect(0, 0, width, menu.Count * 37));
        try
        {
            for (int i = Math.Max(0, (int)(scrollPosition.y / 37)); i < menu.Count && i * 37 < scrollPosition.y + view.height; i++)
            {
                var (chapter, item) = menu[i];
                Rect rect = new(0, i * 37, width, 35);
                if (item == null)
                {
                    Widgets.DrawBoxSolid(rect, Panel);
                    Line(new Rect(7, rect.y, width - 10, 35), (chapter.Folded ? "▶  " : "▼  ") + chapter.Title, Gold);
                    if (Widgets.ButtonInvisible(rect)) toggle = chapter;
                    continue;
                }
                if (item == selected || Mouse.IsOver(rect)) Widgets.DrawBoxSolid(rect, Accent);
                if (item == selected) Widgets.DrawBoxSolid(new Rect(0, rect.y, 3, 35), Jade);
                Line(new Rect(14, rect.y, width - 18, 35), (item.Earned ? "✓  " : "○  ") + item.Name, item.Earned ? Jade : Muted);
                if (Widgets.ButtonInvisible(rect)) selected = item;
            }
        }
        finally { Widgets.EndScrollView(); }
        if (toggle != null) { toggle.Folded = !toggle.Folded; Layout(); }
        Rect pane = new(left + 12, body.y, body.width - left - 12, body.height);
        Widgets.DrawBoxSolid(pane, Panel);
        if (selected == null) { Line(pane.ContractedBy(15), empty, Muted); return; }
        float h = Math.Clamp(pane.height - 185, 28, Math.Max(28, pane.width * .56f));
        ExplorationJournalArt.Draw(new Rect(pane.x, pane.y, pane.width, h), selected.Scene);
        float x = pane.x + 16, y = pane.y + h + 8, w = pane.width - 32;
        Text.Font = GameFont.Medium;
        Line(new Rect(x, y, w - 100, 35), selected.Name, Gold);
        Text.Font = GameFont.Small;
        Line(new Rect(x + w - 94, y, 94, 35), filters[selected.Earned ? 1 : 2], selected.Earned ? Jade : Muted);
        Line(new Rect(x, y + 37, w, 29), selected.Target, Muted);
        Bar(new Rect(x, y + 73, w, 5), selected.Progress);
        Line(new Rect(x, y + 88, w, 32), selected.Effect, selected.Earned ? Jade : Gold);
        if (!selected.Earned) return;
        Line(new Rect(x, y + 128, w - (selected.Tile.HasValue ? 105 : 0), 34), selected.Source, Muted);
        if (selected.Tile is { } tile && Widgets.ButtonText(new Rect(x + w - 95, y + 128, 95, 34), locate))
        {
            Close();
            CameraJumper.TryJump(tile);
        }
    }

    private void DrawAtlas(Rect body)
    {
        var cards = books[page - 1];
        int columns = Math.Max(2, (int)((body.width - 18) / 174));
        float w = (body.width - 18) / columns, h = (w - 8) * 9f / 16f + 68;
        float height = ((cards.Count + columns - 1) / columns) * h;
        Widgets.BeginScrollView(body, ref scrollPosition, new Rect(0, 0, body.width - 18, height));
        try
        {
            int start = Math.Max(0, (int)(scrollPosition.y / h) * columns);
            for (int i = start; i < cards.Count; i++)
            {
                float x = i % columns * w, y = i / columns * h;
                if (y > scrollPosition.y + body.height) break;
                var card = cards[i];
                Widgets.DrawBoxSolid(new Rect(x, y, w - 8, h - 9), Panel);
                card.Art.Draw(new Rect(x, y, w - 8, h - 68), !card.Seen);
                Line(new Rect(x + 8, y + h - 67, w - 21, 29), card.Name, card.Seen ? Gold : Muted);
                Line(new Rect(x + 8, y + h - 40, w - 21, 26), (card.Seen ? "✓  " : "?  ") + card.Type, card.Seen ? Jade : Muted);
            }
        }
        finally { Widgets.EndScrollView(); }
    }

    private void DrawTotals(Rect body)
    {
        float width = body.width - 18;
        float height = totals.Count * 52;
        string last = null;
        foreach (var b in totals)
            if (last != b.Group) { last = b.Group; height += 36; }
        Widgets.BeginScrollView(body, ref scrollPosition, new Rect(0, 0, width, height));
        try
        {
            float y = 0;
            last = null;
            foreach (var bonus in totals)
            {
                if (last != bonus.Group)
                {
                    last = bonus.Group;
                    Widgets.DrawBoxSolid(new Rect(0, y, width, 34), Panel);
                    Line(new Rect(12, y, width - 222, 34), last, Gold);
                    Line(new Rect(width - 200, y, 195, 34), currentMax, Muted);
                    y += 36;
                }
                Line(new Rect(12, y, width * .4f - 18, 50), bonus.Name, Muted, bonus.Sources);
                Rect track = new(width * .4f, y + 22, Math.Max(1, width * .6f - 220), 7);
                Bar(track, bonus.Progress);
                TooltipHandler.TipRegion(new Rect(track.x, y, track.width, 50), bonus.Sources);
                Line(new Rect(width - 200, y, 195, 50), bonus.Amount, Jade, bonus.Sources);
                y += 52;
            }
        }
        finally { Widgets.EndScrollView(); }
    }
}
