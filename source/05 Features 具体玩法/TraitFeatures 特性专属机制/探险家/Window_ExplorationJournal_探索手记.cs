using System;
using System.Collections.Generic;
using System.Linq;
using QING_Traits.History;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace QING_Traits;

/// <summary>手记跟随打开时的角色，暂停期间只读快照。打开时整理图鉴、进度和属性来源，重绘不查世界地图。</summary>
internal sealed partial class Window_ExplorationJournal : Window_QingBase
{
    private sealed record Insight(string Name, string Target, string Effect, string Source, bool Earned,
        float Progress, int Scene, PlanetTile? Tile);
    private sealed record Card(string Name, string Type, ExplorationJournalArt.Illustration Art, bool Seen);
    private sealed record Bonus(string Name, string Amount, string Sources, float Progress, string Group);
    private sealed class Chapter(string name)
    {
        internal string Title = name;
        internal readonly List<Insight> Items = [];
        internal bool Folded;
    }

    private static string T(string key) => ("QING_Explorer_" + key).Translate().ToString();
    private readonly Hediff_Exploration entry;
    private readonly string title, summary, count;
    private readonly float completion;
    private readonly string[] tabs = [T("Insights"), T("BiomeBook"), T("TerrainBook"), T("Totals")];
    private readonly string[] filters = [T("All"), T("Earned"), T("Pending")];
    private readonly Chapter[] chapters = [new(T("Milestones")), new(T("Environments")), new(T("Landmarks")), new(T("Stars")), new(T("Ranks"))];
    private readonly List<Card>[] books = [[], []];
    private readonly List<Bonus> totals = [];
    private readonly List<(Chapter chapter, Insight item)> menu = [];
    private Insight selected;
    private int page, filter;

    internal Window_ExplorationJournal(Hediff_Exploration source)
    {
        entry = source;
        doCloseButton = resizeable = false;
        absorbInputAroundWindow = true;
        var history = source.History;
        var seen = history?.Away;
        title = T("Journal") + "    /    " + source.pawn.LabelShortCap;
        int earnedCount = source.EarnedCount;
        if (source.Ranks.FindLast(source.HasRank) is { } current)
            title += "    ·    " + T(current.id);
        count = $"{earnedCount} / {source.Rules.Count}";
        completion = earnedCount / (float)Math.Max(source.Rules.Count, 1);
        summary = "QING_Explorer_Summary".Translate(seen?.Maps.Count ?? 0, seen?.Tiles.Count ?? 0,
            seen?.Biomes.Count ?? 0, seen?.Mutators.Count ?? 0).ToString();
        foreach (var rule in source.Rules)
        {
            int chapter = rule.kind switch
            {
                ExplorationKind.Environment or ExplorationKind.Cave => 1,
                ExplorationKind.Landmark => 2,
                ExplorationKind.Space => 3,
                _ => 0
            };
            bool earned = source.Has(rule);
            int progress = Math.Min(rule.Progress(seen), rule.threshold);
            string target = rule.Target;
            if (rule.threshold > 1) target += $"    {progress} / {rule.threshold}";
            PlanetTile? tile = null;
            string note = "";
            if (earned)
            {
                var origin = history?.Origins?.GetValueOrDefault(rule.id);
                note = origin == null ? T("Legacy") : Place(origin, out tile);
            }
            chapters[chapter].Items.Add(new Insight(T(rule.id), target,
                ExplorationReward.Describe(rule.percent, rule.offsets, rule.mass, false), note, earned,
                progress / (float)rule.threshold, ExplorationJournalArt.Scene(rule.id), tile));
        }
        foreach (var rank in source.Ranks)
        {
            int needed = rank.RequiredInsights(source.Rules.Count);
            bool legend = rank.id == "Legend";
            string effect = legend ? "QING_Explorer_Wanderer".Translate(rank.mass.ToStringMass()).ToString() :
                ExplorationReward.Describe(rank.percent, rank.offsets, rank.mass, false);
            chapters[^1].Items.Add(new Insight(T(rank.id),
                $"{T("Insights")}    {Math.Min(earnedCount, needed)} / {needed}", effect, T(legend ? "WandererSource" : "RankSource"),
                source.HasRank(rank), Math.Min(1f, earnedCount / (float)needed), 0, null));
        }
        foreach (var chapter in chapters)
            chapter.Title += $"    {chapter.Items.Count(i => i.Earned)} / {chapter.Items.Count}";

        Atlas<BiomeDef>(0, "Biomes", seen?.Biomes);
        if (ModsConfig.OdysseyActive) Atlas<LandmarkDef>(1, "Landmarks", seen?.Landmarks);
        Atlas<TileMutatorDef>(1, "Mutators", seen?.Mutators);
        for (int i = 0; i < books.Length; i++)
        {
            books[i] = books[i].OrderByDescending(c => c.Seen).ToList();
            tabs[i + 1] += $"   {books[i].Count(c => c.Seen)} / {books[i].Count}";
        }
        BuildTotals();
        Layout();
    }

