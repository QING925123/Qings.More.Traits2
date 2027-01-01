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

    // 只允许书内唯一标题。先切换页面，再写入目录使用的滚动目标。
    internal static int MechanismHeading(string? page, string? heading)
    {
        if (string.IsNullOrEmpty(page) || string.IsNullOrEmpty(heading)) return -1;
        BookContentDef.EnsureInitialized();
        if (BookContentDef.GetPage(page) == null) return -1;
        var md = BookContentDef.LoadMdContent(page);
        return string.IsNullOrEmpty(md) ? -1 : FindHeading(MarkdownRenderer.Parse(md), heading);
    }

    private static int FindHeading(List<MarkdownLine>? lines, string heading)
    {
        int found = -1;
        if (lines != null)
            for (int i = 0; i < lines.Count; i++)
                if (lines[i].Type is MarkdownLineType.Header2 or MarkdownLineType.Header3 &&
                    lines[i].Text.Trim() == heading)
                {
                    if (found >= 0) return -1;
                    found = i;
                }
        return found;
    }

    internal static void OpenMechanism(string page, string heading)
    {
        var existing = Find.WindowStack.WindowOfType<Window_GlossaryBook>();
        var book = existing ?? new Window_GlossaryBook();
        book.EnsureLocalizationCache();
        book.EnsurePageCached(page);
        int index = FindHeading(book.mdCache[page], heading);
        if (index < 0) return;
        if (existing == null) Find.WindowStack.Add(book);
        book.NavigateTo(page);
        book.jumpLine = index;
    }

    private void NavigateTo(string id) => Visit(id, null);

    private void Visit(string id, Selection? trait)
    {
        if (BookContentDef.GetPage(id) == null) return;
        if (id == currentPageId && selected == trait && query.Length == 0)
        {
            showIndex = false;
            contentScroll = default;
            Reveal();
            return;
        }

        history.Push(CurrentLocation());
        forward.Clear();
        TurnTo(id, trait);
        query = "";
        currentPageId = id;
        selected = trait;
        contentScroll = default;
        Reveal();
    }

    private void GoBack()
    {
        if (query.Length > 0) { query = ""; return; }
        Travel(history, forward);
    }

    private Location CurrentLocation() => new(currentPageId, contentScroll, browserScroll, selected, query, resultsScroll);
    private void Travel(Stack<Location> from, Stack<Location> to)
    {
        if (!from.TryPop(out var previous)) return;
        to.Push(CurrentLocation());
        TurnTo(previous.Id, previous.Trait);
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
        Widgets.DrawBoxSolidWithOutline(r, active ? QingBookTheme.RowActiveBg :
            Mouse.IsOver(r) ? QingBookTheme.RowHoverBg : QingBookTheme.PaperBgAlt, active ? QingBookTheme.Gilding : QingBookTheme.SeparatorIn, 1);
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
        if (rect.height > 390 && !QingBookTheme.Night && BookArt.Frontier != null && expanded.Count == 0)
        {
            float h = Math.Min(rect.width / 3, rect.height * .32f);
            GUI.DrawTexture(new Rect(rect.x,rect.yMax-h,rect.width,h), BookArt.Frontier, ScaleMode.ScaleToFit);
            rect.height -= h + 4;
        }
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
        int[] counts = distribution;
        Array.Clear(counts);
        categories.Clear();
        var pack = LoadedModManager.GetMod<Qing_Mod>().Content;
        foreach (var def in DefDatabase<TraitDef>.AllDefsListForReading)
        {
            if (def.modContentPack != pack || TraitAvailability.IsInternal(def)) continue;
            own += def.degreeDatas.Count;
            foreach (var key in TraitPool.TraitPoolRegistry.GetTagsFor(def))
                categories[key] = categories.GetValueOrDefault(key) + 1;
            foreach (var data in def.degreeDatas)
            {
                var rarity = TraitColorLoader.GetTraitRarityType(def, data.degree);
                for (int i = 0; i < counts.Length; i++)
                    if (FilterIndexToRarity(i) == rarity) counts[i]++;
            }
        }
        topTags = categories.OrderByDescending(x => x.Value).Take(5).ToArray();
        return $"{Manual("Count")}  {cachedTotalDegreeCount}     /     {Manual("Own")}  {own}";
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
        float top = home ? 192f : 46f;
        float chartH = 194 + topTags.Length * 28;
        Widgets.BeginScrollView(view, ref contentScroll, new Rect(0, 0, width, top + chartH + statsH + noteH + 200));
        Text.Font = GameFont.Medium;
        Caption(new Rect(0, 0, width, 40), Manual("Version") + "   " + version, QingBookTheme.TextHeading, true);
        Text.Font = GameFont.Small;
        if (home)
        {
            float cell = (width - 12) / 2;
            for (int i = 0; i < shortcuts.Length; i++)
                if (PaperButton(new Rect(i % 2 * (cell + 12), 48 + i / 2 * 52, cell, 46), Manual(shortcuts[i]), centered: true))
                    NavigateTo(shortcuts[i]);
            if (PaperButton(new Rect(0, 154, width, 30), Manual("start"), centered: true)) NavigateTo("start");
        }
        float y = top;
        GUI.color = QingBookTheme.TextBody;
        Widgets.Label(new Rect(0, y, width, statsH), homeStats);
        GUI.color = Color.white;
        DrawDistribution(width, y + statsH);
        y += chartH;
        y += statsH;
        Widgets.DrawBoxSolid(new Rect(0, y, width, 1), QingBookTheme.GildingDim);
        GUI.color = QingBookTheme.TextBody;
        Widgets.Label(new Rect(0, y + 5, width, noteH), Manual("Required"));
        GUI.color = Color.white;
        y += noteH + 8;
        ReadOnlySpan<bool> active = [ModsConfig.RoyaltyActive, ModsConfig.IdeologyActive, ModsConfig.BiotechActive,
            ModsConfig.AnomalyActive, ModsConfig.OdysseyActive];
        for (int i = 0; i < expansions.Length; i++, y += 35)
        {
            string label = Manual(expansions[i]) + (i == 2 ? "  ·  " + Manual("Core") : "");
            if (PaperButton(new Rect(0, y, width - 100, 32), label)) NavigateTo(expansions[i]);
            Caption(new Rect(width - 100, y, 100, 32), Manual(active[i] ? "On" : "Off"),
                active[i] ? QingBookTheme.Gilding : QingBookTheme.TextMuted, true);
        }
        Widgets.EndScrollView();
        Text.Font = font;
    }
}
