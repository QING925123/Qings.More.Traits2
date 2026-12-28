#nullable enable
using RimWorld;
using Verse;

namespace QING_Traits;

internal static class AdventurerUtility
{
    private const string DefName = "QING_Hediff_QuestProgress";
    private static HediffDef? Def => DefDatabase<HediffDef>.GetNamedSilentFail(DefName);
    internal static HediffCompProperties_QuestProgress? Config => Def?.CompProps<HediffCompProperties_QuestProgress>();
    internal static HediffComp_QuestProgress? Component(Pawn pawn) =>
        Def is { } def ? pawn.health?.hediffSet?.GetFirstHediffOfDef(def)?.TryGetComp<HediffComp_QuestProgress>() : null;

    // 直接检查原始列表。被基因压制或暂时静默时 HasTrait 可能返回 false，不能据此清档。
    internal static bool Owns(Pawn pawn) =>
        pawn.story?.traits?.allTraits?.Exists(t => t?.def == QING_TraitsDefOf.QING_MXZ) == true;

    internal static bool Active(Pawn pawn) => !pawn.Dead && !pawn.Destroyed && pawn.IsColonist &&
        QING_TraitCache.HasTrait(pawn, "QING_MXZ") && !TraitSilence.Suppresses(pawn, QING_TraitsDefOf.QING_MXZ);

    internal static void Announce(Pawn pawn, AdventurerStage rank, HediffCompProperties_QuestProgress config)
    {
        var title = "QING_Adventurer_Promotion".Translate(pawn.LabelShortCap, rank.label);
        if (config.Ranks.IndexOf(rank) == 5 || rank == config.Ranks[^1])
            Find.LetterStack.ReceiveLetter(title, rank.description, LetterDefOf.PositiveEvent, pawn);
        else Messages.Message(title, pawn, MessageTypeDefOf.PositiveEvent);
    }
}
