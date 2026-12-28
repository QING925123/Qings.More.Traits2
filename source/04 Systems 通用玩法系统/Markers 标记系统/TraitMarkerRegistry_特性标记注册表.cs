#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits;

// 只存稳定的 Def 名和等级，暂时卸载来源模组不会丢失玩家配置。
internal sealed class TraitMarkerRule : IExposable
{
    public TraitMarkerRule() { }
    internal string key = "";
    internal string icon = TraitMarkerIconLoader.Fallback;
    internal int priority = 100;
    internal bool pulse;

    public void ExposeData()
    {
        Scribe_Values.Look(ref key, "key", "");
        Scribe_Values.Look(ref icon, "icon", TraitMarkerIconLoader.Fallback);
        Scribe_Values.Look(ref priority, "priority", 100);
        Scribe_Values.Look(ref pulse, "pulse", false);
    }
}

[StaticConstructorOnStartup]
internal static class TraitMarkerRegistry
{
    internal sealed record Marker(TraitDef Trait, int? Degree, string Label, TraitMarkerRule Rule,
        bool BuiltIn, bool DefaultEnabled, TraitMarkerIconLoader.Icon Icon)
    {
        internal bool Enabled(Qing_ModSettings settings) =>
            settings.TraitMarkerOverrides.GetValueOrDefault(Rule.key, DefaultEnabled);
    }

    internal static readonly List<Marker> Entries = [];
    private static readonly Dictionary<TraitDef, List<Marker>> ByTrait = [];
    private static readonly Dictionary<string, Marker> ByKey = [];
    private static int generation;

    static TraitMarkerRegistry() => Rebuild();

    internal static string Key(TraitDef def, TraitDegreeData? data) =>
        def.degreeDatas?.Count > 1 && data != null ? $"{def.defName}:{data.degree}" : def.defName;

    internal static Marker? FindMarker(string key) => ByKey.GetValueOrDefault(key);

    internal static void Rebuild()
    {
        var settings = Qing_Mod.Settings;
        Entries.Clear();
        ByTrait.Clear();
        ByKey.Clear();
        generation++;
        Dictionary<string, TraitMarkerRule> rules = [];
        if (settings?.MarkerRules != null)
            foreach (var rule in settings.MarkerRules)
                if (rule != null && !string.IsNullOrEmpty(rule.key)) rules[rule.key] = rule;

        foreach (var def in DefDatabase<TraitDef>.AllDefsListForReading)
        {
            var config = def.GetModExtension<TraitMarkerExtension>();
            int count = def.degreeDatas?.Count ?? 0;
            for (int i = 0; i < Math.Max(1, count); i++)
            {
                var data = count == 0 ? null : def.degreeDatas![i];
                string key = Key(def, data);
                if (ByKey.ContainsKey(key)) continue;
                if (!rules.TryGetValue(key, out var rule))
                {
                    if (config == null) continue;
                    rule = new() { key = key, icon = config.iconPath, pulse = config.pulse, priority = config.priority };
                }
                string label = data?.label ?? def.label ?? def.defName;
                var marker = new Marker(def, count > 1 ? data?.degree : null, label, rule, config != null,
                    config?.defaultEnabled ?? true, TraitMarkerIconLoader.Resolve(rule.icon ?? ""));
                Entries.Add(marker);
                ByKey.Add(key, marker);
                if (!ByTrait.TryGetValue(def, out var group)) ByTrait.Add(def, group = []);
                group.Add(marker);
            }
        }
        Entries.Sort(Compare);
    }

    private static int Compare(Marker a, Marker b)
    {
        int order = b.Rule.priority.CompareTo(a.Rule.priority);
        return order != 0 ? order : string.CompareOrdinal(a.Rule.key, b.Rule.key);
    }

    // 绘制成本取决于当前角色的特性数，玩家添加几百条规则也无需逐条扫描。
    internal static void Collect(TraitSet traits, Qing_ModSettings settings, List<Marker> visible)
    {
        foreach (var trait in traits.allTraits)
        {
            if (trait.Suppressed || !ByTrait.TryGetValue(trait.def, out var group)) continue;
            foreach (var marker in group)
                if ((!marker.Degree.HasValue || marker.Degree == trait.Degree) && marker.Enabled(settings))
                    visible.Add(marker);
        }
        if (visible.Count > 1) visible.Sort(Compare);
    }

    internal sealed class Candidates
    {
        private readonly List<Pawn> holders = [];
        private int revision = -1, lastGeneration = -1;
        private float refreshAt;

        internal List<Pawn> Get(Map map, float now)
        {
            if (lastGeneration == generation && revision == MapTraitCache.TraitRevision && now < refreshAt)
                return holders;
            holders.Clear();
            var spawned = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < spawned.Count; i++)
            {
                var pawn = spawned[i];
                var traits = pawn.story?.traits?.allTraits;
                if (traits == null) continue;
                foreach (var trait in traits)
                {
                    if (!ByTrait.ContainsKey(trait.def)) continue;
                    holders.Add(pawn);
                    break;
                }
            }
            revision = MapTraitCache.TraitRevision;
            lastGeneration = generation;
            refreshAt = now + 1f;
            return holders;
        }
    }
}
