using System.Collections.Generic;
using System.Linq;
using QING_Traits.History;
using RimWorld;
using Verse;

namespace QING_Traits;

/// <summary>探索足迹的静态配置。可选内容在 XML 加载时按 DLC 过滤。</summary>
public sealed class ExplorationRules : DefModExtension
{
    public List<ExplorationReward> rewards = [];
    public List<ExplorationReward> ranks = [];
}

public enum ExplorationKind { Maps, Tiles, Biomes, Mutators, Environment, Cave, Landmark, Space }

/// <summary>同一条目的多个生态任选其一。地标只读地标集合，避免同名地块特征再发一次。</summary>
public sealed class ExplorationReward
{
    public string id;
    public ExplorationKind kind;
    public int threshold = 1;
    public List<BiomeDef> biomes;
    public LandmarkDef landmark;
    public TileMutatorDef mutator;
    public List<StatModifier> percent, offsets;
    public float mass;

    // 称号的 threshold 表示百分比。向上取整，避免缺少 DLC 时提前满级。
    internal int RequiredInsights(int total) => System.Math.Max(1, (total * threshold + 99) / 100);

    internal int Progress(Footprints seen)
    {
        if (seen == null) return 0;
        switch (kind)
        {
            case ExplorationKind.Maps: return seen.Maps.Count;
            case ExplorationKind.Tiles: return seen.Tiles.Count;
            case ExplorationKind.Biomes: return seen.Biomes.Count;
            case ExplorationKind.Mutators: return seen.Mutators.Count;
            case ExplorationKind.Environment:
                foreach (var biome in biomes)
                    if (biome != null && seen.Biomes.Contains(biome.defName)) return 1;
                return 0;
            case ExplorationKind.Cave: return mutator != null && seen.Mutators.Contains(mutator.defName) ? 1 : 0;
            case ExplorationKind.Landmark:
                return ModsConfig.OdysseyActive && landmark != null && seen.Landmarks.Contains(landmark.defName) ? 1 : 0;
            case ExplorationKind.Space: return ModsConfig.OdysseyActive && seen.Space ? 1 : 0;
            default: return 0;
        }
    }

    internal string Target => kind switch
    {
        ExplorationKind.Environment => string.Join(" / ", biomes.Where(b => b != null).Select(b => b.LabelCap.ToString())),
        ExplorationKind.Cave => mutator.LabelCap.ToString(),
        ExplorationKind.Landmark => landmark.LabelCap.ToString(),
        _ => ("QING_Explorer_" + kind).Translate().ToString()
    };

    // 同类百分比先求和，只生成一个倍率。不得修改多名角色共用的 XML 列表。
    internal void Apply(HediffStage stage)
    {
        Add(stage.statFactors, percent, true);
        Add(stage.statOffsets, offsets, false);
    }

    private static void Add(List<StatModifier> list, List<StatModifier> values, bool factor)
    {
        if (values == null) return;
        foreach (var item in values)
        {
            if (item.stat == null) continue;
            StatModifier total = null;
            foreach (var existing in list)
                if (existing.stat == item.stat) { total = existing; break; }
            if (total == null)
            {
                total = new StatModifier { stat = item.stat, value = factor ? 1 : 0 };
                list.Add(total);
            }
            total.value += factor ? item.value / 100f : item.value;
        }
    }

    internal static string Describe(List<StatModifier> factors, List<StatModifier> additions, float kilos, bool combined)
    {
        List<string> parts = [];
        if (factors != null)
            foreach (var mod in factors)
                parts.Add($"{mod.stat.LabelCap} {(combined ? (mod.value - 1f) * 100 : mod.value):+0.#;-0.#;0}%");
        if (additions != null)
            foreach (var mod in additions)
                parts.Add($"{mod.stat.LabelCap} {mod.stat.ValueToString(mod.value, ToStringNumberSense.Offset)}");
        if (kilos > 0) parts.Add("QING_Explorer_Mass".Translate(kilos.ToStringMass()).ToString());
        return string.Join(combined ? "\n" : "   /   ", parts);
    }
}