    private static string NameOf<TDef>(string id) where TDef : Def =>
        string.IsNullOrEmpty(id) ? "" : DefDatabase<TDef>.GetNamedSilentFail(id)?.LabelCap.ToString() ?? id;

    private void Atlas<TDef>(int book, string key, HashSet<string> seen) where TDef : Def
    {
        string type = T(key);
        var cards = new List<Card>();
        foreach (var def in DefDatabase<TDef>.AllDefsListForReading)
        {
            bool visited = seen?.Contains(def.defName) == true;
            if (!visited && string.IsNullOrEmpty(def.label)) continue;
            cards.Add(new Card(string.IsNullOrEmpty(def.label) ? def.defName : def.LabelCap.ToString(),
                type, ExplorationJournalArt.CardFor(def), visited));
        }
        // 卸载扩展后仅保留确实见过的旧条目，不向缺失的 Def 请求贴图。
        if (seen != null)
            foreach (var id in seen)
                if (DefDatabase<TDef>.GetNamedSilentFail(id) == null)
                    cards.Add(new Card(id, type, default, true));
        books[book].AddRange(cards.OrderBy(c => c.Name));
    }

    // 当前值取状态真实阶段，进度上限只汇总本局可用规则。静默场下仍保留解锁来源。
    private void BuildTotals()
    {
        var max = new HediffStage { statFactors = [], statOffsets = [] };
        float mass = 0;
        var bonuses = entry.Rules.Concat(entry.Ranks);
        foreach (var rule in bonuses) { rule.Apply(max); mass += rule.mass; }
        var stage = entry.CurStage;
        foreach (var mod in max.statFactors) Add(mod.stat, mod.value - 1, true);
        foreach (var mod in max.statOffsets) Add(mod.stat, mod.value, false);
        if (mass > 0) Add(null, mass, false);
        totals.Sort((a,b) => string.CompareOrdinal(a.Group, b.Group));

        void Add(StatDef stat, float limit, bool factor)
        {
            var actual = factor ? stage.statFactors : stage.statOffsets;
            float value = stat == null ? entry.ExtraMass :
                actual?.FirstOrDefault(m => m.stat == stat) is { } m ? m.value - (factor ? 1 : 0) : 0;
            string Format(float v) => stat == null ? v.ToStringMass() : factor ? $"{v * 100:0.#}%" :
                stat.ValueToString(v, ToStringNumberSense.Offset);
            string group = stat?.defName switch
            {
                "ComfyTemperatureMax" or "ComfyTemperatureMin" or "VacuumResistance" or "ToxicEnvironmentResistance" => "Adapt",
                "ResearchSpeed" or "GlobalLearningFactor" or "WorkSpeedGlobal" or "MiningYield" or "MiningSpeed" => "Work",
                _ => "TravelGroup"
            };
            var sources = bonuses.Where(r => stat == null ? r.mass > 0 :
                (factor ? r.percent : r.offsets)?.Any(s => s.stat == stat) == true);
            totals.Add(new Bonus(stat == null ? T("Capacity") : stat.LabelCap.ToString(),
                Format(value) + "  /  " + Format(limit),
                string.Join("\n", sources.Select(r => ((entry.Ranks.Contains(r) ? entry.HasRank(r) : entry.Has(r)) ? "✓  " : "○  ") + T(r.id))),
                limit == 0 ? 0 : value / limit, T(group)));
        }
    }

    private void Layout()
    {
        menu.Clear();
        scrollPosition = Vector2.zero;
        foreach (var chapter in chapters)
        {
            var items = chapter.Items.Where(i => filter == 0 || i.Earned == (filter == 1)).ToList();
            if (items.Count == 0) continue;
            menu.Add((chapter, null));
            if (!chapter.Folded)
                foreach (var item in items) menu.Add((chapter, item));
        }
        if (selected == null || !menu.Any(line => line.item == selected))
            selected = menu.FirstOrDefault(line => line.item != null).item;
    }

    private static string Place(ExplorationOrigin origin, out PlanetTile? target)
    {
        target = null;
        var grid = Find.WorldGrid;
        if (origin.tile >= 0 && grid.PlanetLayers.TryGetValue(origin.layer, out var layer))
        {
            var tile = new PlanetTile(origin.tile, layer);
            if (grid.InBounds(tile)) target = tile;
        }
        string location = origin.tile < 0 ? "#" + origin.mapId : $"{origin.layer} / {origin.tile}";
        return $"{GenDate.DateFullStringAt(origin.ticks, Vector2.zero)}    {origin.place}    {NameOf<BiomeDef>(origin.biome)}    [{location}]";
    }

}
