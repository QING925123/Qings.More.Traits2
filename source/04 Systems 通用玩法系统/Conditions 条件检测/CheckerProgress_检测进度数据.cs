#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using QING_Traits.History;

namespace QING_Traits.ConditionCheckers;

/// <summary>单个下限目标的快照。比例只表示该目标，不能推断整个复合条件是否满足。</summary>
internal readonly record struct CheckerProgress(string Metric, float Value, float Target, Def? Subject)
{
    internal float Fraction => Math.Clamp(Value / Target, 0f, 1f);
    internal bool Reached => Value >= Target;

    internal static void Add(List<CheckerProgress>? output, string metric, float value, float target, Def? subject = null)
    {
        if (output != null && target > 0 && float.IsFinite(target))
            output.Add(new(metric, value, target, subject));
    }
}
