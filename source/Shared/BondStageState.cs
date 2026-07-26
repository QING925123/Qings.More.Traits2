using System.Collections.Generic;
using System.Linq;
using Verse;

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
    public static class BondStageState
    {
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

            pawns[pawn.thingIDNumber] = new BondStateEntry
            {
                stageIndex = stageIndex,
                severity = severity
            };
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
                pawns.Remove(pawn.thingIDNumber);
                if (pawns.Count == 0)
                    activeBonds.Remove(hediffDefName);
            }
        }

        /// <summary>
        /// 检查是否有任何殖民者的指定羁绊达到指定阶级（含）以上
        /// </summary>
        public static bool IsStageActive(string hediffDefName, int minStageIndex)
        {
            if (!activeBonds.TryGetValue(hediffDefName, out var pawns))
                return false;
            return pawns.Values.Any(entry => entry.stageIndex >= minStageIndex);
        }

        /// <summary>
        /// 检查是否有任何殖民者的指定羁绊达到指定严重度（含）以上
        /// </summary>
        public static bool IsSeverityAtLeast(string hediffDefName, float minSeverity)
        {
            if (!activeBonds.TryGetValue(hediffDefName, out var pawns))
                return false;
            // 添加浮点容差避免精度问题
            return pawns.Values.Any(entry => entry.severity >= minSeverity - 0.001f);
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
        /// </summary>
        public static void ClearAll()
        {
            activeBonds.Clear();
        }
    }
}
