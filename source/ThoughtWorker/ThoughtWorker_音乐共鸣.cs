using QING_Traits.Utilities;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 音乐共鸣ThoughtWorker基类 - 监听竖琴演奏
    /// 依赖皇权DLC（QING_YYGM特性），使用ModDetectionUtility进行DLC前置检测
    /// </summary>
    public class ThoughtWorker_ListeningToHarp : ThoughtWorker
    {
        // 缓存特性定义，避免每次Tick重复查找数据库
        private static TraitDef cachedYYGMTrait = null;
        private static bool hasCheckedTrait = false;

        /// <summary>
        /// 安全获取QING_YYGM特性定义（带DLC检测和缓存）
        /// </summary>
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

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 前置检查：角色有效性
            if (p == null || p.Map == null || p.story == null || p.story.traits == null)
            {
                return ThoughtState.Inactive;
            }

            // 获取Royalty专属特性Def（含DLC检测和缓存）
            TraitDef yygmTrait = GetYYGMTrait();
            if (yygmTrait == null || !p.story.traits.HasTrait(yygmTrait))
            {
                return ThoughtState.Inactive;
            }

            // 检查地图上是否有人在附近演奏乐器
            if (p.Map.mapPawns == null)
            {
                return ThoughtState.Inactive;
            }

            foreach (var current in p.Map.mapPawns.AllPawnsSpawned)
            {
                if (current == null || current.CurJob == null || current.CurJob.def != JobDefOf.Play_MusicalInstrument)
                {
                    continue;
                }

                if (current.Position.InHorDistOf(p.Position, 15f))
                {
                    return ThoughtState.ActiveDefault;
                }
            }

            return ThoughtState.Inactive;
        }
    }

    /// <summary>
    /// 音乐共鸣ThoughtWorker - 监听大键琴演奏
    /// 依赖皇权DLC（QING_YYGM特性）
    /// </summary>
    public class ThoughtWorker_ListeningToHarpsichord : ThoughtWorker
    {
        // 复用同一份缓存（三个ThoughtWorker共享同一个TraitDef）
        private static TraitDef cachedYYGMTrait = null;
        private static bool hasCheckedTrait = false;

        private static TraitDef GetYYGMTrait()
        {
            if (!hasCheckedTrait)
            {
                hasCheckedTrait = true;
                if (ModDetectionUtility.IsRoyaltyActive)
                {
                    cachedYYGMTrait = DefDatabase<TraitDef>.GetNamedSilentFail("QING_YYGM");
                }
            }
            return cachedYYGMTrait;
        }

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || p.Map == null || p.story == null || p.story.traits == null)
            {
                return ThoughtState.Inactive;
            }

            TraitDef yygmTrait = GetYYGMTrait();
            if (yygmTrait == null || !p.story.traits.HasTrait(yygmTrait))
            {
                return ThoughtState.Inactive;
            }

            if (p.Map.mapPawns == null)
            {
                return ThoughtState.Inactive;
            }

            foreach (var current in p.Map.mapPawns.AllPawnsSpawned)
            {
                if (current == null || current.CurJob == null || current.CurJob.def != JobDefOf.Play_MusicalInstrument)
                {
                    continue;
                }

                if (current.Position.InHorDistOf(p.Position, 15f))
                {
                    return ThoughtState.ActiveDefault;
                }
            }

            return ThoughtState.Inactive;
        }
    }

    /// <summary>
    /// 音乐共鸣ThoughtWorker - 监听钢琴演奏
    /// 依赖皇权DLC（QING_YYGM特性）
    /// </summary>
    public class ThoughtWorker_ListeningToPiano : ThoughtWorker
    {
        // 复用同一份缓存（三个ThoughtWorker共享同一个TraitDef）
        private static TraitDef cachedYYGMTrait = null;
        private static bool hasCheckedTrait = false;

        private static TraitDef GetYYGMTrait()
        {
            if (!hasCheckedTrait)
            {
                hasCheckedTrait = true;
                if (ModDetectionUtility.IsRoyaltyActive)
                {
                    cachedYYGMTrait = DefDatabase<TraitDef>.GetNamedSilentFail("QING_YYGM");
                }
            }
            return cachedYYGMTrait;
        }

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || p.Map == null || p.story == null || p.story.traits == null)
            {
                return ThoughtState.Inactive;
            }

            TraitDef yygmTrait = GetYYGMTrait();
            if (yygmTrait == null || !p.story.traits.HasTrait(yygmTrait))
            {
                return ThoughtState.Inactive;
            }

            if (p.Map.mapPawns == null)
            {
                return ThoughtState.Inactive;
            }

            foreach (var current in p.Map.mapPawns.AllPawnsSpawned)
            {
                if (current == null || current.CurJob == null || current.CurJob.def != JobDefOf.Play_MusicalInstrument)
                {
                    continue;
                }

                if (current.Position.InHorDistOf(p.Position, 15f))
                {
                    return ThoughtState.ActiveDefault;
                }
            }

            return ThoughtState.Inactive;
        }
    }
}
