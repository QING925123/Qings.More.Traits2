#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using QING_Traits.History;

namespace QING_Traits.ConditionCheckers;

/// <summary>个人归属只认接受者。成功率的分母只包含已接受且有明确成败的任务。</summary>
internal sealed class QuestHistoryChecker : RuleChecker
{
    private enum QuestScope { Colony, Accepter }
    private readonly bool includeHidden, personal, checkRate;
    private readonly QuestScriptDef[] roots;
    private readonly RuleRange success, failure, rate, kinds;

    internal QuestHistoryChecker(RuleArgs args) : base("QuestHistory")
    {
        personal = args.Choice("scope", QuestScope.Colony) == QuestScope.Accepter;
        includeHidden = args.Flag("includeHidden");
        roots = args.Defs<QuestScriptDef>("questDef", true);
        checkRate = args.Has("minSuccessRate") || args.Has("maxSuccessRate");
        bool limited = checkRate || args.Has("minFailure") || args.Has("maxFailure") ||
                       args.Has("minDistinct") || args.Has("maxDistinct") || args.Has("maxSuccess") || args.Has("minSuccess");
        if (!limited && roots.Length == 0) throw new ArgumentException("缺少任务条件");
        success = args.Range("Success", limited ? 0 : 1, int.MaxValue);
        failure = args.Range("Failure", 0, int.MaxValue);
        kinds = args.Range("Distinct", 0, int.MaxValue);
        rate = args.Range("SuccessRate", 0, 100);
        if (success.Min < 0 || failure.Min < 0 || kinds.Min < 0 || rate.Min < 0 || rate.Max > 100)
            throw new ArgumentException("任务数量或成功率超出范围");
    }

    protected override bool UseTickCache => false;
    protected override bool DoCheck(ConditionCheckContext context) => Evaluate(context.Pawn, null);
    public override void CollectProgress(Pawn pawn, List<CheckerProgress> output) => Evaluate(pawn, output);

    private bool Evaluate(Pawn pawn, List<CheckerProgress>? output)
    {
        var history = GameComponent_TraitHistory.Instance;
        if (history == null || Find.QuestManager?.QuestsListForReading is not { } list) return false;
        var n = history.Quests.Read(list, personal ? pawn.thingIDNumber : -1, includeHidden, roots);
        int total = n.Success + n.Failure;
        float percent = total == 0 ? 0 : 100f * n.Success / total;
        var subject = roots.Length == 1 ? roots[0] : null;
        if (success.Max == int.MaxValue) CheckerProgress.Add(output, "Success", n.Success, success.Min, subject);
        if (failure.Max == int.MaxValue) CheckerProgress.Add(output, "Failure", n.Failure, failure.Min, subject);
        if (kinds.Max == int.MaxValue) CheckerProgress.Add(output, "Quests", n.Distinct, kinds.Min);
        if (rate.Max == 100) CheckerProgress.Add(output, "SuccessRate", percent, rate.Min, subject);
        return success.Includes(n.Success) && failure.Includes(n.Failure) && kinds.Includes(n.Distinct) &&
               (!checkRate || total > 0 && rate.Includes(percent));
    }
}
