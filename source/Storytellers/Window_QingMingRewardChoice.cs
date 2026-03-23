using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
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
                    description = GetStableGiftDynamicDescription(),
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

            // 然后处理奖励逻辑
            switch (option.type)
            {
                case RewardType.StableGift:
                    // 先关闭窗口
                    Close(true);
                    GiveStableGiftReward();
                    break;
                case RewardType.HigherMercy:
                    // 不关闭当前窗口，直接打开医疗选项窗口
                    OpenMedicalOptionsWindow();
                    break;
                case RewardType.RiskyGamble:
                    // 先关闭窗口
                    Close(true);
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

            List<Thing> rewards = GenerateStableGiftRewards(bTraitCount, finalRewardValue);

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

        #region 医疗选项
        private void OpenMedicalOptionsWindow()
        {
            Find.WindowStack.Add(new Window_QingMingMedicalOptions(map));
        }

        private class Window_QingMingMedicalOptions : Window
        {
            private readonly Map map;
            private List<MedicalOption> medicalOptions;

            private const float WindowWidth = 900f;
            private const float WindowHeight = 700f;

            public Window_QingMingMedicalOptions(Map mapParam)
            {
                map = mapParam;

                forcePause = true;
                preventSave = true;
                absorbInputAroundWindow = true;
                doCloseX = false; // 移除右上角关闭按钮
                doCloseButton = false;
                closeOnClickedOutside = false;
                closeOnCancel = false;

                InitializeMedicalOptions();
            }

            public override Vector2 InitialSize
            {
                get
                {
                    return new(WindowWidth, WindowHeight);
                }
            }

            private void InitializeMedicalOptions()
            {
                medicalOptions = new List<MedicalOption>
                {
                    new MedicalOption
                    {
                        defName = "Bandage",
                        label = "QING_Reward_HigherMercy_Option_Bandage".Translate(),
                        description = "QING_Reward_HigherMercy_Option_Bandage_Desc".Translate(),
                        effectAction = ApplyBandageEffect,
                        texturePath = "Storyteller/Rewards/Pity/1_Bandage"
                    },
                    new MedicalOption
                    {
                        defName = "Addiction",
                        label = "QING_Reward_HigherMercy_Option_Addiction".Translate(),
                        description = "QING_Reward_HigherMercy_Option_Addiction_Desc".Translate(),
                        effectAction = ApplyAddictionEffect,
                        texturePath = "Storyteller/Rewards/Pity/2_RemoveAddictiveSymptoms"
                    },
                    new MedicalOption
                    {
                        defName = "Disease",
                        label = "QING_Reward_HigherMercy_Option_Disease".Translate(),
                        description = "QING_Reward_HigherMercy_Option_Disease_Desc".Translate(),
                        effectAction = ApplyDiseaseEffect,
                        texturePath = "Storyteller/Rewards/Pity/3_CureDisease"
                    },
                    new MedicalOption
                    {
                        defName = "Breakdown",
                        label = "QING_Reward_HigherMercy_Option_Breakdown".Translate(),
                        description = "QING_Reward_HigherMercy_Option_Breakdown_Desc".Translate(),
                        effectAction = ApplyBreakdownEffect,
                        texturePath = "Storyteller/Rewards/Pity/4_Uncollapse"
                    }
                };
            }

            public override void DoWindowContents(Rect inRect)
            {
                Text.Font = GameFont.Medium;
                Widgets.Label(inRect.TopPart(0.1f), "QING_Reward_HigherMercy_Title".Translate());
                Text.Font = GameFont.Small;

                // 计算每个选项的大小和位置（2x2网格）
                float optionWidth = (inRect.width - 60f) / 2f;
                float optionHeight = (inRect.height - 150f) / 2f;

                for (int i = 0; i < medicalOptions.Count; i++)
                {
                    var option = medicalOptions[i];
                    int row = i / 2;
                    int col = i % 2;

                    // 计算选项位置
                    float x = inRect.x + 20f + col * (optionWidth + 20f);
                    float y = inRect.y + 60f + row * (optionHeight + 20f);
                    Rect optionRect = new Rect(x, y, optionWidth, optionHeight);

                    // 绘制选项背景
                    Widgets.DrawWindowBackground(optionRect);

                    // 绘制图片
                    Rect imageRect = new(optionRect.x + (optionWidth - 120f) / 2f, optionRect.y + 20f, 120f, 120f);
                    Texture2D texture = ContentFinder<Texture2D>.Get(option.texturePath, true);
                    if (texture != null)
                    {
                        GUI.DrawTexture(imageRect, texture);
                    }
                    else
                    {
                        GUI.DrawTexture(imageRect, BaseContent.BadTex); // 使用占位符图片作为后备
                    }

                    // 绘制文本内容
                    Rect textRect = new(optionRect.x + 20f, optionRect.y + 150f, optionRect.width - 40f, optionHeight - 190f);
                    Text.Font = GameFont.Medium;
                    Widgets.Label(new Rect(textRect.x, textRect.y, textRect.width, 30f), option.label);
                    Text.Font = GameFont.Small;
                    Widgets.Label(new Rect(textRect.x, textRect.y + 30f, textRect.width, 60f), option.description);

                    // 绘制按钮
                    Rect buttonRect = new(optionRect.x + 20f, optionRect.y + optionHeight - 50f, optionRect.width - 40f, 30f);
                    if (Widgets.ButtonText(buttonRect, "QING_Reward_Choose".Translate()))
                    {
                        ApplyMedicalOption(option);
                        // 先关闭医疗选项窗口
                        Close();
                        // 然后关闭奖励选择窗口
                        foreach (var window in Find.WindowStack.Windows)
                        {
                            if (window is Window_QingMingRewardChoice)
                            {
                                Find.WindowStack.TryRemove(window, true);
                                break;
                            }
                        }
                    }
                }

                // 添加返回按钮
                Rect backButtonRect = new(inRect.x + 20f, inRect.y + inRect.height - 50f, inRect.width - 40f, 40f);
                if (Widgets.ButtonText(backButtonRect, "QING_Reward_Back".Translate()))
                {
                    Close();
                }
            }

            private void ApplyMedicalOption(MedicalOption option)
            {
                // 应用医疗效果
                option.effectAction(map);

                // 给予B级特性
                GiveBTraitToRandomPawn(map);

                // 显示成功消息
                Messages.Message("QING_Reward_HigherMercy_Success".Translate(), MessageTypeDefOf.PositiveEvent);
            }

            private void ApplyBandageEffect(Map map)
            {
                foreach (var pawn in map.mapPawns.FreeColonistsSpawned)
                {
                    if (!pawn.Dead)
                    {
                        // 获取所有可治疗的伤口
                        List<Hediff_Injury> wounds = pawn.health.hediffSet.hediffs
                            .OfType<Hediff_Injury>()
                            .Where(injury => injury.TendableNow())
                            .ToList();

                        // 为每个伤口进行低等级包扎
                        foreach (var injury in wounds)
                        {
                            // 使用0.3的质量进行包扎
                            injury.Tended(0.3f, 0.3f, 1);
                        }
                    }
                }
                Messages.Message("QING_Reward_HigherMercy_Bandage_Success".Translate(), MessageTypeDefOf.PositiveEvent);
            }

            private void ApplyAddictionEffect(Map map)
            {
                foreach (var pawn in map.mapPawns.FreeColonistsSpawned)
                {
                    if (!pawn.Dead)
                    {
                        List<Hediff> hediffsToRemove = new List<Hediff>();
                        foreach (var hediff in pawn.health.hediffSet.hediffs)
                        {
                            if (hediff.def.defName.Contains("Addiction"))
                            {
                                hediffsToRemove.Add(hediff);
                            }
                        }
                        foreach (var hediff in hediffsToRemove)
                        {
                            pawn.health.RemoveHediff(hediff);
                        }
                    }
                }
                Messages.Message("QING_Reward_HigherMercy_Addiction_Success".Translate(), MessageTypeDefOf.PositiveEvent);
            }

            private void ApplyDiseaseEffect(Map map)
            {
                foreach (var pawn in map.mapPawns.FreeColonistsSpawned)
                {
                    if (!pawn.Dead)
                    {
                        List<Hediff> hediffsToRemove = new List<Hediff>();
                        foreach (var hediff in pawn.health.hediffSet.hediffs)
                        {
                            // 检查是否是可治疗的状态（tendable为true）
                            if (hediff.def.tendable)
                            {
                                hediffsToRemove.Add(hediff);
                            }
                        }
                        foreach (var hediff in hediffsToRemove)
                        {
                            pawn.health.RemoveHediff(hediff);
                        }
                    }
                }
                Messages.Message("QING_Reward_HigherMercy_Disease_Success".Translate(), MessageTypeDefOf.PositiveEvent);
            }

            private void ApplyBreakdownEffect(Map map)
            {
                foreach (var pawn in map.mapPawns.FreeColonistsSpawned)
                {
                    if (!pawn.Dead)
                    {
                        // 解除崩溃
                        if (pawn.MentalState != null)
                        {
                            pawn.MentalState.RecoverFromState();
                        }

                        // 添加持续10天的心情想法 "乌鸦之神的慈爱"
                        var thoughtDef = DefDatabase<ThoughtDef>.GetNamed("QING_Thought_CrowGodsLove");
                        if (thoughtDef != null)
                        {
                            pawn.needs.mood.thoughts.memories.TryGainMemory(thoughtDef);
                        }
                    }
                }
                Messages.Message("QING_Reward_HigherMercy_Breakdown_Success".Translate(), MessageTypeDefOf.PositiveEvent);
            }

            private void GiveBTraitToRandomPawn(Map map)
            {
                // 包括所有存活的殖民者，包括晕倒和无法行动的
                var colonists = map.mapPawns.FreeColonistsSpawned.Where(p => !p.Dead).ToList();
                if (colonists.Count == 0)
                    return;

                Pawn targetPawn = colonists.RandomElement();
                TraitDef bTrait = GetRandomBTrait();

                if (bTrait != null)
                {
                    // 随机选择特性等级
                    int degree = 0;
                    if (bTrait.degreeDatas != null && bTrait.degreeDatas.Count > 0)
                    {
                        var degreeData = bTrait.degreeDatas.RandomElement();
                        degree = degreeData.degree;
                    }

                    // 创建特性对象以获取正确的显示名称
                    Trait newTrait = new Trait(bTrait, degree);
                    string traitDisplayName = newTrait.LabelCap;

                    // 给予特性
                    targetPawn.story.traits.GainTrait(newTrait);
                    
                    // 显示消息
                    Messages.Message("QING_Reward_HigherMercy_TraitGained".Translate(targetPawn.Name.ToStringFull, traitDisplayName), MessageTypeDefOf.PositiveEvent);
                }
            }

            private TraitDef GetRandomBTrait()
            {
                // 从 TraitRarityListDef 中获取 B 级特性
                var bTraitDefNames = new List<string>();
                foreach (var listDef in DefDatabase<QING_Traits.TraitRaritySystem.TraitRarityListDef>.AllDefs)
                {
                    if (listDef.rarity == QING_Traits.TraitRaritySystem.RarityType.B)
                    {
                        bTraitDefNames.AddRange(listDef.traitDefNames);
                    }
                }

                // 转换为 TraitDef
                var bTraits = new List<TraitDef>();
                foreach (var defName in bTraitDefNames)
                {
                    var traitDef = DefDatabase<TraitDef>.GetNamedSilentFail(defName);
                    if (traitDef != null)
                    {
                        bTraits.Add(traitDef);
                    }
                }

                // 如果没有找到 B 级特性，使用一些默认的负面特性
                if (bTraits.Count == 0)
                {
                    // 添加一些默认的负面特性
                    var defaultBTraitNames = new List<string>
                    {
                        "Jealous",
                        "Greedy",
                        "Slothful",
                        "Wasteful",
                        "Nimble_False",
                        "Sickly"
                    };

                    foreach (var defName in defaultBTraitNames)
                    {
                        var traitDef = DefDatabase<TraitDef>.GetNamedSilentFail(defName);
                        if (traitDef != null)
                        {
                            bTraits.Add(traitDef);
                        }
                    }
                }

                return bTraits.RandomElementWithFallback();
            }

            private bool IsBTrait(TraitDef traitDef)
            {
                // 这个方法现在不再需要，因为我们直接从 TraitRarityListDef 中获取 B 级特性
                return false;
            }

            private class MedicalOption
            {
                public string defName;
                public string label;
                public string description;
                public Action<Map> effectAction;
                public string texturePath;
            }
        }
        #endregion

        private string GetStableGiftDynamicDescription()
        {
            int bTraitCount = StorytellerUtility_QingMing.GetBTraitCount(map);
            int gameDays = GenDate.DaysPassed;
            
            string baseDescription = "";
            string attitudeText = "";
            string rewardDetails = "";

            // 计算总奖励价值
            float finalRewardValue = rewardValue + (bTraitCount * 200f);

            if (bTraitCount == 0)
            {
                baseDescription = "QING_Reward_StableGift_Desc_None".Translate();
                attitudeText = "QING_Reward_Attitude_None".Translate();
                rewardDetails = "QING_Reward_StableGift_Reward_None".Translate(finalRewardValue.ToString("F0"));
            }
            else if (bTraitCount <= 3)
            {
                baseDescription = "QING_Reward_StableGift_Desc_Few".Translate(bTraitCount);
                attitudeText = "QING_Reward_Attitude_Few".Translate();
                rewardDetails = "QING_Reward_StableGift_Reward_Few".Translate(finalRewardValue.ToString("F0"), bTraitCount * 200);
            }
            else if (bTraitCount <= 6)
            {
                baseDescription = "QING_Reward_StableGift_Desc_Medium".Translate(bTraitCount);
                attitudeText = "QING_Reward_Attitude_Medium".Translate();
                rewardDetails = "QING_Reward_StableGift_Reward_Medium".Translate(finalRewardValue.ToString("F0"), bTraitCount * 200);
            }
            else if (bTraitCount <= 9)
            {
                baseDescription = "QING_Reward_StableGift_Desc_Many".Translate(bTraitCount);
                attitudeText = "QING_Reward_Attitude_Many".Translate();
                rewardDetails = "QING_Reward_StableGift_Reward_Many".Translate(finalRewardValue.ToString("F0"), bTraitCount * 200);
            }
            else
            {
                baseDescription = "QING_Reward_StableGift_Desc_Lots".Translate(bTraitCount);
                attitudeText = "QING_Reward_Attitude_Lots".Translate();
                rewardDetails = "QING_Reward_StableGift_Reward_Lots".Translate(finalRewardValue.ToString("F0"), bTraitCount * 200);
            }

            return baseDescription + "\n\n" + attitudeText + "\n\n" + rewardDetails;
        }

        private List<Thing> GenerateStableGiftRewards(int bTraitCount, float rewardValue)
        {
            List<Thing> rewards = new List<Thing>();
            
            List<ThingDef> rewardPool = GetStableGiftRewardPool(bTraitCount);
            
            float remainingValue = rewardValue;
            int attempts = 0;
            int maxAttempts = 10;

            while (remainingValue > 0 && attempts < maxAttempts && rewardPool.Count > 0)
            {
                attempts++;
                
                ThingDef selectedReward = rewardPool.RandomElementByWeight(def => def.BaseMarketValue);
                
                if (selectedReward != null)
                {
                    int maxCount = (int)(remainingValue / selectedReward.BaseMarketValue);
                    if (maxCount < 1) maxCount = 1;
                    
                    int count = Rand.RangeInclusive(1, Math.Min(maxCount, 50));
                    float cost = count * selectedReward.BaseMarketValue;
                    
                    if (cost <= remainingValue)
                    {
                        Thing thing = ThingMaker.MakeThing(selectedReward);
                        thing.stackCount = count;
                        rewards.Add(thing);
                        remainingValue -= cost;
                    }
                }
            }

            return rewards;
        }

        private List<ThingDef> GetStableGiftRewardPool(int bTraitCount)
        {
            List<ThingDef> pool = new List<ThingDef>();
            
            pool.Add(DefDatabase<ThingDef>.GetNamedSilentFail("WoodLog"));
            pool.Add(DefDatabase<ThingDef>.GetNamedSilentFail("Steel"));
            pool.Add(DefDatabase<ThingDef>.GetNamedSilentFail("Silver"));
            
            if (bTraitCount >= 2)
            {
                pool.Add(DefDatabase<ThingDef>.GetNamedSilentFail("ComponentIndustrial"));
                pool.Add(DefDatabase<ThingDef>.GetNamedSilentFail("Gold"));
            }
            
            if (bTraitCount >= 4)
            {
                pool.Add(DefDatabase<ThingDef>.GetNamedSilentFail("Plasteel"));
                pool.Add(DefDatabase<ThingDef>.GetNamedSilentFail("ComponentSpacer"));
            }
            
            if (bTraitCount >= 6)
            {
                pool.Add(DefDatabase<ThingDef>.GetNamedSilentFail("Uranium"));
                pool.Add(DefDatabase<ThingDef>.GetNamedSilentFail("Jade"));
            }
            
            if (bTraitCount >= 8)
            {
                pool.Add(DefDatabase<ThingDef>.GetNamedSilentFail("Neutroamine"));
            }

            return pool;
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
