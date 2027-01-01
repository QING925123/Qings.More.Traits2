using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace QING_Traits;

internal static partial class BestFriend
{
    internal static void Record(Pawn p, string key, Pawn other = null)
    {
        var def = DefDatabase<InteractionDef>.GetNamed(Prefix + key);
        if (other == null) Find.PlayLog.Add(new PlayLogEntry_InteractionSinglePawn(def, p, new()));
        else Find.PlayLog.Add(new PlayLogEntry_Interaction(def, p, other, new()));
    }

    internal static bool Grieving(Pawn owner) => Memories(owner)?.GetFirstMemoryOfDef(Thought("Loss")) != null;
    internal static bool CatServant(Pawn p, Pawn pet) =>
        QING_TraitCache.HasTrait(p, "QING_MN") && ThoughtWorker_MN_Company.IsCat(pet.def);

    // 不强制双方寻路。只在当天首次满足时道晚安，失去伙伴的独白每天最多出现一次。
    internal static void QuietMoment(Pawn p)
    {
        if (!p.Spawned || p.Drafted || p.Downed || p.InMentalState) return;
        var page = FriendJournal.Page(p);
        bool bed = p.CurJobDef == JobDefOf.LayDown && p.InBed();
        if (page.call != Day && Grieving(p))
        {
            if (bed || (p.Awake() && Rand.Chance(0.04f)))
            {
                page.call = Day;
                Record(p, bed ? "Silence" : "Calling");
                return;
            }
        }
        if (!bed || page.night == Day || Sole(p) is not { Spawned: true } pet ||
            pet.Map != p.Map || !p.Position.InHorDistOf(pet.Position, 6f) ||
            !GenSight.LineOfSight(p.Position, pet.Position, p.Map)) return;
        page.night = Day;
        Record(p, CatServant(p, pet) ? "Pillow" : "Night", pet);
    }

    internal static void Boast(Pawn p, Pawn listener)
    {
        if (!Active(p) || listener?.RaceProps.Humanlike != true || listener == p ||
            Sole(p) is not { } pet || FriendJournal.Page(p).boast == Day || !Rand.Chance(0.35f)) return;
        FriendJournal.Page(p).boast = Day;
        bool cat = ThoughtWorker_MN_Company.IsCat(pet.def);
        string response = Active(listener) ? "Kindred" :
            QING_TraitCache.HasTrait(listener, "QING_DWKJ") ? "Fear" :
            cat && QING_TraitCache.HasTrait(listener, "QING_MN") ? "Taste" :
            QING_TraitCache.HasTrait(listener, "QING_XSS") ? "Expert" : "Story";
        Gain(listener, response, p);
        bool kiiro = listener.def.defName == "Kiiro_Race" && CatServant(p, pet);
        Record(p, kiiro ? "Translate" : cat && CatServant(p, pet) ? "Box" : "Boast", listener);
        if (kiiro) Gain(listener, "NotCat", p);
    }

    internal static string Care(Pawn pet) => pet.RaceProps.body?.defName switch
    {
        "Bird" => "Preen",
        "Snake" or "TurtleLike" => "Scales",
        "Monkey" or "QuadrupedAnimalWithPaws" or "QuadrupedAnimalWithPawsAndTail" or
        "QuadrupedAnimalWithHooves" or "QuadrupedAnimalWithHoovesAndHorn" or
        "QuadrupedAnimalWithHoovesAndHump" => "Brush",
        _ => "Care"
    };
}

/// <summary>仅插入娱乐和空闲节点。不占用病床或动物预约，避免阻塞救援和治疗。</summary>
public sealed class JobGiver_BestFriend : ThinkNode_JobGiver
{
    // 与 Shift 说明共用阈值，不额外执行随机判定。
    internal const float NormalTalk = 0.15f;
    internal const float LowMood = 0.4f;
    internal const float LowMoodTalk = 0.8f;
    internal const float GroomJoy = 0.9f;
    internal const float GroomChance = 0.35f;
    internal static bool Available(Pawn p) => p.Spawned && !p.Downed && !p.Drafted && !p.InMentalState &&
        !p.IsBurning() && p.Awake() && p.needs?.joy != null && p.timetable?.CurrentAssignment.allowJoy != false &&
        p.needs.food?.CurLevelPercentage is not < 0.3f && p.needs.rest?.CurLevelPercentage is not < 0.3f;

    internal static bool Ready(Pawn pet) => pet.Spawned && !pet.Downed && !pet.InMentalState &&
        !pet.IsBurning() && !pet.health.HasHediffsNeedingTend() && pet.Awake() && !pet.Drafted;

    internal static bool Idle(Pawn pet) => pet.CurJobDef == JobDefOf.Wait_Wander || pet.CurJobDef == JobDefOf.GotoWander;

