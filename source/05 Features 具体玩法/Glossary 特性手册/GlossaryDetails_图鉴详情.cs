#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using QING_Traits.TraitPool;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits;

public partial class Window_GlossaryBook
{
    private string? tagFilter;
    private bool byName;
    private List<Hit>? detailLines;
    private Dictionary<string, string>? dlcRequirements;

    private void DrawBrowserTools(Rect rect)
    {
        GUI.color = Color.white;
        float button = Math.Min(150f, rect.width / 3);
        Caption(new Rect(rect.x, rect.y, rect.width - button * 2 - 8, rect.height), Manual("Read"), QingBookTheme.TextMuted);
        if (PaperButton(new Rect(rect.xMax - button * 2, rect.y, button - 4, rect.height),
            tagFilter == null ? Manual("Tag") : TraitPoolUtility.GetTagLabel(tagFilter), tagFilter != null, true))
        {
            var choices = new List<FloatMenuOption> { new(Manual("Tag"), () => SetTag(null)) };
            foreach (var tag in TraitPoolRegistry.GetAllTagsSorted())
                choices.Add(new(TraitPoolUtility.GetTagLabel(tag.defName), () => SetTag(tag.defName)));
            Find.WindowStack.Add(new FloatMenu(choices));
        }
        if (PaperButton(new Rect(rect.xMax - button, rect.y, button, rect.height), Manual(byName ? "Name" : "Rank"), centered: true))
        {
            byName = !byName;
            browserNeedsRefresh = true;
        }
    }

    private void SetTag(string? key)
    {
        tagFilter = key;
        browserNeedsRefresh = true;
    }

    private void OpenTrait(TraitDef def, TraitDegreeData data) => Visit("ch2_byrarity", new(def, data));

    // MayRequire is consumed by the XML loader. Only report explicit requirements on our own definitions.
    private static Dictionary<string, string> ReadRequirements()
    {
        Dictionary<string, string> result = [];
        string root = Path.Combine(LoadedModManager.GetMod<Qing_Mod>().Content.RootDir, "1.7", "Defs", "TraitDefs");
        if (!Directory.Exists(root)) return result;
        foreach (string file in Directory.EnumerateFiles(root, "*.xml", SearchOption.AllDirectories))
        {
            try
            {
                foreach (var node in XDocument.Load(file).Elements("Defs").Elements("TraitDef"))
                {
                    if (node.Attribute("MayRequire")?.Value is not string package ||
                        node.Element("defName")?.Value is not string name) continue;
                    if (package.StartsWith("Ludeon.RimWorld.", StringComparison.OrdinalIgnoreCase))
                        result[name] = package["Ludeon.RimWorld.".Length..];
                }
            }
            catch (Exception e) when (e is IOException or System.Xml.XmlException or UnauthorizedAccessException)
            {
                LogUtil.ErrorOnce(e);
            }
        }
        return result;
    }

    private List<Hit> Related(Selection item)
    {
        var def = item.Def;
        var rows = new List<Hit>();
        void Group(string title, IEnumerable<TraitDef> traits)
        {
            bool first = true;
            foreach (var other in traits.Where(t => t != null).Distinct())
            foreach (var data in other.degreeDatas)
            {
                if (other == def && data == item.Data) continue;
                if (first) rows.Add(new(title));
                first = false;
                rows.Add(new(data.LabelCap, Trait: new(other, data)));
            }
        }
        Group(Manual("Degrees"), [def]);
        Group(Manual("Links"), def.conflictingTraits ?? []);
        foreach (var hediff in DefDatabase<HediffDef>.AllDefsListForReading)
        {
            if (hediff.comps == null) continue;
            foreach (var bond in hediff.comps.OfType<HediffCompProperties_QING_TraitBond>())
            {
                if (bond.bondTraits?.Contains(def.defName) != true && bond.singleTraitDefName != def.defName) continue;
                string title = Manual("bonds") + "  ·  " + hediff.LabelCap.ToString();
                rows.Add(new(title, "bonds"));
                foreach (var name in bond.bondTraits ?? [])
                {
                    var member = DefDatabase<TraitDef>.GetNamedSilentFail(name);
                    if (member == null || member == def) continue;
                    foreach (var degree in member.degreeDatas)
                        rows.Add(new(degree.LabelCap, Trait: new(member, degree)));
                }
            }
        }
        return rows;
    }

    private void DrawDetails(Rect rect)
    {
        var item = selected!;
        var def = item.Def;
        var data = item.Data;
        var font = Text.Font;
        var anchor = Text.Anchor;
        Text.Anchor = TextAnchor.UpperLeft;
        Text.Font = FontLevels[fontSizeLevel];
        dlcRequirements ??= ReadRequirements();
        detailLines ??= Related(item);
        var rows = detailLines;
        string tip = GetTraitFullTooltip(def, data, def.modContentPack?.Name ?? "");
        string tags = TraitPoolUtility.GetTagLine(def);
        if (dlcRequirements.TryGetValue(def.defName, out var dlc)) tags += "   DLC · " + dlc;
        float width = rect.width - QingTheme.ScrollbarW - 16;
        float tagH = string.IsNullOrEmpty(tags) ? 0 : Text.CalcHeight(tags, width) + 8;
        float tipH = Text.CalcHeight(tip, width) + 16;
        Widgets.BeginScrollView(rect, ref contentScroll, new Rect(0, 0, width, 60 + tagH + tipH + rows.Count * 36));
        var rarity = GetRarityInfo(TraitRaritySystem.TraitColorLoader.GetTraitRarityType(def, data.degree));
        Text.Font = GameFont.Medium;
        Caption(new Rect(8, 0, width, 46), $"{rarity.tag}   {data.LabelCap}", rarity.color);
        Text.Font = FontLevels[fontSizeLevel];
        if (tagH > 0) Widgets.Label(new Rect(8, 48, width, tagH), tags);
        Widgets.Label(new Rect(8, 48 + tagH, width, tipH), tip);
        Text.Font = GameFont.Small;
        float y = 48 + tagH + tipH;
        foreach (var link in rows)
        {
            var row = new Rect(8, y, width, 34);
            if (link.Trait == null && link.Page == null) Caption(row, link.Title, QingBookTheme.Gilding);
            else if (PaperButton(row, link.Title)) Visit(link.Page ?? "ch2_byrarity", link.Trait);
            y += 36;
        }
        Widgets.EndScrollView();
        Text.Anchor = anchor;
        Text.Font = font;
    }
}
