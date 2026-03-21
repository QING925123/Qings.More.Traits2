using RimWorld;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性管理工具 - 负责管理特性的添加、移除和状态更新（新框架）
    /// </summary>
    public static class Qing_TraitManager
    {
        // 技能引用计数管理
        private static Dictionary<Pawn, Dictionary<AbilityDef, int>> abilityRefCounts = new Dictionary<Pawn, Dictionary<AbilityDef, int>>();

        // 情绪辐振缓存：Map -> (阶段, 情绪辐振者名称, 最后更新帧数)
        private static Dictionary<Map, (int stage, string pawnName, int lastUpdateTick)> qxfzCache = new Dictionary<Map, (int, string, int)>();

        /// <summary>
        /// 当特性被添加时的处理逻辑
        /// </summary>
        public static void OnTraitAdded(Pawn pawn, Trait trait)
        {
            if (pawn == null) return;

            // 1. 处理基于特性的主动技能绑定
            TraitAbilityUtility.OnTraitAdded(pawn, trait);

            // 2. 处理基于特性的健康状态绑定（新框架）
            TraitHediffUtility.OnTraitAdded(pawn, trait);

            // 3. 处理基于特性的自定义消息
            Qing_MessagePatcher.OnTraitAdded(pawn, trait);
        }

        /// <summary>
        /// 当特性被移除时的处理逻辑
        /// </summary>
        public static void OnTraitRemoved(Pawn pawn, Trait trait)
        {
            if (pawn == null) return;

            // 1. 处理基于特性的主动技能解绑
            TraitAbilityUtility.OnTraitRemoved(pawn, trait);

            // 2. 处理基于特性的健康状态解绑（新框架）
            TraitHediffUtility.OnTraitRemoved(pawn, trait);

            // 3. 处理基于特性的自定义消息
            // 注意：Qing_MessagePatcher 没有 OnTraitRemoved 方法
        }

        /// <summary>
        /// 当角色死亡时的处理逻辑
        /// </summary>
        public static void OnPawnDeath(Pawn pawn, DamageInfo? dinfo)
        {
            if (pawn == null) return;

            // 处理新框架的健康状态清理
            var manager = GameComponent_HediffExtension.GetManager();
            if (manager == null) return;

            var instances = manager.RuntimeInstances.Where(ri => ri.pawn == pawn).ToList();
            foreach (var inst in instances)
            {
                inst.OnPawnDeath();
            }
        }

        /// <summary>
        /// 当角色复活时的处理逻辑
        /// </summary>
        public static void OnPawnResurrected(Pawn pawn)
        {
            if (pawn == null) return;

            // 重新应用特性效果
            if (pawn.story?.traits?.allTraits != null)
            {
                foreach (var trait in pawn.story.traits.allTraits)
                {
                    OnTraitAdded(pawn, trait);
                }
            }
        }

        #region 技能引用计数管理

        /// <summary>
        /// 增加技能引用计数
        /// </summary>
        public static void IncrementAbilityRefCount(Pawn pawn, AbilityDef ability)
        {
            if (pawn == null || ability == null) return;

            if (!abilityRefCounts.TryGetValue(pawn, out var counts))
            {
                counts = new Dictionary<AbilityDef, int>();
                abilityRefCounts[pawn] = counts;
            }

            if (counts.TryGetValue(ability, out int count))
            {
                counts[ability] = count + 1;
            }
            else
            {
                counts[ability] = 1;
            }
        }

        /// <summary>
        /// 减少技能引用计数
        /// </summary>
        public static int DecrementAbilityRefCount(Pawn pawn, AbilityDef ability)
        {
            if (pawn == null || ability == null) return 0;

            if (abilityRefCounts.TryGetValue(pawn, out var counts) && counts.TryGetValue(ability, out int count))
            {
                count--;
                if (count <= 0)
                {
                    counts.Remove(ability);
                    if (counts.Count == 0)
                    {
                        abilityRefCounts.Remove(pawn);
                    }
                    return 0;
                }
                counts[ability] = count;
                return count;
            }
            return 0;
        }

        /// <summary>
        /// 获取技能引用计数
        /// </summary>
        public static int GetAbilityRefCount(Pawn pawn, AbilityDef ability)
        {
            if (pawn == null || ability == null) return 0;

            if (abilityRefCounts.TryGetValue(pawn, out var counts) && counts.TryGetValue(ability, out int count))
            {
                return count;
            }
            return 0;
        }

        /// <summary>
        /// 重置技能引用计数
        /// </summary>
        public static void ResetAbilityRefCount(Pawn pawn, AbilityDef ability)
        {
            if (pawn == null || ability == null) return;

            if (abilityRefCounts.TryGetValue(pawn, out var counts))
            {
                counts.Remove(ability);
                if (counts.Count == 0)
                {
                    abilityRefCounts.Remove(pawn);
                }
            }
        }

        /// <summary>
        /// 清理角色的所有技能引用计数
        /// </summary>
        public static void ClearAbilityRefCounts(Pawn pawn)
        {
            if (pawn == null) return;

            abilityRefCounts.Remove(pawn);
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 检查角色是否独处
        /// </summary>
        public static bool IsPawnAlone(Pawn pawn)
        {
            if (pawn == null || pawn.Map == null) return false;

            // 检查同一区域内是否有其他殖民者
            var otherColonists = pawn.Map.mapPawns.FreeColonistsSpawned.Where(p => p != pawn && p.Position.DistanceTo(pawn.Position) <= 10).ToList();
            return otherColonists.Count == 0;
        }

        /// <summary>
        /// 获取情绪辐振阶段（带缓存，每1000帧更新一次）
        /// </summary>
        public static int GetQXFZStage(Map map)
        {
            if (map == null) return -1;

            int currentTick = Find.TickManager.TicksGame;
            const int updateInterval = 1000;

            // 检查缓存是否存在且未过期
            if (qxfzCache.TryGetValue(map, out var cached) && currentTick - cached.lastUpdateTick < updateInterval)
            {
                return cached.stage;
            }

            // 重新计算
            var result = CalculateQXFZStage(map);

            // 更新缓存
            qxfzCache[map] = (result.stage, result.pawnName, currentTick);

            return result.stage;
        }

        /// <summary>
        /// 计算情绪辐振阶段（取所有情绪辐振者中最低的心情阶段）
        /// </summary>
        private static (int stage, string pawnName) CalculateQXFZStage(Map map)
        {
            // 获取地图上拥有情绪辐振特性的角色
            var qxfzPawns = map.mapPawns.FreeColonistsSpawned.Where(p =>
                p.story?.traits?.allTraits != null &&
                p.story.traits.allTraits.Any(t => t.def.defName == "QING_QXFZ")
            ).ToList();

            if (qxfzPawns.Count == 0) return (-1, "");

            // 计算每个情绪辐振者的阶段，取最低的
            int minStage = int.MaxValue;
            string worstPawnName = "";

            foreach (var pawn in qxfzPawns)
            {
                int stage = CalculatePawnQXFZStage(pawn);
                if (stage < minStage)
                {
                    minStage = stage;
                    worstPawnName = pawn.LabelShort;
                }
            }

            return (minStage, worstPawnName);
        }

        /// <summary>
        /// 计算单个角色的情绪辐振阶段
        /// </summary>
        private static int CalculatePawnQXFZStage(Pawn pawn)
        {
            // 优先检查是否处于精神崩溃状态
            if (pawn.MentalStateDef != null)
                return 4;

            // 获取心情值（0.0-1.0）
            float moodLevel = pawn.needs?.mood?.CurLevelPercentage ?? 0.5f;

            // 根据心情值返回对应阶段
            // Stage 0: 心情 > 80% (温暖)
            if (moodLevel > 0.8f)
                return 0;
            // Stage 1: 50% < 心情 ≤ 80% (愉悦)
            else if (moodLevel > 0.5f)
                return 1;
            // Stage 2: 20% < 心情 ≤ 50% (沉闷)
            else if (moodLevel > 0.2f)
                return 2;
            // Stage 3: 心情 ≤ 20% (压抑)
            else
                return 3;
        }

        /// <summary>
        /// 获取情绪辐振角色名称（从缓存获取）
        /// </summary>
        public static string GetQXFZNamer(Map map)
        {
            if (map == null) return "someone";

            int currentTick = Find.TickManager.TicksGame;
            const int updateInterval = 1000;

            // 检查缓存是否存在且未过期
            if (qxfzCache.TryGetValue(map, out var cached) && currentTick - cached.lastUpdateTick < updateInterval)
            {
                return cached.pawnName;
            }

            // 重新计算
            var result = CalculateQXFZStage(map);

            // 更新缓存
            qxfzCache[map] = (result.stage, result.pawnName, currentTick);

            return result.pawnName;
        }

        #endregion
    }
}