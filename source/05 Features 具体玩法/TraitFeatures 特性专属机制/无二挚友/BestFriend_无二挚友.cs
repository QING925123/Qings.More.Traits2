using System.Collections.Generic;
using HarmonyLib;
using QING_Traits.ConditionCheckers;
using QING_Traits.PatchSystem;
using RimWorld;
using Verse;

namespace QING_Traits;

/// <summary>每个存档独立保存互动日期和离世动物编号。不持有死亡动物引用，避免阻止世界角色清理。</summary>
internal sealed class FriendJournal : GameComponent
{
    public FriendJournal(Game game) { }
    private Dictionary<int, FriendPage> pages = new();

    internal static FriendPage Page(Pawn p)
    {
        var journal = Current.Game.GetComponent<FriendJournal>();
        if (!journal.pages.TryGetValue(p.thingIDNumber, out var page))
            journal.pages[p.thingIDNumber] = page = new FriendPage();
        return page;
    }

    public override void LoadedGame()
    {
        // 读档时远行队不会触发地图上的定期工作器。加载完成后一次性核对旧档已有的关系。
        foreach (var owner in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists_NoLodgers)
            if (BestFriend.Active(owner)) BestFriend.Refresh(owner);
    }

    public override void ExposeData()
    {
        Scribe_Collections.Look(ref pages, "qingFriendPages", LookMode.Value, LookMode.Deep);
        pages ??= new();
    }
}

internal sealed class FriendPage : IExposable
{
    internal int talk = -1, groom = -1, visit = -1, night = -1, call = -1, boast = -1, mourning = -1;
    internal List<int> lost = new();

    public void ExposeData()
    {
        Scribe_Values.Look(ref talk, "talk", -1);
        Scribe_Values.Look(ref groom, "groom", -1);
        Scribe_Values.Look(ref visit, "visit", -1);
        Scribe_Values.Look(ref night, "night", -1);
        Scribe_Values.Look(ref call, "call", -1);
        Scribe_Values.Look(ref boast, "boast", -1);
        Scribe_Values.Look(ref mourning, "mourning", -1);
        Scribe_Collections.Look(ref lost, "lost", LookMode.Value);
        lost ??= new();
    }
}

/// <summary>记录死亡前每位持有者的资格。两只变一只时只刷新幸存伙伴，不发放本特性的死亡惩罚。</summary>
internal struct FriendDeath
{
    private List<(Pawn owner, bool sole)> owners;
    private Pawn partner;

    internal static FriendDeath Capture(Pawn victim)
    {
        FriendDeath result = default;
        if (victim.Dead || victim.relations == null) return result;
        if (!victim.RaceProps.Animal)
        {
            if (BestFriend.Active(victim)) result.partner = BestFriend.Sole(victim);
            return result;
        }
        foreach (var r in victim.relations.DirectRelations)
            if (r.def == PawnRelationDefOf.Bond && BestFriend.Active(r.otherPawn))
                (result.owners ??= new()).Add((r.otherPawn, BestFriend.Sole(r.otherPawn) == victim));
        return result;
    }

    internal void Complete(Pawn victim, Pawn killer)
    {
        if (partner != null) BestFriend.RefreshAnimal(partner);
        if (owners == null) return;
        foreach (var (owner, sole) in owners)
        {
            if (!BestFriend.Active(owner)) continue;
            if (sole) BestFriend.Mourn(owner, victim, killer);
            BestFriend.Refresh(owner);
        }
    }
}

[TraitWorkerFor("QING_WEZY")]
[TraitWorkerTick(TickGroup.TickRare)]
internal sealed class TraitWorker_BestFriend : TraitWorkerBase
{
    public override void OnAddTrait(Pawn pawn, Trait trait) => BestFriend.Refresh(pawn);
    public override void OnRemoveTrait(Pawn pawn, Trait trait) => BestFriend.Refresh(pawn);
    public override void OnSpawn(Pawn pawn, Trait trait) => BestFriend.Refresh(pawn);
    public override void OnResurrected(Pawn pawn, Trait trait) => BestFriend.Refresh(pawn);

