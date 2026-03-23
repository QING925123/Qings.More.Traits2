using RimWorld;
using System;
using System.Collections.Generic;
using Verse;
using UnityEngine;
using Verse.Sound;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 鸦语引路人-青茗 调试工具
    /// 使用自定义窗口实现调试功能
    /// </summary>
    public static class DebugTools_QingMing
    {
        /// <summary>
        /// 打开调试窗口
        /// </summary>
        public static void OpenDebugWindow()
        {
            Find.WindowStack.Add(new Window_Debug_QingMing());
        }
    }

    /// <summary>
    /// 青茗调试窗口
    /// </summary>
    public class Window_Debug_QingMing : Window
    {
        private const float WindowHeight = 500f;
        private const float WindowWidth = 400f;
        private Vector2 scrollPosition;

        public Window_Debug_QingMing()
        {
            this.forcePause = true;
            this.doCloseX = true;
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
            try
            {
                Rect scrollRect = new(0f, 0f, inRect.width, inRect.height);
                Rect viewRect = new(0f, 0f, inRect.width - 16f, inRect.height * 10f);
                
                Widgets.BeginScrollView(inRect, ref scrollPosition, viewRect);
                Listing_Standard list = new();
                list.Begin(viewRect);
                list.Gap();

                list.Label("青茗叙事者调试工具");
                list.Gap();

                // 触发奖励事件
                if (list.ButtonText("触发青茗奖励事件"))
                {
                    TriggerReward();
                    SoundDefOf.Click.PlayOneShotOnCamera();
                }

                // 触发难度袭击
                if (list.ButtonText("触发青茗难度袭击"))
                {
                    TriggerDifficultyRaid();
                    SoundDefOf.Click.PlayOneShotOnCamera();
                }

                list.Gap();
                list.Label("信息查询");
                list.Gap();

                // 显示当前难度
                if (list.ButtonText("显示当前地图难度"))
                {
                    ShowDifficulty();
                    SoundDefOf.Click.PlayOneShotOnCamera();
                }

                // 显示详细B级特性信息
                if (list.ButtonText("显示详细B级特性信息"))
                {
                    ShowDetailedBTraitInfo();
                    SoundDefOf.Click.PlayOneShotOnCamera();
                }

                // 显示所有地图难度
                if (list.ButtonText("显示所有地图难度"))
                {
                    ShowAllMapsDifficulty();
                    SoundDefOf.Click.PlayOneShotOnCamera();
                }

                list.Gap();
                list.Label("游戏组件");
                list.Gap();

                // 立刻获取2000苦难点
                if (list.ButtonText("立刻获取2000苦难点"))
                {
                    AddSufferingPoints();
                    SoundDefOf.Click.PlayOneShotOnCamera();
                }

                // 激活叙事者
                if (list.ButtonText("激活青茗叙事者"))
                {
                    ActivateStoryteller();
                    SoundDefOf.Click.PlayOneShotOnCamera();
                }

                // 显示组件状态
                if (list.ButtonText("显示组件状态"))
                {
                    ShowComponentStatus();
                    SoundDefOf.Click.PlayOneShotOnCamera();
                }

                // 结算一天
                if (list.ButtonText("结算一天"))
                {
                    SimulateOneDay();
                    SoundDefOf.Click.PlayOneShotOnCamera();
                }

                // 召唤特殊商队
                if (list.ButtonText("召唤特殊商队"))
                {
                    TriggerSpecialCaravan();
                    SoundDefOf.Click.PlayOneShotOnCamera();
                }

                list.Gap();
                list.Label("UI调试");
                list.Gap();

                // 打开苦难点主窗口
                if (list.ButtonText("打开苦难点主窗口"))
                {
                    OpenSufferingWindow();
                    SoundDefOf.Click.PlayOneShotOnCamera();
                }

                // 打开苦难点悬浮面板（强制）
                if (list.ButtonText("强制显示悬浮面板"))
                {
                    ForceShowFloatingPanel();
                    SoundDefOf.Click.PlayOneShotOnCamera();
                }

                list.End();
                Widgets.EndScrollView();
            }
            catch (System.Exception ex)
            {
                Log.Error($"[青茗] 调试窗口绘制失败: {ex.Message}\n{ex.StackTrace}");
                Text.Font = GameFont.Small;
                Widgets.Label(inRect, "调试窗口出错，请查看日志");
            }
        }

        private void OpenSufferingWindow()
        {
            SufferingWindow window = new();
            Find.WindowStack.Add(window);
            Messages.Message("已打开苦难点主窗口", MessageTypeDefOf.PositiveEvent);
        }

        private void ForceShowFloatingPanel()
        {
            var gameComponent = Current.Game?.GetComponent<GameComponent_QingMing>();
            if (gameComponent == null)
            {
                Messages.Message("未找到青茗游戏组件", MessageTypeDefOf.RejectInput);
                return;
            }

            gameComponent.InitializeAdaptationPeriod();
            Messages.Message("已强制激活叙事者并显示悬浮面板", MessageTypeDefOf.PositiveEvent);
        }

        private void TriggerReward()
        {
            Map map = Find.CurrentMap;
            if (map == null)
            {
                Messages.Message("没有找到当前地图", MessageTypeDefOf.RejectInput);
                return;
            }

            IncidentDef incidentDef = DefDatabase<IncidentDef>.GetNamedSilentFail("QING_Incident_QingMingReward");
            if (incidentDef == null)
            {
                Messages.Message("未找到奖励事件定义", MessageTypeDefOf.RejectInput);
                return;
            }

            IncidentParms parms = StorytellerUtility.DefaultParmsNow(incidentDef.category, map);
            if (incidentDef.Worker.TryExecute(parms))
            {
                Messages.Message("已触发青茗奖励事件", MessageTypeDefOf.PositiveEvent);
            }
            else
            {
                Messages.Message("触发奖励事件失败", MessageTypeDefOf.RejectInput);
            }
        }

        private void TriggerDifficultyRaid()
        {
            Map map = Find.CurrentMap;
            if (map == null)
            {
                Messages.Message("没有找到当前地图", MessageTypeDefOf.RejectInput);
                return;
            }

            IncidentDef incidentDef = DefDatabase<IncidentDef>.GetNamedSilentFail("QING_Incident_QingMingDifficultyRaid");
            if (incidentDef == null)
            {
                Messages.Message("未找到难度袭击事件定义", MessageTypeDefOf.RejectInput);
                return;
            }

            IncidentParms parms = StorytellerUtility.DefaultParmsNow(incidentDef.category, map);
            if (incidentDef.Worker.TryExecute(parms))
            {
                Messages.Message("已触发青茗难度升级袭击", MessageTypeDefOf.ThreatBig);
            }
            else
            {
                Messages.Message("触发难度袭击事件失败", MessageTypeDefOf.RejectInput);
            }
        }

        private void ShowDifficulty()
        {
            Map map = Find.CurrentMap;
            if (map == null)
            {
                Messages.Message("没有找到当前地图", MessageTypeDefOf.RejectInput);
                return;
            }

            int difficultyLevel = StorytellerUtility_QingMing.CalculateDifficultyLevel(map);
            int totalTraits = StorytellerUtility_QingMing.GetTotalTraitCount(map);
            int bTraitCount = StorytellerUtility_QingMing.GetBTraitCount(map);
            float threatFactor = StorytellerUtility_QingMing.GetThreatPointsFactor(difficultyLevel, map);

            string message = $"青茗叙事者状态：\n" +
                           $"难度等级：{difficultyLevel}/8\n" +
                           $"总特性数：{totalTraits}\n" +
                           $"B级特性数：{bTraitCount}\n" +
                           $"袭击强度倍率：{threatFactor:F2}x";

            Messages.Message(message, MessageTypeDefOf.SilentInput);
        }

        private void ShowAllMapsDifficulty()
        {
            var maps = Find.Maps;
            if (maps.NullOrEmpty())
            {
                Messages.Message("没有找到任何地图", MessageTypeDefOf.RejectInput);
                return;
            }

            string message = "青茗叙事者 - 所有地图状态：\n";
            foreach (var map in maps)
            {
                int difficultyLevel = StorytellerUtility_QingMing.CalculateDifficultyLevel(map);
                int totalTraits = StorytellerUtility_QingMing.GetTotalTraitCount(map);
                int bTraitCount = StorytellerUtility_QingMing.GetBTraitCount(map);
                float threatFactor = StorytellerUtility_QingMing.GetThreatPointsFactor(difficultyLevel, map);

                string mapName = map.Parent != null ? map.Parent.Label : "地图";
                message += $"地图：{mapName} | 难度：{difficultyLevel}/8 | 特性：{totalTraits} | B级：{bTraitCount}\n";
            }

            Messages.Message(message, MessageTypeDefOf.SilentInput);
        }

        private void ActivateStoryteller()
        {
            var gameComponent = Current.Game?.GetComponent<GameComponent_QingMing>();
            if (gameComponent == null)
            {
                Messages.Message("未找到青茗游戏组件", MessageTypeDefOf.RejectInput);
                return;
            }

            gameComponent.InitializeAdaptationPeriod();
            Messages.Message("青茗叙事者已激活（无适应期）", MessageTypeDefOf.PositiveEvent);
        }

        private void ShowComponentStatus()
        {
            var gameComponent = Current.Game?.GetComponent<GameComponent_QingMing>();
            if (gameComponent == null)
            {
                Messages.Message("未找到青茗游戏组件", MessageTypeDefOf.RejectInput);
                return;
            }

            string message = $"青茗游戏组件状态：\n" +
                           $"叙事者已激活：{gameComponent.StorytellerActivated}\n" +
                           $"当前难度等级：{gameComponent.CurrentDifficultyLevel}\n" +
                           $"下次奖励倒计时：{gameComponent.DaysUntilNextReward}天\n" +
                           $"适应期剩余：{gameComponent.AdaptationDaysRemaining}天";

            Messages.Message(message, MessageTypeDefOf.SilentInput);
        }

        private void SimulateOneDay()
        {
            var gameComponent = Current.Game?.GetComponent<GameComponent_QingMing>();
            if (gameComponent == null)
            {
                Messages.Message("未找到青茗游戏组件", MessageTypeDefOf.RejectInput);
                return;
            }

            gameComponent.ForceDailyCalculation();
            Messages.Message("已结算一天", MessageTypeDefOf.PositiveEvent);
        }

        private void TriggerSpecialCaravan()
        {
            Map map = Find.CurrentMap;
            if (map == null)
            {
                Messages.Message("没有找到当前地图", MessageTypeDefOf.RejectInput);
                return;
            }

            IncidentDef incidentDef = DefDatabase<IncidentDef>.GetNamedSilentFail("QING_Incident_SpecialCaravan");
            if (incidentDef == null)
            {
                Messages.Message("未找到特殊商队事件定义", MessageTypeDefOf.RejectInput);
                return;
            }

            IncidentParms parms = StorytellerUtility.DefaultParmsNow(incidentDef.category, map);
            if (incidentDef.Worker.TryExecute(parms))
            {
                Messages.Message("已召唤青茗特殊商队", MessageTypeDefOf.PositiveEvent);
            }
            else
            {
                Messages.Message("召唤特殊商队失败", MessageTypeDefOf.RejectInput);
            }
        }

        private void ShowDetailedBTraitInfo()
        {
            Map map = Find.CurrentMap;
            if (map == null)
            {
                Messages.Message("没有找到当前地图", MessageTypeDefOf.RejectInput);
                return;
            }

            // 清除缓存以确保使用最新数据
            StorytellerUtility_QingMing.ClearCache();

            System.Text.StringBuilder sb = new();
            sb.AppendLine("===== B级特性详细信息 =====");
            sb.AppendLine();

            int totalPawns = 0;
            int validPawns = 0;
            int totalBTraits = 0;

            foreach (var pawn in map.mapPawns.FreeColonistsSpawned)
            {
                totalPawns++;
                sb.AppendLine($"--- Pawn #{totalPawns}: {pawn.Name?.ToStringFull ?? "Unnamed"} ---");

                bool isDead = pawn.Dead || pawn.Destroyed;
                bool isInMentalState = pawn.InMentalState;
                bool isDowned = pawn.Downed;
                bool isInCryptosleep = pawn.CurrentBed() != null && pawn.CurrentBed().def.defName.Contains("Cryptosleep");
                bool isPrisoner = pawn.IsPrisonerOfColony;
                bool isSlave = pawn.IsSlaveOfColony;
                bool hasPlayerFaction = pawn.Faction != null && pawn.Faction.IsPlayer;

                sb.AppendLine($"  死亡/销毁: {isDead}");
                sb.AppendLine($"  精神崩溃: {isInMentalState}");
                sb.AppendLine($"  倒地: {isDowned}");
                sb.AppendLine($"  休眠舱: {isInCryptosleep}");
                sb.AppendLine($"  囚犯: {isPrisoner}");
                sb.AppendLine($"  奴隶: {isSlave}");
                sb.AppendLine($"  玩家派系: {hasPlayerFaction}");

                if (!isDead && !isDowned && !isInCryptosleep && !isPrisoner && !isSlave && hasPlayerFaction)
                {
                    validPawns++;
                    sb.AppendLine($"  ✓ 有效殖民者");

                    if (pawn.story?.traits != null)
                    {
                        sb.AppendLine($"  特性总数: {pawn.story.traits.allTraits.Count}");
                        int pawnBTraits = 0;
                        foreach (var trait in pawn.story.traits.allTraits)
                        {
                            string traitName = trait.def?.defName ?? "Null";
                            var rarity = StorytellerUtility_QingMing.GetTraitRarity(trait);
                            bool isBTrait = rarity == QING_Traits.TraitRaritySystem.RarityType.B;
                            sb.AppendLine($"    - {traitName} (degree:{trait.Degree}): {rarity} {(isBTrait ? "✓" : "")}");
                            if (isBTrait)
                            {
                                pawnBTraits++;
                                totalBTraits++;
                            }
                        }
                        sb.AppendLine($"  该殖民者B级特性: {pawnBTraits}");
                    }
                    else
                    {
                        sb.AppendLine($"  无特性数据");
                    }
                }
                else
                {
                    sb.AppendLine($"  ✗ 无效殖民者（被过滤）");
                }
                sb.AppendLine();
            }

            sb.AppendLine("===== 汇总 =====");
            sb.AppendLine($"检查的殖民者总数: {totalPawns}");
            sb.AppendLine($"有效殖民者数量: {validPawns}");
            sb.AppendLine($"B级特性总数: {totalBTraits}");
            sb.AppendLine($"GetBTraitCount返回: {StorytellerUtility_QingMing.GetBTraitCount(map)}");

            Log.Message(sb.ToString());
            Messages.Message("详细B级特性信息已输出到游戏日志（按F12查看）", MessageTypeDefOf.PositiveEvent);
        }

        private void AddSufferingPoints()
        {
            var gameComponent = Current.Game?.GetComponent<GameComponent_QingMing>();
            if (gameComponent == null)
            {
                Messages.Message("未找到青茗游戏组件", MessageTypeDefOf.RejectInput);
                return;
            }

            gameComponent.AddSufferingPoints(2000, "调试工具添加", null, SufferingRecordType.DailyTrait, "通过调试工具添加");
            Messages.Message("已添加2000苦难点", MessageTypeDefOf.PositiveEvent);
        }
    }
}