#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers;

/// <summary>基因来源和生效状态仅筛选基因条件，代谢与复杂度按全身未被覆盖的基因计算。</summary>
internal sealed class PawnGeneChecker : RuleChecker
{
    private enum GeneSourceFilter { All, Endogene, Xenogene }
    private enum GeneStateFilter { All, Active, Inactive, Overridden }
    private readonly GeneSourceFilter source;
    private readonly GeneStateFilter state;
    private readonly GeneDef[] genes;
    private readonly Dictionary<GeneDef, int>? indices;
    private readonly XenotypeDef[] xenotypes;
    private readonly int required;
    private readonly bool checkCount, checkStats;
    private readonly (int Min, int Max) count;
    private readonly RuleRange metabolism, complexity;

    internal PawnGeneChecker(RuleArgs args) : base("PawnGene")
    {
        genes = args.Defs<GeneDef>("geneDef", true);
        xenotypes = args.Defs<XenotypeDef>("xenotypeDef", true);
        if (genes.Length > 0) required = args.Required(genes.Length);
        if (genes.Length >= 16)
        {
            indices = new(genes.Length);
            for (int i = 0; i < genes.Length; i++) indices.Add(genes[i], i);
        }
        checkCount = args.Has("minCount") || args.Has("maxCount");
        if (checkCount) count = args.Counts(initial: 0);
        if (genes.Length > 0 || checkCount)
        {
            source = args.Choice("source", GeneSourceFilter.All);
            state = args.Choice("state", GeneStateFilter.All);
        }
        checkStats = args.Has("minMetabolism") || args.Has("maxMetabolism") ||
                     args.Has("minComplexity") || args.Has("maxComplexity");
        metabolism = args.Range("Metabolism", float.NegativeInfinity, float.PositiveInfinity);
        complexity = args.Range("Complexity", float.NegativeInfinity, float.PositiveInfinity);
        if (!checkStats && !checkCount && genes.Length == 0 && xenotypes.Length == 0)
            throw new ArgumentException("缺少基因或异种条件");
    }

    private bool Matches(Gene gene) => state switch
    {
        GeneStateFilter.Active => gene.Active,
        GeneStateFilter.Inactive => !gene.Active,
        GeneStateFilter.Overridden => gene.Overridden,
        _ => true
    };

    protected override bool DoCheck(ConditionCheckContext context) => MatchesPawn(context.Pawn);

    // 群体统计复用同一筛选逻辑，无需为每名同伴创建上下文或缓存条目。
    public override void CollectProgress(Pawn pawn, List<CheckerProgress> output) => MatchesPawn(pawn, output);

    internal bool MatchesPawn(Pawn pawn, List<CheckerProgress>? output = null)
    {
        var tracker = pawn.genes;
        if (tracker == null || !ModsConfig.BiotechActive) return false;
        if (xenotypes.Length > 0 && Array.IndexOf(xenotypes, tracker.Xenotype) < 0) return false;
        if (checkStats)
        {
            int met = 0, cpx = 0;
            var all = tracker.GenesListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                var gene = all[i];
                if (gene.Overridden) continue;
                met += gene.def.biostatMet;
                cpx += gene.def.biostatCpx;
            }
            if (!metabolism.Includes(met) || !complexity.Includes(cpx)) return false;
        }
        if (!checkCount && genes.Length == 0) return true;
        var list = source switch
        {
            GeneSourceFilter.Endogene => tracker.Endogenes,
            GeneSourceFilter.Xenogene => tracker.Xenogenes,
            _ => tracker.GenesListForReading
        };
        if (checkCount)
        {
            int n = list.Count;
            if (state != GeneStateFilter.All)
            {
                n = 0;
                for (int i = 0; i < list.Count; i++) if (Matches(list[i])) n++;
            }
            if (count.Max == int.MaxValue) CheckerProgress.Add(output, "Genes", n, count.Min);
            if (n < count.Min || n > count.Max) return false;
        }
        if (indices != null && list.Count >= 16)
        {
            // 每个目标一位，避免同名内源和外源基因同时命中。常规配置最多用 256 字节栈空间。
            int words = ((genes.Length - 1) >> 6) + 1;
            if (words <= 32) return MatchIndexed(list, indices, stackalloc ulong[words]);
            var buffer = System.Buffers.ArrayPool<ulong>.Shared.Rent(words);
            try { return MatchIndexed(list, indices, buffer.AsSpan(0, words)); }
            finally { System.Buffers.ArrayPool<ulong>.Shared.Return(buffer); }
        }
        // 每个目标只命中一次，同名内源与外源基因不会重复满足组合条件。
        int hits = 0;
        for (int i = 0; i < genes.Length; i++)
        {
            for (int j = 0; j < list.Count; j++)
            {
                if (list[j].def != genes[i] || !Matches(list[j])) continue;
                if (++hits >= required) return required > 0;
                break;
            }
            if (hits + genes.Length - i - 1 < required) return false;
        }
        return required == 0;
    }

    private bool MatchIndexed(List<Gene> list, Dictionary<GeneDef, int> lookup, Span<ulong> seen)
    {
        seen.Clear();
        int hits = 0;
        for (int i = 0; i < list.Count; i++)
        {
            if (hits + list.Count - i < required) return false;
            var gene = list[i];
            if (gene.def == null || !lookup.TryGetValue(gene.def, out int index)) continue;
            ref ulong word = ref seen[index >> 6];
            ulong bit = 1UL << (index & 63);
            if ((word & bit) != 0 || !Matches(gene)) continue;
            word |= bit;
            if (++hits >= required) return required > 0;
        }
        return required == 0;
    }
}
