#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits;

public partial class Window_GlossaryBook
{
    private void HoverChoice(Rect rect, Selection choice)
    {
        if (!Mouse.IsOver(rect)) return;
        var def = choice.Def;
        TraitMechanismHover.Selection(rect, def, choice.Data, GetTraitFullTooltip(def, choice.Data, def.modContentPack?.Name ?? ""));
    }

    private sealed record Hit(string Title, string? Page = null, Selection? Trait = null);
    private readonly Dictionary<string, string> bookIndex = [];
    private readonly List<Hit> matches = [];
    private Vector2 resultsScroll;
    private string query = "";
    private string? lastQuery;

    private GUIStyle? fieldStyle;
    private bool fieldNight;

    private string PaperField(Rect rect, string value)
    {
        if (fieldStyle == null || fieldNight != QingBookTheme.Night)
        {
            fieldNight = QingBookTheme.Night;
            fieldStyle = new GUIStyle(GUI.skin.textField);
            // Replace the states on this copy only. The shared skin belongs to the game.
            GUIStyleState Ink() => new() { textColor = QingBookTheme.TextBody };
            fieldStyle.normal = Ink();
            fieldStyle.hover = Ink();
            fieldStyle.active = Ink();
            fieldStyle.focused = Ink();
            fieldStyle.alignment = TextAnchor.MiddleLeft;
        }
        Widgets.DrawBoxSolidWithOutline(rect,QingBookTheme.PaperBgDeep,
            Mouse.IsOver(rect) ? QingBookTheme.Gilding : QingBookTheme.SeparatorIn,1);
        return GUI.TextField(rect, value, fieldStyle);
    }

    private void DrawSearchBox(Rect rect)
    {
        var font = Text.Font;
        Text.Font = GameFont.Small;
        Rect input = new(rect.x, rect.y, rect.width - 32, rect.height);
        GUI.SetNextControlName("QingManualSearch");
        query = PaperField(input, query);
        if (query.Length == 0)
            Caption(input.ContractedBy(4), Manual("Search"), QingBookTheme.TextMuted);
        else if (PaperButton(new Rect(input.xMax + 2, rect.y, 30, rect.height), "×", centered:true))
            query = "";
        UpdateMatches();
        Text.Font = font;
    }

    private void UpdateMatches()
    {
        if (query.Length == 0 || lastQuery == query) return;
        lastQuery = query;
        resultsScroll = default;
        matches.Clear();
        string term = query.Trim();
        if (term.Length == 0) return;
        bool Has(string? text) => text?.Contains(term, StringComparison.CurrentCultureIgnoreCase) == true;
        foreach (var page in BookContentDef.AllPages)
        {
            if (!bookIndex.TryGetValue(page.id, out string? body))
            {
                body = !page.IsSectionHeader && !page.IsDataPage ? BookContentDef.LoadMdContent(page.id) ?? "" : "";
                bookIndex[page.id] = body;
            }
            if (!Has(page.DisplayLabel) && !Has(body)) continue;
            if (matches.Count == 0) matches.Add(new(Manual("Results")));
            matches.Add(new(page.DisplayLabel, page.id));
        }
        bool first = true;
        foreach (var def in DefDatabase<TraitDef>.AllDefsListForReading)
        {
            if (TraitAvailability.IsInternal(def)) continue;
            foreach (var data in def.degreeDatas)
            {
                string label = data.LabelCap.ToString().StripTags();
                if (!Has(label) && !Has(data.description) && !Has(TraitMechanismExtension.SearchText(def, data))) continue;
                if (first) matches.Add(new(Manual("ch2_traits")));
                first = false;
                matches.Add(new($"{label}    ·    {def.modContentPack?.Name}", Trait: new(def, data)));
            }
        }
    }

    private void DrawMatches(Rect rect)
    {
        var font = Text.Font;
        Text.Font = GameFont.Small;
        if (matches.Count == 0) Caption(rect, Manual("Empty"), QingBookTheme.TextMuted, true);
        float width = rect.width - QingTheme.ScrollbarW;
        Widgets.BeginScrollView(rect, ref resultsScroll, new Rect(0, 0, width, matches.Count * 36f));
        int start = Math.Max(0, (int)(resultsScroll.y / 36));
        int end = Math.Min(matches.Count, start + (int)(rect.height / 36) + 2);
        for (int i = start; i < end; i++)
        {
            var row = new Rect(0, i * 36, width, 34);
            var hit = matches[i];
            if (hit.Trait is { } choice) HoverChoice(row, choice);
            if (hit.Page == null && hit.Trait == null)
                Caption(row, hit.Title, QingBookTheme.Gilding);
            else if (PaperButton(row, hit.Title, hit.Title.Contains(query.Trim(), StringComparison.CurrentCultureIgnoreCase)))
            {
                var term = query.Trim();
                Visit(hit.Page ?? "ch2_byrarity", hit.Trait);
                if (hit.Page != null)
                {
                    EnsurePageCached(hit.Page);
                    jumpLine = mdCache[hit.Page]?.FindIndex(l => l.Text?.Contains(term, StringComparison.CurrentCultureIgnoreCase) == true) ?? -1;
                }
                break;
            }
        }
        Widgets.EndScrollView();
        Text.Font = font;
    }
}
