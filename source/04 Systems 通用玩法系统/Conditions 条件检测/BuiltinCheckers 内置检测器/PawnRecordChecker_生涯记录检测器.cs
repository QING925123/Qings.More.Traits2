#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers;

/// <summary>读取原版累计记录。将时间阈值预先换算为 tick，避免每次读取时除法和取整。</summary>
internal sealed class PawnRecordChecker : RuleChecker
{
    private enum RecordTimeUnit { Ticks, Hours, Days }
    private readonly RecordDef[] records;
    private readonly RuleRange[] ranges;
    private readonly int required;
    private readonly float scale;
    private readonly RecordTimeUnit unit;

    internal PawnRecordChecker(RuleArgs args) : base("PawnRecord")
    {
        records = args.Defs<RecordDef>("recordDef");
        required = args.Required(records.Length);
        unit = args.Choice("unit", RecordTimeUnit.Ticks);
        scale = unit switch { RecordTimeUnit.Hours => 2500f, RecordTimeUnit.Days => 60000f, _ => 1f };
        ranges = new RuleRange[records.Length];
        bool common = args.Has("minValue") || args.Has("maxValue");
        var limits = args.Range("Value", float.NegativeInfinity, float.PositiveInfinity);
        for (int i = 0; i < records.Length; i++)
        {
            string prefix = records[i].defName + ".";
            if (!common && !args.Has(prefix + "minValue") && !args.Has(prefix + "maxValue"))
                throw new ArgumentException(prefix + "缺少记录阈值");
            if (scale != 1 && records[i].type != RecordType.Time)
                throw new ArgumentException(prefix + "仅时间记录可使用小时或天");
            var r = args.Range("Value", limits.Min, limits.Max, prefix);
            ranges[i] = new(r.Min * scale, r.Max * scale);
        }
    }

    public override void CollectProgress(Pawn pawn, List<CheckerProgress> output)
    {
        if (required != records.Length || pawn.records == null) return;
        for (int i = 0; i < records.Length; i++)
        {
            if (float.IsFinite(ranges[i].Max)) continue;
            string metric = records[i].type == RecordType.Time ? unit.ToString() : "Record";
            CheckerProgress.Add(output, metric, pawn.records.GetValue(records[i]) / scale, ranges[i].Min / scale, records[i]);
        }
    }

    protected override bool DoCheck(ConditionCheckContext context)
    {
        var tracker = context.Pawn.records;
        if (tracker == null) return false;
        int hits = 0;
        for (int i = 0; i < records.Length; i++)
        {
            if (ranges[i].Includes(tracker.GetValue(records[i])) && ++hits >= required) return required > 0;
            if (hits + records.Length - i - 1 < required) return false;
        }
        return required == 0;
    }
}