    internal static bool GraveMatches(Pawn owner, Building_Grave grave) =>
        grave.Corpse?.InnerPawn is { } dead && dead.thingIDNumber == FriendJournal.Page(owner).mourning &&
        BestFriend.Grieving(owner);

    protected override Job TryGiveJob(Pawn pawn)
    {
        if (!BestFriend.Active(pawn) || !Available(pawn) || pawn.carryTracker.CarriedThing != null ||
            !QING_TraitCache.CanTrigger("QING_WEZY_Leisure", pawn, 600)) return null;
        var page = FriendJournal.Page(pawn);
        if (page.visit != BestFriend.Day && page.mourning >= 0 && BestFriend.Grieving(pawn))
        {
            foreach (var thing in pawn.Map.listerThings.ThingsInGroup(ThingRequestGroup.Grave))
                if (thing is Building_Grave grave && GraveMatches(pawn, grave) && !grave.IsForbidden(pawn) &&
                    pawn.CanReach(grave, PathEndMode.Touch, Danger.None))
                    return Make("Visit", grave);
        }
        bool talk = page.talk != BestFriend.Day;
        bool groom = page.groom != BestFriend.Day;
        if ((!talk && !groom) || BestFriend.Sole(pawn) is not { } pet || pet.Map != pawn.Map || !Ready(pet) ||
            !Idle(pet) || pet.HostileTo(pawn) || pet.Position.IsForbidden(pawn) ||
            !pawn.CanReach(pet, PathEndMode.Touch, Danger.None)) return null;

        if (talk && Rand.Chance(pawn.needs.mood?.CurLevelPercentage < LowMood ? LowMoodTalk : NormalTalk))
            return Make("Talk", pet);
        if (groom && pawn.needs.joy.CurLevelPercentage < GroomJoy && Rand.Chance(GroomChance))
            return Make(BestFriend.Care(pet), pet);
        return null;
    }

    private static Job Make(string key, Thing target)
    {
        var job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed(BestFriend.Prefix + "Job_" + key), target);
        job.expiryInterval = 2000;
        return job;
    }
}

public sealed class JobDriver_BestFriend : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => !BestFriend.Active(pawn) || !JobGiver_BestFriend.Available(pawn) ||
            job.targetA.Cell.IsForbidden(pawn) || job.targetA.Cell.GetDangerFor(pawn, pawn.Map) != Danger.None);
        if (job.targetA.Thing is Building_Grave grave)
        {
            this.FailOn(() => grave.IsForbidden(pawn) || !JobGiver_BestFriend.GraveMatches(pawn, grave));
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Toils_General.Wait(450, TargetIndex.A).FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        }
        else if (job.targetA.Thing is Pawn pet)
        {
            this.FailOn(() => !JobGiver_BestFriend.Ready(pet) || pet.HostileTo(pawn) || BestFriend.Sole(pawn) != pet);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            // WaitWith 会令对方停下，接触时再次检查，绝不打断运送、进食或作战。
            var wait = Toils_General.WaitWith(TargetIndex.A, 600, face: TargetIndex.A);
            wait.AddPreInitAction(() =>
            {
                if (!JobGiver_BestFriend.Idle(pet)) EndJobWith(JobCondition.Incompletable);
            });
            yield return wait;
        }
        else yield break;
        var finish = ToilMaker.MakeToil("FriendVisit");
        finish.initAction = Finish;
        finish.defaultCompleteMode = ToilCompleteMode.Instant;
        yield return finish;
    }

    private void Finish()
    {
        var page = FriendJournal.Page(pawn);
        if (job.targetA.Thing is Building_Grave)
        {
            page.visit = BestFriend.Day;
            BestFriend.Gain(pawn, "AtGrave");
            BestFriend.Record(pawn, "Visit");
            return;
        }
        var pet = (Pawn)job.targetA.Thing;
        bool talk = job.def.defName == "QING_WEZY_Job_Talk";
        if (talk) page.talk = BestFriend.Day;
        else page.groom = BestFriend.Day;
        pawn.needs.joy.GainJoy(talk ? 0.15f : 0.1f, JoyKindDefOf.Social);
        BestFriend.Gain(pawn, talk ? "Heard" : "Groomed");
        string key = talk ? pet.RaceProps.body?.defName switch
        {
            "Bird" => "BirdTalk",
            "Snake" or "TurtleLike" => "ScalesTalk",
            _ => "Talk"
        } : BestFriend.Care(pet);
        if (BestFriend.CatServant(pawn, pet)) key = talk ? "CatTalk" : "Kiss";
        BestFriend.Record(pawn, key, pet);
    }
}
