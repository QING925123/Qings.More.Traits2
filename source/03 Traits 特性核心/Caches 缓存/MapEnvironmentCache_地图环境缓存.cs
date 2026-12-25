#nullable enable
using System;
using System.Runtime.CompilerServices;
using Verse;

namespace QING_Traits.ConditionCheckers;

// 仅缓存地图级阈值。附近检测每次按当前位置查询。地图卸载后不保留引用。
internal static class MapEnvironmentCache
{
    private const int SeaLifetime = 2500, MountainLifetime = 600;
    private sealed class Entry
    {
        internal Snapshot Sea, Mountain;
    }

    // 达标时记录已知下限，未达标时记录精确总数。更高阈值不能复用较低阈值的肯定结果。
    private struct Snapshot
    {
        internal int Tick, Count;
        internal bool Valid, Complete;
    }

    private static readonly ConditionalWeakTable<Map, Entry> entries = new();

    internal static bool Check(Map map, bool sea, int required, Func<Map, int, int> scan)
    {
        var entry = entries.GetValue(map, static _ => new Entry());
        ref Snapshot state = ref (sea ? ref entry.Sea : ref entry.Mountain);
        int now = GenTicks.TicksGame;
        required = Math.Max(1, required);
        if (state.Valid && now >= state.Tick && now - state.Tick < (sea ? SeaLifetime : MountainLifetime) &&
            (state.Complete || state.Count >= required))
        {
            PerfMonitor.Add(sea ? PerfCounter.SeaHits : PerfCounter.MountainHits);
            return state.Count >= required;
        }

        PerfMonitor.Add(sea ? PerfCounter.SeaScans : PerfCounter.MountainScans);
        int count = scan(map, required);
        state = new Snapshot { Valid = true, Tick = now, Count = count, Complete = count < required };
        return count >= required;
    }
}
