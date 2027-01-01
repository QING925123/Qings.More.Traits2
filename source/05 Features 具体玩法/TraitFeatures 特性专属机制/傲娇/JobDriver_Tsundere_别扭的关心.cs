using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace QING_Traits;

public class JobGiver_Tsundere : ThinkNode_JobGiver
{
    internal const float ConcernMood = 0.4f;
    internal const float HungryLevel = 0.4f;
    internal static bool Available(Pawn p) =>
        p != null && p.Spawned && !p.Drafted && !p.InMentalState && p.Awake() && !p.IsBurning() && !p.HostileTo(Faction.OfPlayer);

    internal static bool Hungry(Pawn p) => p.needs.food?.CurLevelPercentage < HungryLevel &&
        !p.Downed && p.inventory != null && p.CurJobDef != JobDefOf.Ingest;

    internal static bool NeedsVisit(Pawn other) => other.InBed() && other.health.summaryHealth.SummaryHealthPercent < 1f;

    private static Thing MealFor(Pawn giver, Pawn other)
    {
        if (!Hungry(other) || !giver.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation))
            return null;
        foreach (Thing item in other.inventory.innerContainer)
            if (item.def.ingestible?.preferability >= FoodPreferability.MealAwful && other.WillEat(item))
                return null;
        Thing meal = FoodUtility.BestFoodSourceOnMap(giver, other, false, out _, allowPlant: false,
            allowDrug: false, allowCorpse: false, allowDispenserFull: false, allowDispenserEmpty: false,
            minPrefOverride: FoodPreferability.MealAwful);
        return meal != null && meal.Spawned && meal.IngestibleNow && !meal.IsForbidden(other) &&
            giver.carryTracker.AvailableStackSpace(meal.def) > 0 &&
            giver.CanReserveAndReach(meal, PathEndMode.ClosestTouch, Danger.None, 1, 1) ? meal : null;
    }

    protected override Job TryGiveJob(Pawn pawn)
    {
        if (!Tsundere.Active(pawn) || !Available(pawn) || pawn.Downed || pawn.carryTracker.CarriedThing != null ||
            pawn.needs.food?.CurLevelPercentage < 0.3f || pawn.needs.rest?.CurLevelPercentage < 0.3f ||
            pawn.timetable?.CurrentAssignment.allowJoy == false)
            return null;
        var state = GameComponent_Tsundere.Instance;
        if (!state.Ready(pawn) || !QING_TraitCache.CanTrigger("QING_Tsundere_VisitCheck", pawn, 600))
            return null;
        Pawn other = Tsundere.Favorite(pawn);
        if (other == null || other.Map != pawn.Map || !Available(other) || other.needs.mood == null ||
            other.Position.IsForbidden(pawn) || !pawn.CanReach(other, PathEndMode.Touch, Danger.None))
            return null;

        bool visit = state.Recovered(pawn, other) || NeedsVisit(other) || other.needs.mood.CurLevelPercentage < ConcernMood;
        Thing meal = visit ? null : MealFor(pawn, other);
        if (!visit && meal == null)
            return null;
        Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("QING_Tsundere_Visit"), other);
        if (meal != null)
        {
            job.targetB = meal;
            job.count = 1;
        }
        job.expiryInterval = 1800;
        return job;
    }
}

public class JobDriver_Tsundere : JobDriver
{
    private Pawn Other => (Pawn)job.targetA.Thing;

    // 不预约病人，医生和救援任务仍可接近。
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        !job.targetB.IsValid || pawn.Reserve(job.targetB, job, 1, 1, null, errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => !JobGiver_Tsundere.Available(pawn) || !JobGiver_Tsundere.Available(Other) ||
            Other.Map != pawn.Map || Other.Position.IsForbidden(pawn));
        if (job.targetB.IsValid)
        {
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.ClosestTouch)
                .FailOnDespawnedNullOrForbidden(TargetIndex.B);
            yield return Toils_Haul.StartCarryThing(TargetIndex.B);
        }
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        yield return Toils_General.Wait(90, TargetIndex.A).FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        Toil finish = ToilMaker.MakeToil("TsundereVisit");
        finish.initAction = FinishVisit;
        finish.defaultCompleteMode = ToilCompleteMode.Instant;
        yield return finish;
    }

    private void FinishVisit()
    {
        Pawn other = Other;
        var state = GameComponent_Tsundere.Instance;
        if (!Tsundere.Active(pawn) || !state.Ready(pawn) || Tsundere.Favorite(pawn) != other ||
            other.needs.mood == null || !pawn.CanReachImmediate(other, PathEndMode.Touch))
            return;

        string action;
        if (job.targetB.IsValid)
        {
            Thing meal = pawn.carryTracker.CarriedThing;
            if (meal == null || !JobGiver_Tsundere.Hungry(other) || !meal.IngestibleNow ||
                !other.WillEat(meal, pawn) ||
                !pawn.carryTracker.innerContainer.TryTransferToContainer(meal, other.inventory.innerContainer))
                return;
            action = "Meal";
        }
        else if (state.Recovered(pawn, other))
            action = "Safe";
        else if (JobGiver_Tsundere.NeedsVisit(other))
            action = "Bed";
        else if (other.needs.mood.CurLevelPercentage < JobGiver_Tsundere.ConcernMood)
            action = "Comfort";
        else
            return;

        state.Visited(pawn);
        bool seen = Tsundere.Observed(pawn, other);
        string scene = action == "Safe" ? action : action + (seen ? "Public" : "Private");
        Tsundere.Say(pawn, scene);
        var interaction = DefDatabase<InteractionDef>.GetNamed("QING_Tsundere_" + scene);
        MoteMaker.MakeInteractionBubble(pawn, other, interaction.interactionMote, interaction.GetSymbol());
        Find.PlayLog.Add(new PlayLogEntry_Interaction(interaction, pawn, other, new()));
        Tsundere.Remember(pawn, other, action == "Safe" ? "Relief" : seen ? "Flustered" : "Quiet");
        Tsundere.Remember(other, pawn, action == "Safe" ? "Reunion" : seen ? "Care" : "Warmth");
        Tsundere.Remember(other, pawn, "Kind");
    }
}
