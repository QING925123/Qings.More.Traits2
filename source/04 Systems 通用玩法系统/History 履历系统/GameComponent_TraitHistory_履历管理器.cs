using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.History;

/// <summary>单个游戏拥有全部履历。只在入图、招募、关系变化及读档时维护，不注册定时扫描。</summary>
internal sealed class GameComponent_TraitHistory : GameComponent
{
    public GameComponent_TraitHistory(Game game) { }
    private Dictionary<int, PawnTraitHistory> people = new();
    internal readonly QuestHistoryIndex Quests = new();
    internal static GameComponent_TraitHistory Instance => Current.Game?.GetComponent<GameComponent_TraitHistory>();

    public override void ExposeData()
    {
        Scribe_Collections.Look(ref people, "qingPersonalHistories", LookMode.Value, LookMode.Deep);
        people ??= new();
    }

    public override void LoadedGame() => Seed();
    public override void StartedNewGame() => Seed();

    private void Seed()
    {
        Quests.Invalidate();
        // 旧档只能补当前已知的地点与存活关系。重复加载只合并集合，不派发事件。
        foreach (var p in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists_NoLodgers)
        {
            if (p.Spawned && FindPerson(p)?.All.Maps.Contains(p.Map.uniqueID) != true) Visit(p, p.Map);
            SeedBonds(p);
        }
    }

    internal static bool Eligible(Pawn p) => p != null && !p.Discarded && !p.Dead &&
        p.Faction == Faction.OfPlayer && p.IsFreeColonist && !p.IsQuestLodger();

    internal PawnTraitHistory FindPerson(Pawn p) => people.GetValueOrDefault(p.thingIDNumber);

    private PawnTraitHistory Ensure(Pawn p)
    {
        if (!people.TryGetValue(p.thingIDNumber, out var row) || row == null)
            people[p.thingIDNumber] = row = new PawnTraitHistory();
        return row;
    }

    internal void Forget(int id)
    {
        people.Remove(id);
        Quests.ForgetAccepter(id);
    }

    internal void Visit(Pawn p, Map map)
    {
        if (!Eligible(p) || map == null || map.uniqueID < 0) return;
        var row = Ensure(p);
        row.All.Visit(map);
        if (!map.IsPlayerHome) (row.Away ??= new Footprints()).Visit(map);
    }

    internal void SeedBonds(Pawn p)
    {
        if (!Eligible(p) || p.relations?.DirectRelations is not { } relations) return;
        foreach (var r in relations)
            if (r.def == PawnRelationDefOf.Bond && r.otherPawn is { Dead: false } animal && animal.RaceProps.Animal)
                Ensure(p).Remember(animal);
    }

    internal void Bond(Pawn owner, Pawn animal, bool lost = false, bool died = false)
    {
        if (!Eligible(owner) || !animal.RaceProps.Animal) return;
        var history = Ensure(owner);
        var record = history.Remember(animal);
        if (lost || died)
        {
            history.BondVersion++;
            record.Lost = true;
        }
        if (died) record.Deaths++;
    }

    // 原版可能在 Kill 内删除 Bond。仅为确有殖民者伙伴的动物临时保存主人列表。
    internal static List<Pawn> CaptureOwners(Pawn animal)
    {
        if (animal == null || animal.Dead || !animal.RaceProps.Animal ||
            animal.relations?.DirectRelations is not { } relations) return null;
        List<Pawn> owners = null;
        foreach (var r in relations)
            if (r.def == PawnRelationDefOf.Bond && Eligible(r.otherPawn)) (owners ??= []).Add(r.otherPawn);
        return owners;
    }
}
