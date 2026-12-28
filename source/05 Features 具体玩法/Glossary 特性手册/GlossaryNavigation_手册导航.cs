#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using QING_Traits.TraitRaritySystem;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits;

public partial class Window_GlossaryBook
{
    private sealed record Selection(TraitDef Def, TraitDegreeData Data);
    private sealed record Location(string Id, Vector2 Scroll, Vector2 Browser, Selection? Trait, string Query, Vector2 Results);
    private readonly Stack<Location> history = new();
    private readonly HashSet<string> expanded = [];
    private readonly Dictionary<string, string> chapterTitles = [];
    private bool revealPage;
    private int jumpLine = -1;
    private Selection? selected;
    private string? homeStats;
    private string? version;
    private string Manual(string key) => Localize("QING_Manual_" + key);

    private void NavigateTo(string id) => Visit(id, null);

    private void Visit(string id, Selection? trait)
    {
        if (BookContentDef.GetPage(id) == null) return;
        if (id == currentPageId && selected == trait && query.Length == 0)
        {
            contentScroll = default;
            Reveal();
            return;
        }

        history.Push(new(currentPageId, contentScroll, browserScroll, selected, query, resultsScroll));
        query = "";
        currentPageId = id;
        selected = trait;
        contentScroll = default;
        Reveal();
    }

    private void GoBack()
    {
        if (query.Length > 0) { query = ""; return; }
        if (!history.TryPop(out var previous)) return;
        currentPageId = previous.Id;
        selected = previous.Trait;
        contentScroll = previous.Scroll;
        browserScroll = previous.Browser;
        query = previous.Query;
        UpdateMatches();
        resultsScroll = previous.Results;
        Reveal();
    }

    private void Reveal()
    {
        jumpLine = -1;
        detailLines = null;
        revealPage = true;
        if (BookContentDef.GetPage(currentPageId)?.parentId is string parent) expanded.Add(parent);
    }

    private void OpenOutline(List<MarkdownLine> article)
    {
        var options = new List<FloatMenuOption>();
        for (int i = 0; i < article.Count; i++)
        {
            if (article[i].Type is not (MarkdownLineType.Header2 or MarkdownLineType.Header3)) continue;
            int target = i;
            options.Add(new FloatMenuOption(article[i].Text, () => jumpLine = target));
        }
        if (options.Count > 0) Find.WindowStack.Add(new FloatMenu(options));
    }

    private static void Caption(Rect r, string label, Color color, bool centered = false)
    {
        var old = GUI.color;
        var anchor = Text.Anchor;
        GUI.color = color;
        Text.Anchor = centered ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
        Widgets.Label(r, label.Truncate(r.width));
        Text.Anchor = anchor;
        GUI.color = old;
    }

    private static bool PaperButton(Rect r, string label, bool active = false, bool centered = false)
    {
        Widgets.DrawBoxSolid(r, active ? QingBookTheme.RowActiveBg :
            Mouse.IsOver(r) ? QingBookTheme.RowHoverBg : QingBookTheme.PaperBgAlt);
        if (active) Widgets.DrawBoxSolid(new Rect(r.x, r.y, 3f, r.height), QingBookTheme.Gilding);
        Caption(new Rect(r.x + 9f, r.y, r.width - 18f, r.height), label,
            active || centered ? QingBookTheme.TextHeading : QingBookTheme.TextBody, centered);
        if (Text.CalcSize(label).x > r.width - 18f) TooltipHandler.TipRegion(r, label);
        return Widgets.ButtonInvisible(r);
    }

    private void DrawSidebar(Rect rect)
    {
        var font = Text.Font;
        Text.Font = GameFont.Small;
        Widgets.DrawBoxSolidWithOutline(rect, QingBookTheme.PaperBgAlt, QingBookTheme.InkEdge, 1);
        var view = rect.ContractedBy(6f);
        if (PaperButton(new Rect(view.x, view.y, view.width, 34f), Manual("Home"), currentPageId == "home"))
            NavigateTo("home");
        view.yMin += 42f;
        var pages = BookContentDef.AllPages;
        float height = 0;
        foreach (var p in pages)
        {
            if (p.parentId != null && !expanded.Contains(p.parentId)) continue;
            if (revealPage && p.id == currentPageId)
                sidebarScroll.y = Math.Max(0, height - view.height / 3);
            height += p.depth == 0 ? 40 : 32;
        }
        revealPage = false;
        sidebarScroll.y = Math.Min(sidebarScroll.y, Math.Max(0, height - view.height));
        float width = view.width - QingTheme.ScrollbarW;
        Widgets.BeginScrollView(view, ref sidebarScroll, new Rect(0, 0, width, height));
        int number = 0;
        float y = 0;
        foreach (var p in pages)
        {
            if (p.depth == 0)
            {
                if (!chapterTitles.TryGetValue(p.id, out string? title))
                    chapterTitles[p.id] = title = TwoDigitNumbers[number + 1] + "   " + GetPageDisplayLabel(p);
                number++;
                if (PaperButton(new Rect(0, y, width - 30, 36), title, p.id == currentPageId))
                {
                    expanded.Add(p.id);
                    NavigateTo(p.id);
                }
                if (PaperButton(new Rect(width - 30, y, 30, 36), expanded.Contains(p.id) ? "-" : "+", centered: true))
                    if (!expanded.Remove(p.id)) expanded.Add(p.id);
                y += 40;
            }
            else if (expanded.Contains(p.parentId))
            {
                if (PaperButton(new Rect(16, y, width - 16, 30), GetPageDisplayLabel(p), p.id == currentPageId))
                    NavigateTo(p.id);
                y += 32;
            }
        }
        Widgets.EndScrollView();
        Text.Font = font;
    }

