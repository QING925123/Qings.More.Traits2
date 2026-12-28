#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers;

/// <summary>每个状态只统计严重度符合的实例。临时计数属于本次调用，避免多个角色共享可变数组。</summary>
internal sealed class PawnMultiHediffChecker : RuleChecker
{
    private readonly Dictionary<HediffDef, int> indices = new();
    private readonly RuleRange[] severity;
    private readonly (int Min, int Max)[] counts;
    private readonly int required;
    private readonly bool total, canStopAtMinimum;
    private readonly (int Min, int Max) sum;

    internal PawnMultiHediffChecker(RuleArgs args) : base("PawnMultiHediff")
    {
        var defs = args.Defs<HediffDef>("hediffDef");
        total = args.IsTotalCount();
        canStopAtMinimum = true;
        if (total) sum = args.Counts();
        else required = args.Required(defs.Length);
        severity = new RuleRange[defs.Length];
        counts = new (int, int)[defs.Length];
        for (int i = 0; i < defs.Length; i++)
        {
            indices.Add(defs[i], i);
            string prefix = defs[i].defName + ".";
            severity[i] = args.Range("Severity", float.NegativeInfinity, float.PositiveInfinity, prefix);
            if (!total)
            {
                counts[i] = args.Counts(prefix);
                if (counts[i].Min == 0 || counts[i].Max != int.MaxValue) canStopAtMinimum = false;
            }
        }
    }

    protected override bool DoCheck(ConditionCheckContext context) => Read(context.Pawn, null);
    public override void CollectProgress(Pawn pawn, List<CheckerProgress> output) => Read(pawn, output);

    private bool Read(Pawn pawn, List<CheckerProgress>? output)
    {
        var list = pawn.health?.hediffSet?.hediffs;
        if (list == null) return false;
        // 大型整合包的长列表从池借用，常规规则最多占用 512 字节栈空间。
        if (total) return Evaluate(list, [], output);
        if (counts.Length <= 128) return Evaluate(list, stackalloc int[counts.Length], output);
        int[] buffer = System.Buffers.ArrayPool<int>.Shared.Rent(counts.Length);
        try { return Evaluate(list, buffer.AsSpan(0, counts.Length), output); }
        finally { System.Buffers.ArrayPool<int>.Shared.Return(buffer); }
    }

    private bool Evaluate(List<Hediff> list, Span<int> found, List<CheckerProgress>? output)
    {
        found.Clear();
        // 进度提示需要精确数量。有上限的分项可能先达标再超限，不能提前认定命中。
        bool shortCircuit = output == null && canStopAtMinimum;
        int number = 0;
        for (int i = 0; i < list.Count; i++)
        {
            var h = list[i];
            if (!indices.TryGetValue(h.def, out int index) || !severity[index].Includes(h.Severity)) continue;
            if (total)
            {
                if (++number > sum.Max) return false;
                if (shortCircuit && sum.Max == int.MaxValue && number >= sum.Min) return true;
            }
            else if (++found[index] == counts[index].Min && shortCircuit && ++number >= required)
                return required > 0;
        }
        if (output != null)
        {
            if (total && sum.Max == int.MaxValue) CheckerProgress.Add(output, "Hediffs", number, sum.Min);
            else if (!total && required == counts.Length)
                foreach (var (def, index) in indices)
                    if (counts[index].Max == int.MaxValue)
                        CheckerProgress.Add(output, "Hediffs", found[index], counts[index].Min, def);
        }
        if (total) return number >= sum.Min && number <= sum.Max;
        int hits = 0;
        for (int i = 0; i < counts.Length; i++)
            if (found[i] >= counts[i].Min && found[i] <= counts[i].Max && ++hits >= required)
                return required > 0;
        return required == 0;
    }
}
