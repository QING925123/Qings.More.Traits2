using RimWorld;
using Verse;
using System.Collections.Generic;
using UnityEngine;

namespace QING_Traits
{
    /// <summary>
    /// 任务进度组件
    /// 根据完成的任务量自动提升健康状态严重度
    /// </summary>
    public class HediffComp_QuestProgress : HediffComp, ISelfManagedHediffComp
    {
        /// <summary>
        /// 组件属性
        /// </summary>
        public HediffCompProperties_QuestProgress Props => (HediffCompProperties_QuestProgress)props;

        /// <summary>
        /// 上次检查的游戏刻
        /// </summary>
        private int lastCheckTick = -1;

        /// <summary>
        /// 当前完成的任务数量
        /// </summary>
        private int completedQuestsCount = 0;

        /// <summary>
        /// 个人进度基线：该pawn获得本特性时，殖民地累计成功任务数的快照
        /// 个人进度 = 殖民地累计成功任务数 - 本基线
        /// -1 表示尚未初始化（新获得特性、或旧存档首次载入时懒初始化）
        /// </summary>
        private int baselineQuestCount = -1;

        /// <summary>
        /// 当前等级索引
        /// </summary>
        private int currentStageIndex = -1;

        /// <summary>
        /// 每个等级的消息是否已显示
        /// </summary>
        private List<bool> stageMessageShown = [];

        /// <summary>
        /// 组件标签 - 显示当前进度
        /// </summary>
        public override string CompLabelInBracketsExtra
        {
            get
            {
                float severityPercent = Mathf.RoundToInt(parent.Severity * 100);
                int totalQuests = Props.totalQuests;
                return $"「{completedQuestsCount}/{totalQuests} {severityPercent}%」";
            }
        }

        /// <summary>
        /// 组件描述
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                string tip = "";

                // 显示当前等级描述
                if (currentStageIndex >= 0 && currentStageIndex < Props.stages.Count)
                {
                    var stage = Props.stages[currentStageIndex];
                    string descText = GetStageDescription(stage);
                    if (!string.IsNullOrEmpty(descText))
                    {
                        tip += descText + "\n\n";
                    }
                }

                // 显示当前收集进度
                tip += "QING.QuestProgress.CurrentProgress".Translate(completedQuestsCount, Props.totalQuests);

                // 显示距离下个等级还需要多少任务
                if (currentStageIndex >= 0 && currentStageIndex < Props.stages.Count - 1)
                {
                    int nextStageIndex = currentStageIndex + 1;
                    int nextStageMinCount = GetStageMinQuests(nextStageIndex);
                    int needed = nextStageMinCount - completedQuestsCount;
                    if (needed > 0)
                    {
                        tip += "\n" + "QING.QuestProgress.NeededForNextStage".Translate(needed);
                    }
                }

