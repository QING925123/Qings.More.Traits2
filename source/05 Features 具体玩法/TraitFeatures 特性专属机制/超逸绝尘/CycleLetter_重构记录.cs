using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits;

public sealed class CycleLetter : ChoiceLetter
{
    private Pawn owner;
    private int index;
    public override bool CanDismissWithRightClick => owner == null || owner.Discarded || Round == null;
    private CycleProgress Saved => Current.Game?.GetComponent<CycleQueue>()?.FindHistory(owner);
    private CycleRound Round => Saved?.Rounds.ElementAtOrDefault(index);

    internal static void Send(Hediff_PerfectCycle state, int number)
    {
        var p = state.pawn;
        var label = "QING_Cycle_Title".Translate(p.LabelShortCap, number + 1);
        var body = "QING_Cycle_Body".Translate(p.LabelShortCap,
            Hediff_PerfectCycle.ModuleName(state.Rounds[number].Module), 6 - number);
        if (number == 6) body = "QING_Cycle_Last".Translate().ToString() + "\n\n" + body.ToString();
        var letter = (CycleLetter)LetterMaker.MakeLetter(label, body, CycleDefs.QING_CycleLetter, new LookTargets(p));
        letter.owner = p;
        letter.index = number;
        letter.title = label.ToString();
        Find.LetterStack.ReceiveLetter(letter);
    }

    public override IEnumerable<DiaOption> Choices
    {
        get
        {
            if (ArchivedOnly || owner == null || owner.Discarded || Round is not { Choice: null } round)
            {
                yield return Option_Close;
                yield break;
            }
            foreach (var key in round.Options)
            {
                var reward = CycleReward.Pool.First(x => x.Key == key);
                yield return new DiaOption(reward.Describe()) {
                    resolveTree = true,
                    action = () => {
                        if (ArchivedOnly) return;
                        var state = Hediff_PerfectCycle.Get(owner);
                        // 卸下特性后仍可处理旧信。升变需等特性重新生效。
                        if (state?.Choose(index, key) ?? Saved?.Choose(index, key) == true)
                            Find.LetterStack.RemoveLetter(this);
                    }
                };
            }
            yield return Option_Postpone;
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref owner, "cycleOwner");
        Scribe_Values.Look(ref index, "cycleIndex");
    }
}
