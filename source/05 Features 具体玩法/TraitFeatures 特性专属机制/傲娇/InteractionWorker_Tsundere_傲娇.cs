using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits;

internal static class Tsundere
{
    internal static bool Active(Pawn pawn) =>
        pawn.IsFreeColonist && pawn.needs?.mood != null && QING_TraitCache.HasTrait(pawn, "QING_AJ");

    // 只比较本人眼中的原版评价。先跨地图选人，再判断能否见面。
    internal static Pawn Favorite(Pawn pawn)
    {
        Pawn best = null;
        int high = 0;
        foreach (Pawn other in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists)
        {
            if (other == pawn || !other.RaceProps.Humanlike || !RelationsUtility.PawnsKnowEachOther(pawn, other))
                continue;
            int score = pawn.relations.OpinionOf(other);
            if (score > high || (score == high && (best == null || other.thingIDNumber < best.thingIDNumber)))
            {
                high = score;
                best = other;
            }
        }
        return best;
    }

    internal static bool Observed(Pawn a, Pawn b)
    {
        foreach (Pawn p in a.Map.mapPawns.AllPawnsSpawned)
        {
            if (p == a || p == b || !p.RaceProps.Humanlike || !p.Awake() || !p.Position.InHorDistOf(a.Position, 8f))
                continue;
            if (p.health.capacities.CapableOf(PawnCapacityDefOf.Sight) &&
                GenSight.LineOfSight(p.Position, a.Position, a.Map))
                return true;
        }
        return false;
    }

    internal static ThoughtDef Thought(string key) => ThoughtDef.Named("QING_Tsundere_" + key);

    internal static void Remember(Pawn p, Pawn other, string key) =>
        p.needs.mood.thoughts.memories.TryGainMemory(Thought(key), other);

    internal static void Say(Pawn p, string key) =>
        MoteMaker.ThrowText(p.DrawPos, p.Map, ("QING_Tsundere_" + key).Translate().ToString(), 3.5f);
}

public class InteractionWorker_Tsundere : InteractionWorker
{
    public override float RandomSelectionWeight(Pawn initiator, Pawn recipient)
    {
        if (!Tsundere.Active(initiator) || recipient.needs?.mood == null || !recipient.IsFreeColonist ||
            initiator.CurJobDef?.defName == "QING_Tsundere_Visit")
            return 0f;
        var memories = initiator.needs.mood.thoughts.memories;
        if (memories.GetFirstMemoryOfDef(Tsundere.Thought("Pleased")) != null ||
            memories.GetFirstMemoryOfDef(Tsundere.Thought("Regret")) != null)
            return 0f;
        return Tsundere.Favorite(initiator) == recipient ? 1.5f : 0f;
    }

    public override void Interacted(Pawn initiator, Pawn recipient, List<RulePackDef> extraSentencePacks,
        out string letterText, out string letterLabel, out LetterDef letterDef, out LookTargets lookTargets)
    {
        base.Interacted(initiator, recipient, extraSentencePacks, out letterText, out letterLabel, out letterDef, out lookTargets);
        if (!Tsundere.Active(initiator) || Tsundere.Favorite(initiator) != recipient || recipient.needs?.mood == null)
            return;
        bool seen = Tsundere.Observed(initiator, recipient);
        bool hurt = seen && recipient.relations.OpinionOf(initiator) < Pawn_RelationsTracker.FriendOpinionThreshold;
        Tsundere.Say(initiator, seen ? (Rand.Bool ? "Banter" : "Praise") : "Honest");
        Tsundere.Remember(initiator, recipient, hurt ? "Regret" : "Pleased");
        Tsundere.Remember(recipient, initiator, hurt ? "Misread" : "Understood");
    }
}

// 单独存储时间戳，心情记忆被清除也不会刷新探望次数。
public class GameComponent_Tsundere : GameComponent
{
    public GameComponent_Tsundere(Game game) { }
    private Dictionary<int, int> visits = new();
    private Dictionary<int, int> downed = new();
    internal static GameComponent_Tsundere Instance => Current.Game.GetComponent<GameComponent_Tsundere>();
    private static int Now => Find.TickManager.TicksGame;

    public override void ExposeData()
    {
        Scribe_Collections.Look(ref visits, "qingTsundereVisits", LookMode.Value, LookMode.Value);
        Scribe_Collections.Look(ref downed, "qingTsundereDowned", LookMode.Value, LookMode.Value);
        visits ??= new();
        downed ??= new();
    }

    internal static void Sample()
    {
        if (!QING_TraitCache.HasTraitInColony("QING_AJ"))
            return;
        var state = Instance;
        int now = Now;
        // 只采样倒地情况，不在定时器里计算全殖民地两两好感。
        foreach (Pawn p in PawnsFinder.AllMaps_FreeColonistsSpawned)
            if (p.Downed && !p.health.hediffSet.HasHediff(HediffDefOf.Anesthetic) && p.health.summaryHealth.SummaryHealthPercent < 0.8f)
                state.downed[p.thingIDNumber] = now;
        if (now % GenDate.TicksPerDay < 250)
        {
            Prune(state.downed, now);
            Prune(state.visits, now);
        }
    }

    private static void Prune(Dictionary<int, int> entries, int now)
    {
        foreach (var pair in entries)
            if (now - pair.Value > GenDate.TicksPerDay * 2)
                entries.Remove(pair.Key);
    }

    internal bool Ready(Pawn pawn) => !visits.TryGetValue(pawn.thingIDNumber, out int tick) ||
        Now - tick >= GenDate.TicksPerDay / 2;

    internal bool Recovered(Pawn pawn, Pawn other) =>
        !other.Downed && downed.TryGetValue(other.thingIDNumber, out int tick) &&
        Now - tick <= GenDate.TicksPerDay && (!visits.TryGetValue(pawn.thingIDNumber, out int last) || tick > last);

    internal void Visited(Pawn pawn) => visits[pawn.thingIDNumber] = Now;
}
