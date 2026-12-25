using System.Collections.Generic;
using Verse;
using QING_Traits.CacheSystem;

namespace QING_Traits
{
    /// <summary>
    /// 羁绊阶级全局状态追踪器
    /// 由羁绊Comp在阶级变化时自动维护，补丁通过此接口查询状态
    ///
    /// 【设计目的】
    /// 消除各个羁绊效果补丁中重复的殖民者扫描逻辑（遍历Find.Maps、检查HediffSet等样板代码）
    /// 补丁只需一行代码即可知道"某个羁绊的某阶级是否激活"
    ///
    /// 【使用示例】
    /// if (BondStageState.IsSeverityAtLeast("QING_NatureSpiritResonance", 1.0f))
    ///     __result *= 1.2f;
    /// </summary>
    internal static class BondStageState
    {
        #region ICacheManager 桥接实现

        /// <summary>
        /// ICacheManager 桥接（1.7 新增，S1/S3 修复）
        ///
        /// 【为什么要进缓存体系】
        /// activeBonds 是纯运行时状态，其键是 pawn.thingIDNumber，而 thingIDNumber 在新存档中
        /// 会被重用。此前它完全不在 CacheRegistry 管辖内，唯一的清理入口是
        /// GlobalBondScanCache.RegisterToScheduler() 里那句手工 ClearAll()；而那里有个 static
        /// 幂等标记，进程内第二次进游戏起就再也不会执行 —— 羁绊阶级会跨档串味。
        /// 登记进体系后，它与其它 GameState 缓存一样跟随 ClearAllCaches 清理：
        /// FinalizeInit / StartedNewGame / LoadedGame 三处都会覆盖到，且在设置面板可见。
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            /// <summary>
            /// ICacheManager 单例实例（必须在嵌套类自身，供 CacheRegistry 反射发现）
            /// </summary>
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "BondStageState";

            /// <summary>
            /// 真实条目数：所有 HediffDef 分组下的 Pawn 条目总和
            /// （不用 LINQ，避免在设置面板每帧取值时产生迭代器分配）
            /// </summary>
            public override int ItemCount
            {
                get
                {
                    int total = 0;
                    foreach (var pair in activeBonds)
                    {
                        var pawns = pair.Value;
                        if (pawns != null)
                            total += pawns.Count;
                    }
                    return total;
                }
            }

            /// <summary>
            /// 作用域：GameState —— 纯游戏内运行时状态，读档/开档必须清空
            /// </summary>
            public override CacheScope Scope => CacheScope.GameState;

            /// <summary>
            /// 清理优先级：115 —— 排在 QING_TraitCache(110) 之后、GlobalBondScanCache(120) 之前，
            /// 因为后者派生自本状态（先清源状态，再清派生结果）
            /// </summary>
            public override int ClearPriority => 115;

            /// <summary>
            /// 不统计命中率：本类是被动状态容器（羁绊 Comp 写入、补丁读取），
            /// 没有「命中/未命中」语义，强行打点只会制造假的 0% 命中率
            /// </summary>
            public override bool TracksStatistics => false;

            public override void Clear() => ClearAll();
        }

        #endregion

        /// <summary>
        /// 每个Pawn的羁绊状态快照
        /// </summary>
        private struct BondStateEntry
        {
            public int stageIndex;
            public float severity;
        }

        /// <summary>
        /// 数据结构：hediffDefName -> (pawn.thingIDNumber -> BondStateEntry)
        /// </summary>
        private static Dictionary<string, Dictionary<int, BondStateEntry>> activeBonds = new();

        /// <summary>
        /// 每个羁绊分组当前的最大阶级（增量维护，避免全局查询每次遍历所有条目）
        /// 与 activeBonds 中的分组同生命周期
        /// </summary>
        private static Dictionary<string, int> maxStageByDef = new();

        /// <summary>
        /// 每个羁绊分组当前的最大严重度（增量维护）
        /// </summary>
        private static Dictionary<string, float> maxSeverityByDef = new();

        /// <summary>
        /// 更新指定Pawn的羁绊状态快照（由羁绊Comp定期调用）
        /// </summary>
        public static void UpdateStage(Pawn pawn, string hediffDefName, int stageIndex, float severity)
        {
            if (pawn == null || string.IsNullOrEmpty(hediffDefName))
                return;

            if (!activeBonds.TryGetValue(hediffDefName, out var pawns))
            {
                pawns = new Dictionary<int, BondStateEntry>();
                activeBonds[hediffDefName] = pawns;
            }

            int pawnId = pawn.thingIDNumber;
            bool hadOld = pawns.TryGetValue(pawnId, out BondStateEntry old);
            pawns[pawnId] = new BondStateEntry
            {
                stageIndex = stageIndex,
                severity = severity
            };

            // 增量维护最大值：
            //   - 新值高于当前最大值 → 直接抬高；
            //   - 被更新的条目原本就是最大值持有者且新值降低 → 重算该组最大值（可能下降）。
            if (!maxStageByDef.TryGetValue(hediffDefName, out int maxStage) || stageIndex > maxStage)
            {
                maxStageByDef[hediffDefName] = stageIndex;
            }
            else if (hadOld && old.stageIndex >= maxStage && stageIndex < maxStage)
            {
                RecomputeMax(hediffDefName, pawns);
            }

            if (!maxSeverityByDef.TryGetValue(hediffDefName, out float maxSeverity) || severity > maxSeverity)
            {
                maxSeverityByDef[hediffDefName] = severity;
            }
            else if (hadOld && old.severity >= maxSeverity && severity < maxSeverity)
            {
                // RecomputeMax 会同时重算阶级与严重度，上面若已重算过只需保持正确
                RecomputeMax(hediffDefName, pawns);
            }
        }

