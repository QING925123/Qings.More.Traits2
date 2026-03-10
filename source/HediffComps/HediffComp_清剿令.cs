using System;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 清剿令健康状态组件
    /// 使拥有此状态的殖民者定期触发随机任务
    /// </summary>
    public class HediffComp_ClearanceOrder : HediffComp
    {
        // 组件属性
        public HediffCompProperties_ClearanceOrder Props => (HediffCompProperties_ClearanceOrder)props;

        // 下次触发任务的倒计时（tick）
        private int nextQuestCountdownTicks = -1;

        /// <summary>
        /// 组件每刻更新
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            // 确保拥有者是殖民者且在地图上
            if (Pawn == null || !Pawn.IsColonist || Pawn.Map == null || Pawn.Dead)
                return;

            // 初始化倒计时
            if (nextQuestCountdownTicks < 0)
            {
                ResetCountdown();
                return;
            }

            // 倒计时减少
            nextQuestCountdownTicks--;

            // 倒计时结束，触发任务
            if (nextQuestCountdownTicks <= 0)
            {
                TryGenerateRandomQuest();
                ResetCountdown();
            }
        }

        /// <summary>
        /// 尝试生成随机任务
        /// </summary>
        private void TryGenerateRandomQuest()
        {
            try
            {
                // 获取当前地图的威胁点数
                float points = StorytellerUtility.DefaultThreatPointsNow(Pawn.Map);

                // 选择随机任务脚本
                QuestScriptDef questScriptDef = NaturalRandomQuestChooser.ChooseNaturalRandomQuest(points, Pawn.Map);

                if (questScriptDef == null)
                    return;

                // 生成任务并使其可用
                Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(questScriptDef, points);

                // 发送任务可用信件（如果任务不隐藏且配置为发送信件）
                if (!quest.hidden && questScriptDef.sendAvailableLetter)
                {
                    QuestUtility.SendLetterQuestAvailable(quest, null);
                }

                // 可选：发送通知消息
                if (Props.sendNotification)
                {
                    Messages.Message("QING_ClearanceOrder_QuestGenerated".Translate(Pawn.LabelShort),
                        MessageTypeDefOf.NeutralEvent);
                }
            }
            catch (Exception ex)
            {
                Log.Error($"清剿令生成任务时出错: {ex}");
            }
        }

        /// <summary>
        /// 重置倒计时
        /// </summary>
        private void ResetCountdown()
        {
            // 使用XML配置的间隔，如果没有配置则使用默认值（15天）
            int intervalTicks = Props?.questIntervalTicks ?? 900000;
            nextQuestCountdownTicks = intervalTicks;
        }

        /// <summary>
        /// 获取显示在健康面板的信息
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                string baseString = base.CompTipStringExtra ?? "";

                // 计算剩余天数
                float daysLeft = nextQuestCountdownTicks / 60000f;

                string countdownText = "QING_ClearanceOrder_NextQuestIn".Translate(
                    daysLeft.ToString("F1")
                );

                return baseString + countdownText;
            }
        }

        /// <summary>
        /// 保存/加载数据
        /// </summary>
        public override void CompExposeData()
        {
            base.CompExposeData();

            Scribe_Values.Look(ref nextQuestCountdownTicks, "nextQuestCountdownTicks", -1);

            // 如果加载后倒计时为负值，重置它
            if (Scribe.mode == LoadSaveMode.PostLoadInit && nextQuestCountdownTicks < 0)
            {
                ResetCountdown();
            }
        }
    }
}