    // 兼顾旧档、其他模组直接改动关系和抑制解除。日常逻辑仅由已有错峰调度驱动。
    public override void TickRare(Pawn pawn, Trait trait)
    {
        if (!BestFriend.Active(pawn)) return;
        BestFriend.Refresh(pawn);
        BestFriend.QuietMoment(pawn);
    }
}

internal static partial class BestFriend
{
    internal const string Prefix = "QING_WEZY_";
    internal static int Day => Find.TickManager.TicksGame / GenDate.TicksPerDay;
    internal static bool Active(Pawn p) => p is { Dead: false, Discarded: false } &&
        QING_TraitCache.HasTrait(p, "QING_WEZY");
    internal static Pawn Sole(Pawn p) => PawnAnimalBondChecker.SoleLivingAnimal(p);
    internal static ThoughtDef Thought(string name) => DefDatabase<ThoughtDef>.GetNamed(Prefix + name);
    internal static MemoryThoughtHandler Memories(Pawn p) => p.needs?.mood?.thoughts?.memories;

    internal static bool Supported(Pawn pet)
    {
        if (pet.Dead || pet.relations == null) return false;
        foreach (var r in pet.relations.DirectRelations)
            if (r.def == PawnRelationDefOf.Bond && Active(r.otherPawn) && Sole(r.otherPawn) == pet) return true;
        return false;
    }

    // 重新检查所有主人，撤销一人的贡献不能误删另一人的强化。
    internal static void RefreshAnimal(Pawn pet)
    {
        if (pet.Dead || pet.health == null || !pet.RaceProps.Animal) return;
        var def = DefDatabase<HediffDef>.GetNamed(Prefix + "Partner");
        var current = pet.health.hediffSet.GetFirstHediffOfDef(def);
        if (Supported(pet))
        {
            if (current == null) pet.health.AddHediff(def);
        }
        else if (current != null) pet.health.RemoveHediff(current);
    }

    internal static void RelationChanged(Pawn owner, Pawn animal)
    {
        if (!Active(owner) || !animal.RaceProps.Animal) return;
        if (!owner.relations.DirectRelationExists(PawnRelationDefOf.Bond, animal)) RefreshAnimal(animal);
        Refresh(owner);
    }

    internal static void AnimalReturned(Pawn animal)
    {
        if (animal.relations == null || animal.Dead) return;
        // 复活时即使原羁绊已解除，尸体上残留的强化也要撤回。
        RefreshAnimal(animal);
        foreach (var r in animal.relations.DirectRelations)
            if (r.def == PawnRelationDefOf.Bond && Active(r.otherPawn)) Refresh(r.otherPawn);
    }

    internal static void Refresh(Pawn owner)
    {
        if (Current.ProgramState != ProgramState.Playing || owner.relations == null) return;
        bool active = Active(owner);
        var page = active ? FriendJournal.Page(owner) : null;
        foreach (var r in owner.relations.DirectRelations)
        {
            var pet = r.otherPawn;
            if (r.def != PawnRelationDefOf.Bond || pet.Dead || !pet.RaceProps.Animal) continue;
            RefreshAnimal(pet);
            // 死亡与重新结伴必须是同一个编号。重逢可晚于悲伤期，不清除另一只伙伴的记忆。
            if (page == null || !page.lost.Remove(pet.thingIDNumber)) continue;
            if (page.mourning == pet.thingIDNumber)
            {
                Memories(owner)?.RemoveMemoriesOfDef(Thought("Loss"));
                page.mourning = -1;
            }
            Gain(owner, "Reunion");
        }
    }

    internal static void Gain(Pawn p, string name, Pawn other = null)
    {
        var memories = Memories(p);
        if (memories == null) return;
        var def = Thought(name);
        if (other == null) memories.RemoveMemoriesOfDef(def);
        else memories.RemoveMemoriesOfDefWhereOtherPawnIs(def, other);
        memories.TryGainMemory(def, other);
    }

