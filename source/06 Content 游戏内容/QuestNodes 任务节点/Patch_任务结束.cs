using System;
using RimWorld;
using Verse;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 任务结束补丁
    /// 拦截任务结束事件，通知任务追踪器记录任务结果
    /// 用于支持冒险家类特性的任务心情系统
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class Patch_QuestEnd
    {
        /// <summary>
        /// 静态构造函数 - 注册补丁
        /// </summary>
        static Patch_QuestEnd()
        {
            // 通过补丁管理中心的事件系统注册
            Qing_PatchManager.Qing_EventSystem.OnQuestEnd += OnQuestEnd;
        }

        /// <summary>
        /// 任务结束事件处理
        /// </summary>
        /// <param name="quest">结束的任务</param>
        /// <param name="outcome">任务结果</param>
        private static void OnQuestEnd(Quest quest, QuestEndOutcome outcome)
        {
            try
            {
                if (quest == null) return;

                // 记录任务结果
                string questName = string.IsNullOrWhiteSpace(quest.name)
                    ? "QING_Adventurer_Unknown".Translate().ToString() : quest.name;
                GameComponent_QuestTracker.GetTracker()?.RecordQuest(outcome, questName);

                if (Qing_Mod.Settings?.ShowDebugLog == true)
                {
                    LogUtil.Message($"[Patch_QuestEnd] 任务结束: {questName}, 结果: {outcome}");
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"Patch_QuestEnd 错误: {ex}");
            }
        }
    }
}
