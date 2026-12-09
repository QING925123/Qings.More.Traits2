#nullable enable
using RimWorld;
using Verse;
using System;
using System.Collections.Generic;
using Verse.AI;



namespace QING_Traits
{
    /// <summary>
    /// 兼容性类 - 用于保持向后兼容
    /// 提供与原来Qing_PatchManager相同的接口
    /// </summary>
    internal static class Qing_PatchManager
    {
        /// <summary>
        /// 事件系统 - 保持与原来接口的兼容性
        /// </summary>
        public static class Qing_EventSystem
        {
            /// <summary>
            /// 心情偏移计算事件
            /// 当Pawn的心情偏移被计算时触发
            /// 返回值：如果返回非null，则使用返回的值作为新的心情偏移
            /// </summary>
            public static event Func<Pawn, Thought, float, float?>? OnMoodOffsetCalculated
            {
                add
                {
                    QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.OnMoodOffsetCalculated += value;
                }
                remove
                {
                    QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.OnMoodOffsetCalculated -= value;
                }
            }

            /// <summary>
            /// 任务结束事件
            /// </summary>
            public static event Action<Quest, QuestEndOutcome>? OnQuestEnd
            {
                add
                {
                    QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.OnQuestEnd += value;
                }
                remove
                {
                    QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.OnQuestEnd -= value;
                }
            }

            /// <summary>
            /// 事件执行事件
            /// </summary>
            public static event Action<IncidentWorker, IncidentParms, bool>? OnIncidentExecuted
            {
                add
                {
                    QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.OnIncidentExecuted += value;
                }
                remove
                {
                    QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.OnIncidentExecuted -= value;
                }
            }

            /// <summary>
            /// 思想工作者计算事件
            /// </summary>
            public static event Func<ThoughtWorker, Pawn, RimWorld.ThoughtState?>? OnThoughtWorkerCalculate
            {
                add
                {
                    QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.OnThoughtWorkerCalculate += value;
                }
                remove
                {
                    QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.OnThoughtWorkerCalculate -= value;
                }
            }

            /// <summary>
            /// 技能遗忘速度计算事件
            /// </summary>
            public static event Func<SkillRecord, float, float?>? OnSkillForgetRateCalculated
            {
                add
                {
                    QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.OnSkillForgetRateCalculated += value;
                }
                remove
                {
                    QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.OnSkillForgetRateCalculated -= value;
                }
            }

            /// <summary>
            /// 技能描述构建事件
            /// </summary>
            public static event Func<SkillRecord, string, string?>? OnSkillDescriptionBuilding
            {
                add
                {
                    QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.OnSkillDescriptionBuilding += value;
                }
                remove
                {
                    QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.OnSkillDescriptionBuilding -= value;
                }
            }

            /// <summary>
            /// 健康状态添加事件
            /// </summary>
            public static event Func<Pawn, Hediff, BodyPartRecord, DamageInfo?, bool?>? OnHediffAdding
            {
                add
                {
                    QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.OnHediffAdding += value;
                }
                remove
                {
                    QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.OnHediffAdding -= value;
                }
            }

            /// <summary>
            /// 触发心情偏移计算事件
            /// </summary>
            public static float? TriggerMoodOffsetCalculated(Pawn pawn, Thought thought, float moodOffset)
            {
                return QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.TriggerMoodOffsetCalculated(pawn, thought, moodOffset);
            }

            /// <summary>
            /// 触发思想工作者计算事件
            /// </summary>
            public static RimWorld.ThoughtState? TriggerThoughtWorkerCalculate(ThoughtWorker worker, Pawn pawn)
            {
                return QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.TriggerThoughtWorkerCalculate(worker, pawn);
            }

            /// <summary>
            /// 触发事件执行事件
            /// </summary>
            public static void TriggerIncidentExecuted(IncidentWorker worker, IncidentParms parms, bool success)
            {
                QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.TriggerIncidentExecuted(worker, parms, success);
            }

            /// <summary>
            /// 触发技能遗忘速度计算事件
            /// </summary>
            public static float? TriggerSkillForgetRateCalculated(SkillRecord skill, float forgetRate)
            {
                return QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.TriggerSkillForgetRateCalculated(skill, forgetRate);
            }

            /// <summary>
            /// 触发技能描述构建事件
            /// </summary>
            public static string? TriggerSkillDescriptionBuilding(SkillRecord skill, string description)
            {
                return QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.TriggerSkillDescriptionBuilding(skill, description);
            }

            /// <summary>
            /// 触发健康状态添加事件
            /// </summary>
            public static bool? TriggerHediffAdding(Pawn pawn, Hediff hediff, BodyPartRecord part, DamageInfo? dinfo)
            {
                return QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.TriggerHediffAdding(pawn, hediff, part, dinfo);
            }

            /// <summary>
            /// 触发任务结束事件
            /// </summary>
            public static void TriggerQuestEnd(Quest quest, QuestEndOutcome outcome)
            {
                QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.TriggerQuestEnd(quest, outcome);
            }
        }

        /// <summary>
        /// 特性程度数据标签补丁
        /// </summary>
        public static class TraitDegreeData_LabelCap_Patch
        {
            /// <summary>
            /// 后缀补丁
            /// </summary>
            public static void Postfix()
            {
                // 空实现，保持兼容性
            }

            /// <summary>
            /// 清除颜色缓存
            /// </summary>
            public static void ClearColorCache()
            {
                // 调用新系统的清除所有颜色缓存方法
                QING_Traits.PatchSystem.UI.PatchManager_UI_界面管理.ClearAllColorCaches();
            }
        }

        /// <summary>
        /// 清除所有颜色缓存
        /// </summary>
        public static void ClearAllColorCaches()
        {
            QING_Traits.PatchSystem.UI.PatchManager_UI_界面管理.ClearAllColorCaches();
        }

        /// <summary>
        /// 重新应用颜色补丁
        /// </summary>
        public static void ReapplyColorPatches()
        {
            // 调用新系统的重新应用颜色补丁方法
            QING_Traits.PatchSystem.UI.PatchManager_UI_界面管理.ReapplyColorPatches();
        }
    }
}