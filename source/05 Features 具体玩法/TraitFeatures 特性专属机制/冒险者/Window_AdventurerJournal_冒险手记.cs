using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits;

/// <summary>窗口固定绑定打开时的角色。预览只读，不借用实际严重度来切换阶段。</summary>
internal sealed partial class Window_AdventurerJournal : Window_QingBase
{
    private readonly HediffComp_QuestProgress comp;
    private readonly Pawn pawn;
    private readonly List<AdventurerStage> ranks;
    private AdventurerProgress Data => comp.Data;
    private int Current => comp.Props.RankFor(Data.wins);
    private int selected;
    private bool history;
    private Vector2 leftScroll, rightScroll, logScroll;
    private static readonly Color Gold = new(1f, 0.82f, 0.46f);
    private static readonly Color Jade = new(0.46f, 0.88f, 0.76f);
    private static readonly Color Red = new(1f, 0.56f, 0.5f);
    private static readonly Color Muted = new(0.72f, 0.78f, 0.83f);
    private static readonly Color Panel = new(0.09f, 0.125f, 0.15f);
    private static string T(string key) => ("QING_Adventurer_" + key).Translate().ToString();

    internal Window_AdventurerJournal(HediffComp_QuestProgress source)
    {
        comp = source;
        pawn = source.Pawn;
        ranks = source.Props.Ranks;
        selected = Current;
        leftScroll.y = Math.Max(0, (selected - 6) * 33);
        doCloseButton = false;
        resizeable = false;
        absorbInputAroundWindow = true;
    }

    public override Vector2 InitialSize => new(Math.Min(UI.screenWidth - 20f, 860f), Math.Min(UI.screenHeight - 20f, 650f));

    private static void Line(Rect rect, string value, Color color, string tip = null)
    {
        string visible = value.Truncate(rect.width);
        Widgets.Label(rect, visible.Colorize(color));
        if (tip != null || visible != value)
            TooltipHandler.TipRegion(rect, visible != value && tip != null && !tip.StartsWith(value, StringComparison.Ordinal)
                ? value + "\n" + tip : tip ?? value);
    }

    public override void DoWindowContents(Rect area)
    {
        if (!comp.Available) { Close(); return; }
        var font = Text.Font;
        var anchor = Text.Anchor;
        try
        {
            float w = area.width;
            int current = Current, max = ranks.Count - 1;
            selected = Math.Clamp(selected, 0, Math.Min(current + 1, max));
            Text.Anchor = TextAnchor.MiddleLeft;
            Text.Font = GameFont.Medium;
            Line(new Rect(0, 0, w - 36, 34), T("Journal") + "   /   " + pawn.LabelShortCap, Gold);
            Widgets.DrawBoxSolid(new Rect(0, 42, w, 108), Panel);
            GUI.DrawTexture(new Rect(6, 44, 96, 100), PortraitsCache.Get(pawn, new Vector2(96, 100), Rot4.South));
            Line(new Rect(110, 45, w - 235, 34), ranks[current].label, Gold, ranks[current].description);
            Text.Font = GameFont.Small;
            Line(new Rect(w - 116, 48, 110, 28), "QING_Adventurer_Rank".Translate(current).ToString(), Muted);
            int goal = Math.Max(1, ranks[max].threshold);
            var bar = new Rect(110, 89, w - 222, 9);
            Widgets.DrawBoxSolid(bar, new Color(0.22f, 0.27f, 0.3f));
            bar.width *= Math.Min(1f, (float)Data.wins / goal);
            Widgets.DrawBoxSolid(bar, current == max ? Gold : Jade);
            Line(new Rect(w - 98, 78, 96, 30), $"{Math.Min(Data.wins, goal)} / {goal}", Gold);
            string next = current == max ? T("Max") :
                "QING_Adventurer_Next".Translate(ranks[current + 1].threshold - Data.wins, ranks[current + 1].label).ToString();
            Line(new Rect(110, 108, w - 124, 32), next, current == max ? Gold : Jade, T("Rules"));
            for (int i = 0; i < 2; i++)
            {
                Rect tab = new(i * 155, 158, 150, 32);
                if (Widgets.ButtonText(tab, T(i == 0 ? "Ranks" : "History"))) history = i == 1;
                if (history == (i == 1)) Widgets.DrawBoxSolid(new Rect(tab.x, tab.yMax, tab.width, 3), Gold);
            }
            var body = new Rect(0, 201, w, area.height - 240);
            if (history) DrawHistory(body);
            else DrawRanks(body, current);
            int recentWins = Data.wins - Data.legacyWins;
            int samples = recentWins + Data.losses;
            string rate = samples > 0 ? (recentWins / (float)samples).ToString("P1") : "—";
            string totals = "QING_Adventurer_Totals".Translate(Data.wins, Data.losses, rate, current, max).ToString();
            Line(new Rect(0, area.height - 33, w, 30), totals, Muted,
                Data.legacyWins > 0 ? "QING_Adventurer_Legacy".Translate(Data.legacyWins).ToString() : T("Rules"));
        }
        finally { Text.Font = font; Text.Anchor = anchor; }
    }

