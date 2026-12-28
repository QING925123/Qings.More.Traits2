#nullable enable
using QING_Traits.ConditionCheckers;
using RimWorld;
using Verse;

namespace QING_Traits;

public class ThoughtWorker_TallTales : ThoughtWorker
{
    private static readonly PawnBodyPartChecker Stories = new()
    {
        Mode = BodyPartCheckMode.HasOldInjury,
        CountDistinctParts = true,
        MinCount = 3
    };

    protected override ThoughtState CurrentStateInternal(Pawn p) =>
        Stories.Check(new ConditionCheckContext(p)) ? ThoughtState.ActiveAtStage(0) : ThoughtState.Inactive;
}

public class ThoughtWorker_LooksFirst : ThoughtWorker
{
    private static readonly PawnBodyPartChecker Missing = new()
    {
        Mode = BodyPartCheckMode.MissingBodyPart,
        TargetBodyPartDefNames = ["Eye", "Ear", "Nose"]
    };

    private static PawnBodyPartChecker Face(BodyPartCheckMode mode) => new()
    {
        Mode = mode,
        TargetBodyPartDefNames = ["Eye", "Ear", "Nose", "Jaw"]
    };

    private static readonly PawnBodyPartChecker Scar = Face(BodyPartCheckMode.HasOldInjury);
    private static readonly PawnBodyPartChecker Injury = Face(BodyPartCheckMode.BodyPartInjured);
    private static readonly PawnBodyPartChecker MissingAny = Face(BodyPartCheckMode.MissingBodyPart);
    private static readonly PawnBodyPartChecker Present = Face(BodyPartCheckMode.BodyPartPresent);

    protected override ThoughtState CurrentStateInternal(Pawn p)
    {
        var context = new ConditionCheckContext(p);
        if (Missing.Check(context)) return ThoughtState.ActiveAtStage(2);
        if (Scar.Check(context)) return ThoughtState.ActiveAtStage(1);
        // 单独缺下颌或只有新伤时不给完好加成。替代部件按已补全处理。
        if (MissingAny.Check(context) || Injury.Check(context) || !Present.Check(context))
            return ThoughtState.Inactive;
        return ThoughtState.ActiveAtStage(0);
    }
}