    private string GetVersion()
    {
        NoticeRepository.EnsureLoaded();
        var latest = NoticeRepository.Entries
            .Where(e => (e.Kind is NoticeKind.Update or NoticeKind.Hotfix) && !string.IsNullOrWhiteSpace(e.Version))
            .OrderByDescending(e => NoticeFileParser.TryParseDate(e.DateText))
            .ThenByDescending(e => Version.TryParse(e.Version.Trim().TrimStart('v', 'V'), out var parsed) ? parsed : null)
            .FirstOrDefault();
        return latest == null ? Manual("Missing") : "v" + latest.Version.Trim().TrimStart('v', 'V');
    }

    private string GetHomeStats()
    {
        EnsureStatsCached();
        int own = 0;
        int[] counts = new int[6];
        var pack = LoadedModManager.GetMod<Qing_Mod>().Content;
        foreach (var def in DefDatabase<TraitDef>.AllDefsListForReading)
        {
            if (def.modContentPack != pack || TraitAvailability.IsInternal(def)) continue;
            own += def.degreeDatas.Count;
            foreach (var data in def.degreeDatas)
            {
                var rarity = TraitColorLoader.GetTraitRarityType(def, data.degree);
                for (int i = 0; i < counts.Length; i++)
                    if (FilterIndexToRarity(i) == rarity) counts[i]++;
            }
        }
        var breakdown = string.Join("    ", counts.Select((n, i) => $"{GetRarityInfo(FilterIndexToRarity(i)).tag} {n}"));
        return $"{Manual("Count")}  {cachedTotalDegreeCount}     /     {Manual("Own")}  {own}\n{breakdown}";
    }

    private static readonly string[] shortcuts = ["ch2_byrarity", "ch5_howto", "ch3_glossary", "ch5_qa"];
    private static readonly string[] expansions = ["ch3_royalty", "ch3_ideology", "ch3_biotech", "ch3_anomaly", "ch3_odyssey"];

    private void DrawHome(Rect rect, bool home)
    {
        var font = Text.Font;
        var view = rect.ContractedBy(12f);
        float width = view.width - QingTheme.ScrollbarW;
        Text.Font = GameFont.Small;
        homeStats ??= GetHomeStats();
        version ??= GetVersion();
        float statsH = Text.CalcHeight(homeStats, width) + 12f;
        float noteH = Text.CalcHeight(Manual("Required"), width) + 10f;
        float top = home ? 224f : 50f;
        Widgets.BeginScrollView(view, ref contentScroll, new Rect(0, 0, width, top + statsH + noteH + 200));
        Text.Font = GameFont.Medium;
        Caption(new Rect(0, 0, width, 40), Manual("Version") + "   " + version, QingBookTheme.TextHeading, true);
        Text.Font = GameFont.Small;
        if (home)
        {
            float cell = (width - 12) / 2;
            for (int i = 0; i < shortcuts.Length; i++)
                if (PaperButton(new Rect(i % 2 * (cell + 12), 54 + i / 2 * 66, cell, 58), Manual(shortcuts[i]), centered: true))
                    NavigateTo(shortcuts[i]);
            if (PaperButton(new Rect(0, 188, width, 30), Manual("start"), centered: true)) NavigateTo("start");
        }
        float y = top;
        Widgets.Label(new Rect(0, y, width, statsH), homeStats);
        y += statsH;
        Widgets.DrawBoxSolid(new Rect(0, y, width, 1), QingBookTheme.GildingDim);
        Widgets.Label(new Rect(0, y + 5, width, noteH), Manual("Required"));
        y += noteH + 8;
        ReadOnlySpan<bool> active = [ModsConfig.RoyaltyActive, ModsConfig.IdeologyActive, ModsConfig.BiotechActive,
            ModsConfig.AnomalyActive, ModsConfig.OdysseyActive];
        for (int i = 0; i < expansions.Length; i++, y += 35)
        {
            string label = Manual(expansions[i]) + (i == 2 ? "  ·  " + Manual("Core") : "");
            if (PaperButton(new Rect(0, y, width, 32), label)) NavigateTo(expansions[i]);
            Caption(new Rect(width - 100, y, 100, 32), Manual(active[i] ? "On" : "Off"),
                active[i] ? QingBookTheme.Gilding : QingBookTheme.TextMuted, true);
        }
        Widgets.EndScrollView();
        Text.Font = font;
    }
}