    private void DrawRanks(Rect area, int current)
    {
        float left = Math.Min(282, area.width * 0.37f);
        Rect list = new(area.x, area.y, left, area.height);
        Widgets.DrawBoxSolid(list, Panel);
        int last = Math.Min(current + 1, ranks.Count - 1);
        Rect canvas = new(0, 0, left - 18, (last + 1) * 33);
        Widgets.BeginScrollView(list, ref leftScroll, canvas);
        try
        {
            for (int i = 0; i <= last; i++)
            {
                Rect row = new(0, i * 33, canvas.width, 32);
                if (i == selected) Widgets.DrawBoxSolid(row, new Color(0.24f, 0.31f, 0.34f));
                Widgets.DrawHighlightIfMouseover(row);
                Color c = i == current ? Gold : i > current ? Muted : Jade;
                Line(new Rect(8, row.y, 30, 32), i.ToString("00"), c);
                Line(new Rect(42, row.y, row.width - 86, 32), ranks[i].label, c);
                Line(new Rect(row.width - 38, row.y, 38, 32), ranks[i].threshold.ToString(), c);
                if (Widgets.ButtonInvisible(row)) { selected = i; rightScroll = Vector2.zero; }
            }
        }
        finally { Widgets.EndScrollView(); }
        DrawDetails(new Rect(left + 12, area.y, area.width - left - 12, area.height), current);
    }

    private void DrawHistory(Rect area)
    {
        string title = Data.legacyWins > 0 ? "QING_Adventurer_Legacy".Translate(Data.legacyWins).ToString()
            : "QING_Adventurer_Recent".Translate(comp.Props.historyLimit).ToString();
        Line(new Rect(0, area.y, area.width, 30), title, Muted);
        area.yMin += 34;
        if (Data.history.Count == 0) { Line(area, T("Empty"), Muted); return; }
        Rect canvas = new(0, 0, area.width - 18, Data.history.Count * 66);
        Widgets.BeginScrollView(area, ref logScroll, canvas);
        try
        {
            float y = 0;
            foreach (var entry in Data.history)
            {
                Widgets.DrawBoxSolid(new Rect(0, y, canvas.width, 62), Panel);
                Line(new Rect(10, y, 90, 30), T(entry.success ? "Win" : "Fail"), entry.success ? Jade : Red);
                Line(new Rect(100, y, canvas.width - 110, 30), entry.name, Color.white);
                Line(new Rect(10, y + 30, canvas.width * 0.53f, 26), GenDate.DateFullStringAt(entry.ticksAbs, Vector2.zero), Muted);
                var rank = ranks.Find(r => r.rankId == entry.promotion);
                if (rank != null && ranks.IndexOf(rank) <= Current)
                    Line(new Rect(canvas.width * 0.56f, y + 30, canvas.width * 0.43f, 26), rank.label, Gold);
                y += 66;
            }
        }
        finally { Widgets.EndScrollView(); }
    }
}
