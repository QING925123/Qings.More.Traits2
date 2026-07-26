using RimWorld;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Verse;
using QING_Traits.CacheSystem;
using QING_Traits.PatchSystem.EventSystem;

namespace QING_Traits
{
    /// <summary>
    /// 特性管理工具 - 负责管理特性的添加、移除和状态更新（新框架）
    /// </summary>
    public static class Qing_TraitManager
    {
        #region ICacheManager 桥接实现

        /// <summary>
        /// ICacheManager 接口实现的嵌套类
        /// 桥接静态缓存类与统一缓存管理接口
        /// </summary>
        private class CacheManagerImpl : ICacheManager
        {
            public static ICacheManager Instance { get; } = new CacheManagerImpl();

            public string CacheName => "Qing_TraitManager";

            public int ItemCount => qxfzCache.Count;

            public long HitCount => _hitCount;

            public long MissCount => _missCount;

            public double HitRate
            {
                get
                {
                    long total = _hitCount + _missCount;
                    return total == 0 ? 0 : (double)_hitCount / total;
                }
            }

            public void Initialize()
            {
                // 懒加载，首次使用时自动初始化
            }

            public void Clear()
            {
                qxfzCache.Clear();
                // abilityRefCounts 是 ConditionalWeakTable，由 GC 自动管理
                // 存档加载时 Pawn 对象会被重新创建，旧引用自动失效/回收
            }

            public void Refresh()
            {
                Clear();
            }

            public void ResetStatistics()
            {
                _hitCount = 0;
                _missCount = 0;
            }
        }

        #endregion

        #region 统计字段

        /// <summary>
        /// 缓存命中次数
        /// </summary>
        private static long _hitCount = 0;

        /// <summary>
        /// 缓存未命中次数
        /// </summary>
        private static long _missCount = 0;

        #endregion

        // 技能引用计数管理（V2.0优化：使用ConditionalWeakTable实现自动内存管理）
        private static readonly ConditionalWeakTable<Pawn, Dictionary<AbilityDef, int>> abilityRefCounts = new();

        // 情绪辐振缓存：Map -> (阶段, 情绪辐振者名称, 最后更新帧数)
        private static readonly Dictionary<Map, (int stage, string pawnName, int lastUpdateTick)> qxfzCache = [];

        /// <summary>
        /// 当角色死亡时的处理逻辑
        /// </summary>
        public static void OnPawnDeath(Pawn pawn)
        {
            if (pawn == null) return;

            // 处理新框架的健康状态清理
            var manager = GameComponent_HediffExtension.GetManager();
            if (manager == null) return;

            if (GameComponent_HediffExtension.TryGetInstancesForPawn(pawn, out var instances))
            {
                foreach (var inst in instances)
                {
                    inst.OnPawnDeath();
                }
            }
        }

        /// <summary>
        /// 当角色复活时的处理逻辑
        /// </summary>
        public static void OnPawnResurrected(Pawn pawn)
        {
            if (pawn == null) return;

            // 重新应用特性效果 - 通过事件系统触发
            if (pawn.story?.traits?.allTraits != null)
            {
                foreach (var trait in pawn.story.traits.allTraits)
                {
                    Qing_EventManager.Instance?.TriggerEvent(new TraitAddedEvent(pawn, trait));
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

            var counts = abilityRefCounts.GetOrCreateValue(pawn);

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
                _hitCount++;
                return cached.stage;
            }

            _missCount++;
            // 重新计算
            var (stage, pawnName) = CalculateQXFZStage(map);

            // 更新缓存
            qxfzCache[map] = (stage, pawnName, currentTick);

            return stage;
        }

        /// <summary>
        /// 计算情绪辐振阶段（取所有情绪辐振者中最低的心情阶段）
        ///
        /// ✅ V2.0性能优化：使用foreach替代LINQ，零临时List分配
        /// 原问题：Where + Any + ToList 组合产生2次枚举 + 1个临时List<Pawn>分配
        /// 解决：单次遍历 + GetTrait(O(1))替代Any(O(n))
        /// 预期收益：在20+殖民者场景下减少约30%计算时间
        /// </summary>
        private static (int stage, string pawnName) CalculateQXFZStage(Map map)
        {
            // ✅ V2.0：预缓存TraitDef引用（避免每次循环都调用TraitDef.Named）
            static TraitDef QXFZDef()
            {
                return TraitDef.Named("QING_QXFZ");
            }

            int maxStage = -1;
            string worstPawnName = "";
            var qxfzDef = QXFZDef();

            // ✅ V2.0：直接遍历，不创建中间集合
            foreach (var pawn in map.mapPawns.FreeColonistsSpawned)
            {
                // 快速检查特性是否存在（避免访问allTraits集合）
                if (pawn.story?.traits == null) continue;

                // ✅ V2.0：使用GetTrait快速查找（O(1) vs Any的O(n)）
                var trait = pawn.story.traits.GetTrait(qxfzDef);
                if (trait == null) continue;

                // 计算阶段值
                int stage = CalculatePawnQXFZStage(pawn);

                // 取最大值（最严重的阶段）
                if (stage > maxStage)
                {
                    maxStage = stage;
                    worstPawnName = pawn.LabelShort;
                }
            }

            if (maxStage == -1) return (-1, "");
            return (maxStage, worstPawnName);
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
            var (stage, pawnName) = CalculateQXFZStage(map);

            // 更新缓存
            qxfzCache[map] = (stage, pawnName, currentTick);

            return pawnName;
        }

        #endregion
    }
}