        /// <summary>
        /// 移除指定Pawn的羁绊状态（Hediff移除或Pawn死亡时调用）
        /// </summary>
        public static void RemovePawn(Pawn pawn, string hediffDefName)
        {
            if (pawn == null || string.IsNullOrEmpty(hediffDefName))
                return;

            if (activeBonds.TryGetValue(hediffDefName, out var pawns))
            {
                int pawnId = pawn.thingIDNumber;
                bool hadOld = pawns.TryGetValue(pawnId, out BondStateEntry old);
                pawns.Remove(pawnId);

                if (pawns.Count == 0)
                {
                    activeBonds.Remove(hediffDefName);
                    maxStageByDef.Remove(hediffDefName);
                    maxSeverityByDef.Remove(hediffDefName);
                }
                else if (hadOld
                    && maxStageByDef.TryGetValue(hediffDefName, out int maxStage)
                    && maxSeverityByDef.TryGetValue(hediffDefName, out float maxSeverity)
                    && (old.stageIndex >= maxStage || old.severity >= maxSeverity))
                {
                    // 移除的是最大值持有者：重算该组最大值
                    RecomputeMax(hediffDefName, pawns);
                }
            }
        }

        /// <summary>
        /// 重算某个羁绊分组的最大值（仅在最大值持有者被更新/移除时调用，低频）
        /// </summary>
        private static void RecomputeMax(string hediffDefName, Dictionary<int, BondStateEntry> pawns)
        {
            int maxStage = int.MinValue;
            float maxSeverity = float.MinValue;
            foreach (var pair in pawns)
            {
                BondStateEntry entry = pair.Value;
                if (entry.stageIndex > maxStage) maxStage = entry.stageIndex;
                if (entry.severity > maxSeverity) maxSeverity = entry.severity;
            }
            maxStageByDef[hediffDefName] = maxStage;
            maxSeverityByDef[hediffDefName] = maxSeverity;
        }

        /// <summary>
        /// 检查是否有任何殖民者的指定羁绊达到指定阶级（含）以上
        /// （O(1)：直接读取增量维护的最大阶级）
        /// </summary>
        public static bool IsStageActive(string hediffDefName, int minStageIndex)
        {
            if (!activeBonds.TryGetValue(hediffDefName, out _))
                return false;
            return maxStageByDef.TryGetValue(hediffDefName, out int maxStage) && maxStage >= minStageIndex;
        }

        /// <summary>
        /// 检查是否有任何殖民者的指定羁绊达到指定严重度（含）以上
        /// （O(1)：直接读取增量维护的最大严重度）
        /// </summary>
        public static bool IsSeverityAtLeast(string hediffDefName, float minSeverity)
        {
            if (!activeBonds.TryGetValue(hediffDefName, out _))
                return false;
            // 添加浮点容差避免精度问题
            return maxSeverityByDef.TryGetValue(hediffDefName, out float maxSeverity)
                && maxSeverity >= minSeverity - 0.001f;
        }

        /// <summary>
        /// 检查指定Pawn的特定羁绊是否达到指定阶级（含）以上
        /// </summary>
        public static bool IsStageActiveOnPawn(Pawn pawn, string hediffDefName, int minStageIndex)
        {
            if (pawn == null || !activeBonds.TryGetValue(hediffDefName, out var pawns))
                return false;
            return pawns.TryGetValue(pawn.thingIDNumber, out var entry) && entry.stageIndex >= minStageIndex;
        }

        /// <summary>
        /// 检查指定Pawn的特定羁绊是否达到指定严重度（含）以上
        /// </summary>
        public static bool IsSeverityAtLeastOnPawn(Pawn pawn, string hediffDefName, float minSeverity)
        {
            if (pawn == null || !activeBonds.TryGetValue(hediffDefName, out var pawns))
                return false;
            return pawns.TryGetValue(pawn.thingIDNumber, out var entry) && entry.severity >= minSeverity - 0.001f;
        }

        /// <summary>
        /// 获取指定羁绊当前处于激活状态的Pawn数量
        /// </summary>
        public static int GetActivePawnCount(string hediffDefName)
        {
            return activeBonds.TryGetValue(hediffDefName, out var pawns) ? pawns.Count : 0;
        }

        /// <summary>
        /// 清空所有状态（游戏重置时调用）
        ///
        /// 【1.7 修复 S1】本方法现在由 CacheRegistry 统一驱动
        /// （CacheManagerImpl，CacheScope.GameState，ClearPriority 115），
        /// 随 ClearAllCaches 在 FinalizeInit / StartedNewGame / LoadedGame 三处执行。
        /// 历史实现只被 GlobalBondScanCache.RegisterToScheduler() 间接调用，
        /// 而那里有个 static 幂等标记，导致进程内第二次进游戏起再也不会被调用。
        /// </summary>
        public static void ClearAll()
        {
            activeBonds.Clear();
            maxStageByDef.Clear();
            maxSeverityByDef.Clear();
        }
    }
}
