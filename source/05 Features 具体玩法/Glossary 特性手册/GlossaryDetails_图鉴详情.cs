#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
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
    private string? lastTip, paperTip;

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
                rows.Add(new(data.LabelCap.ToString().StripTags(), Trait: new(other, data)));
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
                if (bond.stages is { Count: > 0 })
                    title += "   " + string.Join("  /  ", bond.stages.Select(level => level.minTraitCount));
                rows.Add(new(title, "bonds"));
                foreach (var name in bond.bondTraits ?? [])
                {
                    var member = DefDatabase<TraitDef>.GetNamedSilentFail(name);
                    if (member == null || member == def) continue;
                    foreach (var degree in member.degreeDatas)
                        rows.Add(new(degree.LabelCap.ToString().StripTags(), Trait: new(member, degree)));
                }
            }
        }
        return rows;
    }

    // Offset units vary by stat. Only dimensionless factors share a scale.
    private static float StatHeight(TraitDegreeData data) =>
        32f * ((data.statFactors?.Count ?? 0) + (data.statOffsets?.Count ?? 0));

    private void DrawStats(TraitDegreeData data, float y, float width)
    {
        float amplitude = 1f;
        foreach (var factor in data.statFactors ?? [])
            amplitude = Math.Max(amplitude,Math.Abs(factor.value - 1));
        float progress = Phase(Math.Max(opened,changed),.30);
        void Row(StatModifier mod, bool multiplier)
        {
            float nameWidth = width * .48f;
            var row = new Rect(8,y,width,30);
            Widgets.DrawBoxSolid(row,QingBookTheme.RowStripe);
            string label = mod.stat.LabelCap.ToString();
            Caption(new Rect(14,y,nameWidth-8,30),label,QingBookTheme.TextBody);
            string value = multiplier ? mod.ToStringAsFactor : mod.ValueToStringAsOffset;
            TooltipHandler.TipRegion(row,label + "   " + value);
            float lane = Math.Max(0,width-nameWidth-92);
            float delta = mod.value - (multiplier ? 1 : 0);
            Color ink = delta < 0 ? colors[5] : colors[2];
            if (multiplier && lane > 12)
            {
                float center = 8+nameWidth+lane/2;
                float length = lane/2 * progress * delta/amplitude;
                Widgets.DrawBoxSolid(new Rect(center+Math.Min(0,length),y+11,Math.Abs(length),8),ink);
                Widgets.DrawBoxSolid(new Rect(center,y+6,1,18),QingBookTheme.TextMuted);
            }
            else Widgets.DrawBoxSolid(new Rect(8,y,3,30),ink);
            Caption(new Rect(8+width-92,y,92,30),value,QingBookTheme.TextHeading,true);
            y += 32;
        }
        foreach (var mod in data.statFactors ?? []) Row(mod,true);
        foreach (var mod in data.statOffsets ?? []) Row(mod,false);
    }

    // All values are definition thresholds. No pawn or simulated progress is attached to a book.
    private float DrawMechanics(Selection item, float width, float y, bool draw)
    {
        float start = y;
        var sheet = TraitMechanismExtension.For(item.Def, item.Data);
        if (sheet == null) return 0;
        foreach (var link in sheet.Links)
        {
            if (link.page.NullOrEmpty() || BookContentDef.GetPage(link.page) == null) continue;
            if (draw && PaperButton(new Rect(8,y,width,30),link.label + "   >"))
            {
                NavigateTo(link.page);
                EnsurePageCached(link.page);
                jumpLine = FindHeading(mdCache[link.page],link.heading);
            }
            y += 34;
        }
        foreach (var meter in sheet.Meters)
        {
            int count = meter.Config.maxCount;
            if (count <= 0) continue;
            if (draw)
            {
                Caption(new Rect(8,y,width,25),meter.Label + "   × " + count,QingBookTheme.TextHeading);
                int slots = count <= 24 ? count : 1;
                float step = width/slots;
                for (int i=0;i<slots;i++)
                    Widgets.DrawBoxSolid(new Rect(8+i*step,y+26,step-2,5),QingBookTheme.GildingDim);
            }
            y += 39;
        }
        var effects = item.Def.GetModExtension<CompProperties_TraitAttackEffect>()?.hediffEffects;
        if (effects == null) return y-start;
        for (int i=0;i<effects.Count;i++)
        {
            var e = effects[i];
            if (e == null || e.chance < 0 || e.chance >= 1 || !float.IsFinite(e.chance)) continue;
            if (draw)
            {
                string label = e.hediffDefName.NullOrEmpty() ? "" :
                    DefDatabase<HediffDef>.GetNamedSilentFail(e.hediffDefName)?.label ?? "";
                var row = new Rect(8,y,width,24);
                Caption(row,Manual("AttackChance")+" "+(i+1)+"   "+e.chance.ToString("0.##%")+"   "+label,QingBookTheme.TextBody);
                Widgets.DrawBoxSolid(new Rect(8,y+25,width,6),QingBookTheme.RowStripe);
                Widgets.DrawBoxSolid(new Rect(8,y+25,width*e.chance*Phase(Math.Max(opened,changed),.3),6),colors[2]);
            }
            y += 39;
        }
        return y-start;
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
        detailLines ??= Related(item);
        var rows = detailLines;
        string tip = GetTraitFullTooltip(def, data, def.modContentPack?.Name ?? "");
        if (!QingBookTheme.Night)
        {
            if (lastTip != tip)
            {
                lastTip = tip;
                paperTip = System.Text.RegularExpressions.Regex.Replace(tip, @"</?color(?:=[^>]*)?>", "",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            }
            tip = paperTip!;
        }
        string tags = TraitPoolUtility.GetTagLine(def)?.StripTags() ?? "";
        // 完整提示通常已有描述尾标。玩家关闭尾标时，手册仍在分类行提供来源。
        if (TraitCompatTagInjector.TagFor(def) is { } tag && !tip.Contains(tag, StringComparison.Ordinal))
            tags = string.IsNullOrEmpty(tags) ? tag : tags + "   " + tag;
        float width = rect.width - QingTheme.ScrollbarW - 16;
        float tagH = string.IsNullOrEmpty(tags) ? 0 : Text.CalcHeight(tags, width) + 8;
        float tipH = Text.CalcHeight(tip, width) + 16;
        Widgets.BeginScrollView(rect, ref contentScroll, new Rect(0, 0, width, 76 + DrawMechanics(item,width,0,false) + StatHeight(data) + tagH + tipH + rows.Count * 36));
        var rarity = GetRarityInfo(TraitRaritySystem.TraitColorLoader.GetTraitRarityType(def, data.degree));
        Text.Font = GameFont.Medium;
        Widgets.DrawBoxSolid(new Rect(8,0,width,46), QingBookTheme.RowStripe);
        HoverChoice(new Rect(8, 0, width, 46), item);
        Caption(new Rect(8, 0, width, 46), $"{rarity.tag}   {data.LabelCap.ToString().StripTags()}",
            NameInk(TraitRaritySystem.TraitColorLoader.GetTraitRarityType(def, data.degree)));
        Text.Font = FontLevels[fontSizeLevel];
        GUI.color = QingBookTheme.TextBody;
        if (tagH > 0) Widgets.Label(new Rect(8, 48, width, tagH), tags);
        GUI.color = Color.white;
        Text.Font = GameFont.Small;
        float y = 48 + tagH;
        y += DrawMechanics(item,width,y,true);
        DrawStats(data,y,width);
        y += StatHeight(data) + 4;
        Text.Font = FontLevels[fontSizeLevel];
        Widgets.DrawBoxSolid(new Rect(6,y,width+4,tipH), QingBookTheme.RowStripe);
        GUI.color = QingBookTheme.TextBody;
        Widgets.Label(new Rect(8,y+6,width,tipH),tip);
        GUI.color = Color.white;
        Text.Font = GameFont.Small;
        y += tipH + 6;
        foreach (var link in rows)
        {
            var row = new Rect(8, y, width, 34);
            if (link.Trait is { } choice) HoverChoice(row, choice);
            if (link.Trait == null && link.Page == null) Caption(row, link.Title, QingBookTheme.Gilding);
            else if (PaperButton(row, link.Title)) Visit(link.Page ?? "ch2_byrarity", link.Trait);
            y += 36;
        }
        Widgets.EndScrollView();
        Text.Anchor = anchor;
        Text.Font = font;
    }
}
