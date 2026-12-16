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

        private static Map cachedMap;
        private static int cachedTick = -99999;
        private static readonly List<IntVec3> playingPositions = new();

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

        private static void RefreshPlayingPositions(Map map, int now)
        {
            cachedMap = map;
            cachedTick = now;
            playingPositions.Clear();

            var mapPawns = map.mapPawns;
            if (mapPawns == null)
                return;

            var allPawns = mapPawns.AllPawnsSpawned;
            for (int i = 0; i < allPawns.Count; i++)
            {
                Pawn current = allPawns[i];
                if (current == null || current.CurJob == null || current.CurJob.def != JobDefOf.Play_MusicalInstrument)
                    continue;

                playingPositions.Add(current.Position);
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
            if (cachedMap != map || now < cachedTick || now - cachedTick >= CacheIntervalTicks)
                RefreshPlayingPositions(map, now);

            IntVec3 pos = p.Position;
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
