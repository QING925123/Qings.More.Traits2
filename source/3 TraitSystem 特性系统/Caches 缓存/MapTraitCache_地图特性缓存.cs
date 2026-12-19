#nullable enable
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;

namespace QING_Traits;

/// <summary>
/// 同一地图的心情与连线共用短期候选集合。位置、距离、敌对关系仍在使用时判断。
/// 地图离开游戏后，弱键表不会保活地图和 Pawn。
/// </summary>
internal sealed class MapTraitCache
{
    private const int RefreshInterval = 60;
    private static readonly ConditionalWeakTable<Map, MapTraitCache> Maps = new();
    private static int rosterVersion;
    private int version;
    private int tick;
    private bool dirty = true;
    private readonly Dictionary<TraitDef, HashSet<Pawn>> peers = [];
    private readonly HashSet<TraitDef> readyTraits = [];
    private readonly List<Pawn> nonAnimals = [];
    private readonly List<Pawn> holders = [];
    private bool candidatesReady;
    private TraitDef? holderTrait;

    // DeSpawn 的后缀拿不到旧地图，因此名单变化用版本号通知各地图按需重建。
    internal static void RosterChanged() => rosterVersion++;

    internal static void Invalidate(Map? map)
    {
        if (map != null && Maps.TryGetValue(map, out var cache))
            cache.dirty = true;
    }

    private static MapTraitCache ForMap(Map map)
    {
        var cache = Maps.GetValue(map, static _ => new MapTraitCache());
        int now = GenTicks.TicksGame;
        if (cache.dirty || cache.version != rosterVersion || (uint)(now - cache.tick) >= RefreshInterval)
        {
            cache.dirty = false;
            cache.version = rosterVersion;
            cache.tick = now;
            cache.candidatesReady = false;
            cache.holderTrait = null;
            cache.nonAnimals.Clear();
            cache.holders.Clear();
            foreach (var group in cache.peers.Values)
                group.Clear();
            cache.readyTraits.Clear();
        }
        return cache;
    }

    internal static int CountPeers(Pawn observer, TraitDef trait, bool countSelf)
    {
        Map map = observer.Map;
        var cache = ForMap(map);
        if (!cache.peers.TryGetValue(trait, out var group))
            cache.peers.Add(trait, group = []);
        if (cache.readyTraits.Add(trait))
        {
            foreach (var pawn in map.mapPawns.FreeColonistsSpawned)
                if (pawn?.story?.traits?.HasTrait(trait) == true)
                    group.Add(pawn);
        }
        return group.Count - (!countSelf && group.Contains(observer) ? 1 : 0);
    }

    internal static IReadOnlyList<Pawn> NonAnimals(Map map)
    {
        var cache = ForMap(map);
        if (!cache.candidatesReady)
        {
            var spawned = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < spawned.Count; i++)
                if (!spawned[i].RaceProps.Animal)
                    cache.nonAnimals.Add(spawned[i]);
            cache.candidatesReady = true;
        }
        return cache.nonAnimals;
    }

    internal static List<Pawn> HumanlikeHolders(Map map, TraitDef trait)
    {
        var cache = ForMap(map);
        if (cache.holderTrait != trait)
        {
            cache.holders.Clear();
            var spawned = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < spawned.Count; i++)
            {
                Pawn pawn = spawned[i];
                if (!pawn.Dead && pawn.RaceProps.Humanlike && pawn.story?.traits?.HasTrait(trait) == true)
                    cache.holders.Add(pawn);
            }
            cache.holderTrait = trait;
        }
        return cache.holders;
    }
}
