using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 任务狂心情处理器
    /// 完成任务时获得心情奖励，失败任务时获得心情惩罚
    /// </summary>
    public class ThoughtWorker_QuestAddict : ThoughtWorker
    {
        /// <summary>
        /// 检查是否激活心情
        /// </summary>
        protected override ThoughtState CurrentStateInternal(Pawn pawn)
        {
            // 检查角色是否具有冒险者特性
            if (!pawn.story.traits.HasTrait(QING_TraitsDefOf.QING_MXZ))
            {
                return ThoughtState.Inactive;
            }

            // 检查任务追踪器是否存在
            var tracker = GameComponent_QuestTracker.GetTracker();
            if (tracker == null)
            {
                return ThoughtState.Inactive;
            }

            // 检查是否有任务记录
            if (tracker.questRecords.Count == 0)
            {
                return ThoughtState.Inactive;
            }

            // 获取最近的任务记录
            var latestRecord = tracker.questRecords.LastOrDefault();
            if (latestRecord.ticksRemaining <= 0)
            {
                return ThoughtState.Inactive;
            }

            // 根据任务结果返回不同的心情状态
            if (latestRecord.outcome == QuestEndOutcome.Success)
            {
                // 任务成功：+12心情，持续2天
                return ThoughtState.ActiveAtStage(0);
            }
            else if (latestRecord.outcome == QuestEndOutcome.Fail)
            {
                // 任务失败：-18心情，持续1天
                return ThoughtState.ActiveAtStage(1);
            }

            return ThoughtState.Inactive;
        }

        /// <summary>
        /// 获取心情值修正
        /// </summary>
        public static float GetMoodOffset(Pawn pawn)
        {
            if (!pawn.story.traits.HasTrait(QING_TraitsDefOf.QING_MXZ))
            {
                return 0f;
            }

            var tracker = GameComponent_QuestTracker.GetTracker();
            if (tracker == null || tracker.questRecords.Count == 0)
            {
                return 0f;
            }

            var latestRecord = tracker.questRecords.LastOrDefault();
            if (latestRecord.ticksRemaining <= 0)
            {
                return 0f;
            }

            // 根据任务结果返回不同的心情修正
            if (latestRecord.outcome == QuestEndOutcome.Success)
            {
                return 12f; // 任务成功：+12心情
            }
            else if (latestRecord.outcome == QuestEndOutcome.Fail)
            {
                return -18f; // 任务失败：-18心情
            }

            return 0f;
        }
    }
}
