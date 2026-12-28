using RimWorld;
using System.Collections.Generic;
using Verse;
using Verse.AI;

namespace QING_Traits;

public sealed class CompProperties_SwiftStep : CompProperties_AbilityEffect
{
    public CompProperties_SwiftStep() => compClass = typeof(CompAbilityEffect_SwiftStep);
}

internal sealed class CompAbilityEffect_SwiftStep : CompAbilityEffect
{
    public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
    {
        Pawn pawn = parent.pawn;
        IntVec3 cell = target.Cell;
        if (pawn.Spawned && cell.InBounds(pawn.Map) && cell != pawn.Position &&
            cell.Standable(pawn.Map) && cell.GetFirstPawn(pawn.Map) == null &&
            pawn.CanReach(cell, PathEndMode.OnCell, Danger.Deadly))
            return true;
        if (throwMessages)
            Messages.Message("QING_SwiftStep_Invalid".Translate(), pawn, MessageTypeDefOf.RejectInput, false);
        return false;
    }
}

// 两个持续动作都由原版技能下单。只在实际开始时扣充能，重载正在进行的动作时不再扣费。
public abstract class JobDriver_TraitAction : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

    protected bool LostAbility => !pawn.Spawned || pawn.DeadOrDowned || !pawn.Drafted ||
        job.ability == null || pawn.abilities?.GetAbility(job.ability.def) != job.ability ||
        TraitSilence.BlocksAbility(job.ability);

    protected bool BeginCast()
    {
        Ability ability = job.ability;
        if (LostAbility || !ability.CanCast || !ability.verb.ValidateTarget(TargetA) ||
            !ability.Activate(TargetA, LocalTargetInfo.Invalid))
        {
            EndJobWith(JobCondition.Incompletable);
            return false;
        }
        ability.lastCastTick = GenTicks.TicksGame;
        return true;
    }

    internal static void Refresh(Pawn target, HediffDef def)
    {
        Hediff effect = target.health.hediffSet.GetFirstHediffOfDef(def);
        if (effect == null)
            target.health.AddHediff(def);
        else
            effect.TryGetComp<HediffComp_Disappears>()?.ResetElapsedTicks();
    }
}

public sealed class JobDriver_SwiftStep : JobDriver_TraitAction
{
    private bool running;
    private bool exhausted;
    // 不保存历史位置。读档后从当前格重新采样，避免从旧位置穿墙连线。
    private AbilityFxLifecycle.Trail trail;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref running, "qingRunning");
        Scribe_Values.Look(ref exhausted, "qingExhausted");
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        AddFailCondition(() => LostAbility || (running &&
            !pawn.health.hediffSet.HasHediff(QING_TraitsDefOf.QING_SwiftStride)));
        AddFinishAction(_ =>
        {
            if (!running) return;
            if (pawn.Spawned && pawn.Position == TargetA.Cell && job.ability != null)
                AbilityFxLifecycle.Sample(trail, pawn, job.ability.def, true);
            running = false;
            Hediff effect = pawn.health.hediffSet.GetFirstHediffOfDef(QING_TraitsDefOf.QING_SwiftStride);
            if (effect != null) pawn.health.RemoveHediff(effect);
            if (exhausted && !pawn.Dead) Refresh(pawn, QING_TraitsDefOf.QING_Winded);
        });

        Toil start = ToilMaker.MakeToil("SwiftStep");
        start.defaultCompleteMode = ToilCompleteMode.Instant;
        start.initAction = () =>
        {
            if (!BeginCast()) return;
            running = true;
            AbilityAudio.Play(job.ability, pawn);
            exhausted = job.ability.RemainingCharges == 0;
            job.locomotionUrgency = LocomotionUrgency.Sprint;
            Refresh(pawn, QING_TraitsDefOf.QING_SwiftStride);
            trail = AbilityFxLifecycle.Sample(null, pawn, job.ability.def, false);
        };
        yield return start;
        // 沿原版路径冲刺，墙体、门、陷阱、地形代价照常生效。
        Toil run = Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.OnCell);
        run.AddPreTickAction(() =>
        {
            if (job.ability != null)
                trail = AbilityFxLifecycle.Sample(trail, pawn, job.ability.def, false);
        });
        yield return run;
    }
}
