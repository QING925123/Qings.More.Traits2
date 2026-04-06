using RimWorld;
using Verse;
using System.Collections.Generic;

namespace QING_Traits.CacheSystem
{
    /// <summary>
    /// 特性批量处理器 - 用于批量处理特性效果，减少每帧计算次数
    /// </summary>
    public static class TraitBatchProcessor
    {
        /// <summary>
        /// 每帧需要处理的Pawn列表
        /// </summary>
        private static List<Pawn> pawnsToProcess = new List<Pawn>();

        /// <summary>
        /// 注册Pawn进行批量处理
        /// 当Pawn需要处理特性效果时调用
        /// </summary>
        /// <param name="pawn">需要处理的Pawn</param>
        public static void RegisterPawn(Pawn pawn)
        {
            if (pawn == null || pawnsToProcess.Contains(pawn))
                return;

            pawnsToProcess.Add(pawn);
        }

        /// <summary>
        /// 每帧处理所有注册的Pawn
        /// 在游戏的每帧调用
        /// </summary>
        public static void ProcessBatch()
        {
            if (pawnsToProcess.Count == 0)
                return;

            // 处理所有注册的Pawn
            foreach (var pawn in pawnsToProcess)
            {
                if (pawn == null || pawn.Dead || !pawn.Spawned)
                    continue;

                // 批量处理特性效果
                ProcessPawnTraits(pawn);
            }

            // 清空列表，准备下一帧
            pawnsToProcess.Clear();
        }

        /// <summary>
        /// 处理单个Pawn的特性效果
        /// </summary>
        /// <param name="pawn">Pawn</param>
        private static void ProcessPawnTraits(Pawn pawn)
        {
            // 这里可以实现批量处理逻辑
            // 例如：一次性计算所有特性的效果，而不是每个特性单独计算
            // 可以使用特性缓存系统来优化计算

            // 示例：处理所有特性的Tick事件
            // 实际实现需要根据具体的特性系统来调整
        }

        /// <summary>
        /// 清理所有注册的Pawn
        /// 用于游戏初始化或特殊情况
        /// </summary>
        public static void ClearAllRegisteredPawns()
        {
            pawnsToProcess.Clear();
        }
    }
}