    internal static void Mourn(Pawn owner, Pawn pet, Pawn killer)
    {
        var page = FriendJournal.Page(owner);
        if (page.lost.Contains(pet.thingIDNumber)) return;
        page.lost.Add(pet.thingIDNumber);
        page.mourning = pet.thingIDNumber;
        // 仅替换这只动物的原版死亡思绪。专属记忆不引用尸体，销毁尸体也保留十二天。
        Memories(owner)?.RemoveMemoriesOfDefWhereOtherPawnIs(DefDatabase<ThoughtDef>.GetNamed("BondedAnimalDied"), pet);
        Gain(owner, "Loss");
        if (killer != null && killer != owner && killer.RaceProps.Humanlike)
        {
            Memories(owner)?.RemoveMemoriesOfDefWhereOtherPawnIs(Thought("Accident"), killer);
            Memories(owner)?.RemoveMemoriesOfDefWhereOtherPawnIs(Thought("Attack"), killer);
            // 原版按击杀者存储社交思绪，仅替换本次死亡新增的一条。
            Memories(owner)?.RemoveMemoriesOfDefIf(DefDatabase<ThoughtDef>.GetNamed("KilledMyBondedAnimal"),
                memory => memory.otherPawn == killer && memory.age == 0);
            Gain(owner, "Killed", killer);
        }
        owner.mindState?.mentalStateHandler?.TryStartMentalState(MentalStateDefOf.Berserk,
            reason: Thought("Loss").stages[0].label, forced: true, forceWake: true);
    }

    internal static void Witness(Pawn animal, Pawn actor, string kind)
    {
        if (animal?.RaceProps.Animal != true || animal.Dead || animal.relations == null ||
            actor?.RaceProps.Humanlike != true) return;
        foreach (var r in animal.relations.DirectRelations)
        {
            Pawn owner = r.otherPawn;
            if (r.def != PawnRelationDefOf.Bond || owner == actor || !Active(owner) || Sole(owner) != animal) continue;
            Gain(owner, kind, actor);
        }
    }
}

/// <summary>仅强化动物。撤销抑制、失去关系和多主人共享都以当前关系为准。</summary>
public sealed class Hediff_BestFriend : Hediff
{
    // 常规关系增减由事件即时处理，健康检查兜底处理被其他模组抑制的特性。
    public override bool ShouldRemove => base.ShouldRemove || !BestFriend.Supported(pawn);

    public override void Notify_PawnPostApplyDamage(DamageInfo dinfo, float totalDamageDealt)
    {
        base.Notify_PawnPostApplyDamage(dinfo, totalDamageDealt);
        if (totalDamageDealt <= 0 || dinfo.Instigator is not Pawn actor) return;
        bool targeted = dinfo.IntendedTarget == pawn || actor.CurJob?.targetA.Thing == pawn;
        BestFriend.Witness(pawn, actor, targeted ? "Attack" : "Accident");
    }
}

// 原版动物救援不走人形的 Notify_RescuedBy。只在倒地动物确实被搬入目标床后记功。
[HarmonyPatch(typeof(RestUtility), nameof(RestUtility.TuckIntoBed))]
[QingPatchOwner("Event")]
internal static class FriendRescuePatch
{
    [HarmonyPrefix]
    internal static void Prefix(Pawn taker, Pawn takee, out bool __state) =>
        __state = takee.RaceProps.Animal && takee.Downed && taker != takee && taker.carryTracker?.CarriedThing == takee;

    [HarmonyPostfix]
    internal static void Postfix(Building_Bed bed, Pawn taker, Pawn takee, bool __state, bool __runOriginal)
    {
        if (__state && __runOriginal && takee.Spawned && takee.CurrentBed() == bed)
            BestFriend.Witness(takee, taker, "Rescued");
    }
}

[HarmonyPatch(typeof(Pawn_TrainingTracker), nameof(Pawn_TrainingTracker.Train))]
[QingPatchOwner("Event")]
internal static class FriendTrainingPatch
{
    [HarmonyPrefix]
    internal static void Prefix(Pawn_TrainingTracker __instance, TrainableDef td, out bool __state) =>
        __state = td != TrainableDefOf.Tameness && !__instance.HasLearned(td);

    [HarmonyPostfix]
    internal static void Postfix(Pawn_TrainingTracker __instance, TrainableDef td, Pawn trainer, bool __state, bool __runOriginal)
    {
        if (__state && __runOriginal && __instance.HasLearned(td))
            BestFriend.Witness(__instance.pawn, trainer, "Trained");
    }
}
