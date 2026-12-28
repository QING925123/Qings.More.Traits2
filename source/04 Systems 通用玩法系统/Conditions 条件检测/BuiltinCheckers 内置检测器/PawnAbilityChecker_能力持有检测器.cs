#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers;

/// <summary>按能力实例区分常驻列表与装备、健康状态等额外授予的能力。</summary>
internal sealed class PawnAbilityChecker : RuleChecker
{
    private enum AbilitySource { All, Permanent, Temporary }
    private readonly AbilitySource source;
    private readonly AbilityDef[] defs;
    private readonly int required;
    private readonly bool psycast, checkCount;
    private readonly RuleRange level;
    private readonly (int Min, int Max) count;

    internal PawnAbilityChecker(RuleArgs args) : base("PawnAbility")
    {
        source = args.Choice("source", AbilitySource.All);
        defs = args.Defs<AbilityDef>("abilityDef", true);
        if (defs.Length > 0) required = args.Required(defs.Length);
        psycast = args.Flag("psycastOnly") || args.Has("minLevel") || args.Has("maxLevel");
        level = args.Range("Level", 0, int.MaxValue);
        checkCount = args.Has("minCount") || args.Has("maxCount");
        if (defs.Length == 0 && !checkCount && !psycast) throw new ArgumentException("缺少能力条件");
        count = args.Counts();
    }

    [ThreadStatic] private static HashSet<Ability>? freePermanent;

    private bool Accept(Ability a, List<Ability> permanent, HashSet<Ability>? index) =>
        (!psycast || (a.def.IsPsycast && level.Includes(a.def.level))) &&
        (source != AbilitySource.Temporary || !(index?.Contains(a) ?? permanent.Contains(a)));

    protected override bool DoCheck(ConditionCheckContext context) => Read(context.Pawn, null);
    public override void CollectProgress(Pawn pawn, List<CheckerProgress> output) => Read(pawn, output);

    private bool Read(Pawn pawn, List<CheckerProgress>? output)
    {
        var tracker = pawn.abilities;
        if (tracker == null || (psycast && !ModsConfig.RoyaltyActive)) return false;
        var permanent = tracker.abilities;
        var list = source == AbilitySource.Permanent ? permanent : tracker.AllAbilitiesForReading;
        // 原版会重排和筛选完整列表，不能通过下标或 Def 推断来源。少量点查直接比对实例。
        if (source != AbilitySource.Temporary || permanent.Count < 32 || list.Count < 16 ||
            (!checkCount && defs.Length is > 0 and < 8))
            return Evaluate(list, permanent, null, output);

        var index = freePermanent ?? new HashSet<Ability>();
        freePermanent = null;
        try
        {
            index.EnsureCapacity(permanent.Count);
            for (int i = 0; i < permanent.Count; i++) index.Add(permanent[i]);
            return Evaluate(list, permanent, index, output);
        }
        finally
        {
            index.Clear();
            freePermanent = index;
        }
    }

    private bool Evaluate(List<Ability> list, List<Ability> permanent, HashSet<Ability>? index,
        List<CheckerProgress>? output)
    {
        if (checkCount || defs.Length == 0)
        {
            int n = list.Count;
            if (psycast || source == AbilitySource.Temporary)
            {
                n = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    if (!Accept(list[i], permanent, index)) continue;
                    if (++n > count.Max) return false;
                    if (output == null && count.Max == int.MaxValue && n >= count.Min) break;
                }
            }
            if (n > count.Max) return false;
            if (count.Max == int.MaxValue) CheckerProgress.Add(output, psycast ? "Psycasts" : "Abilities", n, count.Min);
            if (n < count.Min) return false;
        }
        int hits = 0;
        for (int i = 0; i < defs.Length; i++)
        {
            for (int j = 0; j < list.Count; j++)
            {
                if (list[j].def != defs[i] || !Accept(list[j], permanent, index)) continue;
                if (++hits >= required) return required > 0;
                break;
            }
            if (hits + defs.Length - i - 1 < required) return false;
        }
        return required == 0;
    }
}
