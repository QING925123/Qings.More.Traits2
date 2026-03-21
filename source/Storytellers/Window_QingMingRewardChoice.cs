using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 青茗奖励选择窗口
    /// 提供三个选项供玩家选择
    /// </summary>
    public class Window_QingMingRewardChoice : Window
    {
        private readonly Map map;
        private readonly float rewardValue;
        private readonly int daysUntilNextReward;
        private readonly GameComponent_QingMing gameComponent;
        private readonly RewardOption[] rewardOptions;
        private bool rewardChosen = false;

        private const float WindowWidth = 900f;
        private const float WindowHeight = 750f;
        private const float OptionWidth = 250f;
        private const float OptionHeight = 520f;

        public Window_QingMingRewardChoice(Map mapParam, float rewardValueParam, int daysUntilNextRewardParam, GameComponent_QingMing gameComponentParam = null)
        {
            map = mapParam;
            rewardValue = rewardValueParam;
            daysUntilNextReward = daysUntilNextRewardParam;
            gameComponent = gameComponentParam;

            forcePause = true;
            preventSave = true;
            absorbInputAroundWindow = true;
            doCloseX = true;
            doCloseButton = false;
            closeOnClickedOutside = false;
            closeOnCancel = false;

            rewardOptions = new RewardOption[]
            {
                new()
                {
                    type = RewardType.StableGift,
                    label = "QING_Reward_StableGift_Label".Translate(),
                    description = "QING_Reward_StableGift_Description".Translate(),
                    icon = ContentFinder<Texture2D>.Get("Storyteller/Rewards/Supplies")
                },
                new()
                {
                    type = RewardType.HigherMercy,
                    label = "QING_Reward_HigherMercy_Label".Translate(),
                    description = "QING_Reward_HigherMercy_Description".Translate(),
                    icon = ContentFinder<Texture2D>.Get("Storyteller/Rewards/Medical")
                },
                new()
                {
                    type = RewardType.RiskyGamble,
                    label = "QING_Reward_RiskyGamble_Label".Translate(),
                    description = "QING_Reward_RiskyGamble_Description".Translate(),
                    icon = ContentFinder<Texture2D>.Get("Storyteller/Rewards/Unknown")
                }
            };
        }

        public override Vector2 InitialSize
        {
            get
            {
                return new(WindowWidth, WindowHeight);
            }
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(inRect.TopPart(0.1f), "QING_Reward_Choice_Title".Translate());
            Text.Font = GameFont.Small;

            string countdownText = "QING_Reward_Countdown".Translate(daysUntilNextReward);
            Widgets.Label(inRect.TopPart(0.1f).BottomPartPixels(30f), countdownText);

            float optionsHeight = OptionHeight + 20f;
            float bottomButtonsHeight = 80f;
            Rect optionsRect = new(inRect.x, inRect.y + 80f, inRect.width, optionsHeight);
            Rect bottomRect = new(inRect.x, optionsRect.yMax + 10f, inRect.width, bottomButtonsHeight);

            DrawRewardOptions(optionsRect);
            DrawBottomButtons(bottomRect);
        }

        private void DrawRewardOptions(Rect rect)
        {
            float totalWidth = (OptionWidth * 3) + (Margin * 2);
            float startX = (rect.width - totalWidth) / 2f;

            for (int i = 0; i < rewardOptions.Length; i++)
            {
                float x = startX + i * (OptionWidth + Margin);
                Rect optionRect = new(x, rect.y, OptionWidth, OptionHeight);

                DrawRewardOption(optionRect, rewardOptions[i]);
            }
        }

        private void DrawBottomButtons(Rect rect)
        {
            float buttonWidth = 200f;
            float buttonHeight = 40f;
            float startX = (rect.width - buttonWidth) / 2f;
            float startY = rect.y + (rect.height - buttonHeight) / 2f;

            Rect postponeButton = new(startX, startY, buttonWidth, buttonHeight);
            if (Widgets.ButtonText(postponeButton, "QING_Reward_Postpone".Translate()))
            {
                OnPostpone();
            }
        }

        private void DrawRewardOption(Rect rect, RewardOption option)
        {
            Widgets.DrawWindowBackground(rect);

            Rect iconRect = new(rect.x + (rect.width - 96f) / 2f, rect.y + 20f, 96f, 96f);
            GUI.DrawTexture(iconRect, option.icon);

            Text.Font = GameFont.Medium;
            Rect labelRect = new(rect.x + 10f, rect.y + 130f, rect.width - 20f, 30f);
            Widgets.Label(labelRect, option.label);

            Text.Font = GameFont.Small;
            Rect descRect = new(rect.x + 10f, rect.y + 170f, rect.width - 20f, rect.height - 230f);
            Widgets.Label(descRect, option.description);

            Rect buttonRect = new(rect.x + 20f, rect.y + rect.height - 60f, rect.width - 40f, 40f);
            if (Widgets.ButtonText(buttonRect, "QING_Reward_Choose".Translate()))
            {
                OnRewardSelected(option);
            }
        }

        private void OnRewardSelected(RewardOption option)
        {
            rewardChosen = true;

            // 先关闭窗口
            Close(true);

            // 然后处理奖励逻辑
            switch (option.type)
            {
                case RewardType.StableGift:
                    GiveStableGiftReward();
                    break;
                case RewardType.HigherMercy:
                    Messages.Message("QING_Reward_NotImplemented".Translate(), MessageTypeDefOf.RejectInput);
                    break;
                case RewardType.RiskyGamble:
                    Messages.Message("QING_Reward_NotImplemented".Translate(), MessageTypeDefOf.RejectInput);
                    break;
            }

            // 清除延后奖励信息
            gameComponent?.ClearPostponedReward();
        }

        private void OnPostpone()
        {
            rewardChosen = true;

            // 先关闭窗口
            Close(true);

            // 获取游戏组件
            var currentGameComponent = gameComponent ?? GameComponent_QingMing.Instance;
            if (currentGameComponent != null)
            {
                // 设置延后时间：5小时 = 5 * 2500 ticks = 12500 ticks
                currentGameComponent.PostponeReward(12500, map, rewardValue, daysUntilNextReward);
            }
        }

        public override void PreClose()
        {
            base.PreClose();

            // 如果没有选择奖励就关闭窗口（点击X），则视为拒绝奖励
            if (!rewardChosen)
            {
                var context = new SufferingEventContext
                {
                    Pawn = null,
                    DetailedReason = "RewardRefused"
                };

                SufferingEventListenerRegistry.TriggerEvent("RewardRefused", context);
            }
        }

        private void GiveStableGiftReward()
        {
            int bTraitCount = StorytellerUtility_QingMing.GetBTraitCount(map);
            float finalRewardValue = rewardValue + (bTraitCount * 200f);

            ThingSetMakerParams parms = default;
            parms.totalMarketValueRange = new FloatRange(finalRewardValue * 0.8f, finalRewardValue * 1.2f);

            List<Thing> rewards = ThingSetMakerDefOf.Reward_ItemsStandard.root.Generate(parms);

            if (rewards.Count > 0)
            {
                IntVec3 dropSpot = DropCellFinder.TradeDropSpot(map);
                DropPodUtility.DropThingsNear(dropSpot, map, rewards);

                string message = "QING_Reward_StableGift_Success".Translate(finalRewardValue.ToString("F0"));
                Messages.Message(message, MessageTypeDefOf.PositiveEvent);

                string letterText = "QING_Letter_StableGift_Text".Translate(finalRewardValue.ToString("F0"));
                Find.LetterStack.ReceiveLetter(
                    "QING_Letter_StableGift_Label".Translate(),
                    letterText,
                    LetterDefOf.PositiveEvent,
                    new LookTargets(dropSpot, map)
                );
            }
        }

        private class RewardOption
        {
            public RewardType type;
            public string label;
            public string description;
            public Texture2D icon;
        }

        private enum RewardType
        {
            StableGift,
            HigherMercy,
            RiskyGamble
        }
    }
}