                return tip;
            }
        }

        /// <summary>
        /// 获取等级描述文本
        /// </summary>
        private string GetStageDescription(QuestStageConfig stage)
        {
            // 优先使用自然语言
            if (!string.IsNullOrEmpty(stage.description))
            {
                return stage.description;
            }
            // 其次使用翻译键
            if (!string.IsNullOrEmpty(stage.descriptionKey))
            {
                return stage.descriptionKey.Translate();
            }
            return "";
        }

        /// <summary>
        /// 组件初始化时调用
        /// </summary>
        public override void CompPostMake()
        {
            base.CompPostMake();
            InitializeStageMessages();
        }

        /// <summary>
        /// 初始化等级消息状态
        /// </summary>
        private void InitializeStageMessages()
        {
            stageMessageShown.Clear();
            for (int i = 0; i < Props.stages.Count; i++)
            {
                stageMessageShown.Add(false);
            }
        }

        /// <summary>
        /// 每帧更新方法
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            // 定期检查
            int checkInterval = Props?.checkIntervalTicks ?? 5000;
            if (Find.TickManager.TicksGame - lastCheckTick > checkInterval || lastCheckTick == -1)
            {
                UpdateCompletedQuests();
                UpdateHediffSeverity();
                CheckStageChanges();
                lastCheckTick = Find.TickManager.TicksGame;
            }
        }

        /// <summary>
        /// 更新已完成的任务数量
        /// </summary>
        private void UpdateCompletedQuests()
        {
            // 获取「殖民地累计成功任务数」，它只增不减，作为个人进度的全局时间轴
            var tracker = GameComponent_QuestTracker.GetTracker();
            int globalSuccessCount = tracker?.TotalSuccessCount ?? 0;

            // 懒初始化进度基线（整个生命周期只执行一次）
            //  · 新获得特性的pawn：completedQuestsCount 为默认值 0
            //    → 基线 = 当前全局值 → 个人进度从 0 开始（不再继承殖民地历史战功）
            //  · 旧存档载入：completedQuestsCount 是存档中记录的旧进度
            //    → 基线 = 全局值 - 旧进度 → 已获得的进度原样保留，不会掉称号
            // 之所以放在这里而不是 CompPostMake，是为了避开读档时
            // CompPostMake 与 CompExposeData 的调用顺序不确定导致的进度清零
            if (baselineQuestCount < 0)
            {
                baselineQuestCount = Mathf.Max(0, globalSuccessCount - completedQuestsCount);
            }

            // 如果不是殖民者，锁定为1，不进行计算，节约性能
            if (!Pawn.IsColonist)
            {
                completedQuestsCount = 1;
                return;
            }

            // 个人进度 = 全局时间轴 - 自己的基线，并保证不为负数
            completedQuestsCount = Mathf.Max(0, globalSuccessCount - baselineQuestCount);
        }

        /// <summary>
        /// 根据已完成任务数量更新健康状态严重程度
        /// </summary>
        private void UpdateHediffSeverity()
        {
            if (parent == null)
                return;

            // 根据stages配置设置严重度
            float targetSeverity = 0f;

            // 找到符合当前任务数量的最高等级
            for (int i = Props.stages.Count - 1; i >= 0; i--)
            {
                if (completedQuestsCount >= GetStageMinQuests(i))
                {
                    targetSeverity = Props.stages[i].severity;
                    break;
                }
            }

            // 确保严重程度在0-1之间
            targetSeverity = Mathf.Clamp(targetSeverity, 0f, 1f);

            // 确保严重度至少为0.01，避免被原生系统移除
            targetSeverity = Mathf.Max(targetSeverity, 0.01f);

            // 直接设置严重程度
            parent.Severity = targetSeverity;
        }

        /// <summary>
        /// 获取指定等级需要的最小任务数量
        /// </summary>
        private int GetStageMinQuests(int stageIndex)
        {
            // 如果配置了具体的最小任务数，使用配置的值
            if (stageIndex >= 0 && stageIndex < Props.stages.Count && Props.stages[stageIndex].minQuests > 0)
            {
                return Props.stages[stageIndex].minQuests;
            }
            
            // 否则根据总任务数和阶段数自动计算
            if (Props.totalQuests > 0 && Props.stages.Count > 0)
            {
                int questsPerStage = Props.totalQuests / Props.stages.Count;
                return (stageIndex + 1) * questsPerStage;
            }
            
            return 0;
        }

        /// <summary>
        /// 检查等级变化并显示消息
        /// </summary>
        private void CheckStageChanges()
        {
            // 找到当前等级
            int newStageIndex = -1;
            for (int i = Props.stages.Count - 1; i >= 0; i--)
            {
                if (completedQuestsCount >= GetStageMinQuests(i))
                {
                    newStageIndex = i;
                    break;
                }
            }

            // 如果等级发生变化
            if (newStageIndex != currentStageIndex)
            {
                // 如果升级了，显示消息
                if (newStageIndex > currentStageIndex && Props.showMessage)
                {
                    ShowStageMessage(newStageIndex);
                }

                currentStageIndex = newStageIndex;
            }
        }

        /// <summary>
        /// 显示等级消息
        /// </summary>
        private void ShowStageMessage(int stageIndex)
        {
            // 只在殖民者身上显示消息
            if (Pawn == null || !Pawn.IsColonist)
                return;

            if (stageIndex < 0 || Props?.stages == null || stageIndex >= Props.stages.Count)
                return;

            var stage = Props.stages[stageIndex];
            if (stage == null)
                return;

            string messageText = GetStageMessage(stage);
            
            if (string.IsNullOrEmpty(messageText))
                return;

            // 确保stageMessageShown列表已初始化
            stageMessageShown ??= [];

            // 确保列表长度足够（关键修复：使用<=确保目标索引存在）
            while (stageMessageShown.Count <= stageIndex)
            {
                stageMessageShown.Add(false);
            }

            // 如果这个等级的消息已经显示过，不再显示
            if (stageMessageShown[stageIndex])
                return;

            // 显示消息，如果messageType为null则使用默认值
            MessageTypeDef msgType = stage.messageType ?? MessageTypeDefOf.PositiveEvent;
            Messages.Message(messageText, Pawn, msgType);

            // 标记消息已显示（现在可以安全访问，因为上面已确保索引存在）
            stageMessageShown[stageIndex] = true;
        }

        /// <summary>
        /// 获取等级消息文本
        /// </summary>
        private string GetStageMessage(QuestStageConfig stage)
        {
            // 优先使用自然语言
            if (!string.IsNullOrEmpty(stage.message))
            {
                return stage.message;
            }
            // 其次使用翻译键
            if (!string.IsNullOrEmpty(stage.messageKey))
            {
                return stage.messageKey.Translate();
            }
            return "";
        }

        /// <summary>
        /// 当组件被添加到健康状态时调用
        /// </summary>
        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            // 立即更新，避免默认严重度导致的界面错误
            UpdateCompletedQuests();
            UpdateHediffSeverity();
        }

        /// <summary>
        /// 保存和加载游戏数据
        /// </summary>
        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref completedQuestsCount, "completedQuestsCount", 0);
            // 个人进度基线（旧存档中没有该字段，载入为 -1，由 UpdateCompletedQuests 懒初始化完成迁移）
            Scribe_Values.Look(ref baselineQuestCount, "baselineQuestCount", -1);
            Scribe_Values.Look(ref lastCheckTick, "lastCheckTick", -1);
            Scribe_Values.Look(ref currentStageIndex, "currentStageIndex", -1);
            Scribe_Collections.Look(ref stageMessageShown, "stageMessageShown", LookMode.Value);

            // 确保数据在合理范围内
            if (completedQuestsCount < 0)
            {
                completedQuestsCount = 0;
            }

            if (currentStageIndex < -1)
            {
                currentStageIndex = -1;
            }
            else if (Props?.stages != null && currentStageIndex >= Props.stages.Count)
            {
                currentStageIndex = Props.stages.Count - 1;
            }

            // 确保stageMessageShown列表已正确初始化
            stageMessageShown ??= [];

            // 如果Props和stages存在，确保列表长度匹配
            if (Props?.stages != null)
            {
                while (stageMessageShown.Count < Props.stages.Count)
                {
                    stageMessageShown.Add(false);
                }
            }

            // 重置检查时间，确保加载后立即重新计算
            lastCheckTick = -1;
        }
    }
}
