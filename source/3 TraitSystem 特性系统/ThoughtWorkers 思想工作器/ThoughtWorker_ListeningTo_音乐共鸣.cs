using System.Collections.Generic;
using QING_Traits.Utilities;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 音乐共鸣公共逻辑：QING_YYGM 特性检测 + 地图级演奏者位置缓存（60t 节流）
    /// 三个 ThoughtWorker（竖琴/大键琴/钢琴）原本逐行复制同一段逻辑，现统一走这里
    /// </summary>
    internal static class ListeningToMusicHelper
    {
        private const int CacheIntervalTicks = 60;
        private const float ListenRadius = 15f;

        private static TraitDef cachedYYGMTrait;
        private static bool hasCheckedTrait;

        // 缓存以地图为键：旧实现只存单个前地图，多人/多殖民地来回查询会互相踢缓存。
        // 用 ConditionalWeakTable 避免静态引用旧地图；每个地图独立 60t 快照。
        private sealed class MapPlayingCache
        {
            internal int Tick = -1;
            internal readonly List<IntVec3> PlayingPositions = [];
        }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Map, MapPlayingCache> caches = new();

        private static TraitDef GetYYGMTrait()
        {
            if (!hasCheckedTrait)
            {
                hasCheckedTrait = true;
                // 皇权DLC未加载时，特性Def不存在，返回null
                if (ModDetectionUtility.IsRoyaltyActive)
                {
                    cachedYYGMTrait = DefDatabase<TraitDef>.GetNamedSilentFail("QING_YYGM");
                }
            }
            return cachedYYGMTrait;
        }

        private static void RefreshPlayingPositions(Map map, MapPlayingCache cache, int now)
        {
            using var sample = PerfMonitor.Measure(PerfModule.Music);
            cache.Tick = now;
            cache.PlayingPositions.Clear();
            PerfMonitor.Add(PerfCounter.MusicRebuilds);

            var mapPawns = map.mapPawns;
            if (mapPawns == null)
                return;

            var allPawns = mapPawns.AllPawnsSpawned;
            for (int i = 0; i < allPawns.Count; i++)
            {
                Pawn current = allPawns[i];
                if (current == null || current.CurJob == null || current.CurJob.def != JobDefOf.Play_MusicalInstrument)
                    continue;

                cache.PlayingPositions.Add(current.Position);
            }
        }

        public static ThoughtState Check(Pawn p)
        {
            if (p == null || p.Map == null || p.story == null || p.story.traits == null)
                return ThoughtState.Inactive;

            TraitDef yygmTrait = GetYYGMTrait();
            if (yygmTrait == null || !p.story.traits.HasTrait(yygmTrait))
                return ThoughtState.Inactive;

            Map map = p.Map;
            if (map.mapPawns == null)
                return ThoughtState.Inactive;

            int now = GenTicks.TicksGame;
            var cache = caches.GetValue(map, static _ => new MapPlayingCache());
            if (cache.Tick < 0 || now < cache.Tick || now - cache.Tick >= CacheIntervalTicks)
                RefreshPlayingPositions(map, cache, now);
            else
                PerfMonitor.Add(PerfCounter.MusicHits);

            IntVec3 pos = p.Position;
            var playingPositions = cache.PlayingPositions;
            for (int i = 0; i < playingPositions.Count; i++)
            {
                if (playingPositions[i].InHorDistOf(pos, ListenRadius))
                    return ThoughtState.ActiveDefault;
            }

            return ThoughtState.Inactive;
        }
    }

    /// <summary>
    /// 音乐共鸣ThoughtWorker基类 - 监听竖琴演奏
    /// 依赖皇权DLC（QING_YYGM特性），使用ModDetectionUtility进行DLC前置检测
    /// </summary>
    public class ThoughtWorker_ListeningToHarp : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p) => ListeningToMusicHelper.Check(p);
    }

    /// <summary>
    /// 音乐共鸣ThoughtWorker - 监听大键琴演奏
    /// 依赖皇权DLC（QING_YYGM特性）
    /// </summary>
    public class ThoughtWorker_ListeningToHarpsichord : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p) => ListeningToMusicHelper.Check(p);
    }

    /// <summary>
    /// 音乐共鸣ThoughtWorker - 监听钢琴演奏
    /// 依赖皇权DLC（QING_YYGM特性）
    /// </summary>
    public class ThoughtWorker_ListeningToPiano : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p) => ListeningToMusicHelper.Check(p);
    }
}
