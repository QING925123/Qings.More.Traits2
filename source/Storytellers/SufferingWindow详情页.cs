using RimWorld;
using UnityEngine;
using Verse;
using System.Collections.Generic;
using System.Linq;
using QING_Traits.TraitRaritySystem;

namespace QING_Traits.Storytellers
{
    public partial class SufferingWindow : Window
    {
        #region 详情页

        /// <summary>
        /// 格式化带符号的数字
        /// </summary>
        private string FormatSignedNumber(int value)
        {
            return value > 0 ? "+" + value.ToString() : value.ToString();
        }

        /// <summary>
        /// 安全获取字典值
        /// </summary>
        private T GetDictionaryValue<T>(Dictionary<string, T> dict, string key, T defaultValue)
        {
            return dict.TryGetValue(key, out var result) ? result : defaultValue;
        }

        private void DrawDetailsSubSidebar(Rect rect)
        {
            Widgets.DrawMenuSection(rect);

            float y = 10f;
            float buttonHeight = 30f;
            float gap = 5f;
            Rect buttonRect = new(rect.x + 5f, y, rect.width - 10f, buttonHeight);

            DrawSidebarButton(buttonRect, "QING_Suffering_Tab_Overview".Translate(), currentDetailsSubTab == DetailsSubTab.Overview, () => currentDetailsSubTab = DetailsSubTab.Overview);
            buttonRect.y += buttonHeight + gap;

            DrawSidebarButton(buttonRect, "QING_Suffering_Tab_DailyOutput".Translate(), currentDetailsSubTab == DetailsSubTab.DailyOutput, () => currentDetailsSubTab = DetailsSubTab.DailyOutput);
            buttonRect.y += buttonHeight + gap;

            DrawSidebarButton(buttonRect, "QING_Suffering_Tab_RecentIncome".Translate(), currentDetailsSubTab == DetailsSubTab.RecentIncome, () => currentDetailsSubTab = DetailsSubTab.RecentIncome);
        }

        private void DrawDetailsContent(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            Rect innerRect = rect.ContractedBy(10f);

            // 获取游戏组件
            var gameComponent = GameComponent_QingMing.Instance;
            if (gameComponent == null)
            {
                Widgets.Label(innerRect, "QING_Suffering_ComponentNotFound".Translate());
                return;
            }

            // 获取当前地图
            Map currentMap = Find.CurrentMap;
            if (currentMap == null)
            {
                Widgets.Label(innerRect, "QING_Suffering_NoMap".Translate());
                return;
            }

            try
            {
                switch (currentDetailsSubTab)
                {
                    case DetailsSubTab.Overview:
                        DrawOverviewTab(innerRect, gameComponent, currentMap);
                        break;
                    case DetailsSubTab.DailyOutput:
                        DrawDailyOutputTab(innerRect, gameComponent);
                        break;
                    case DetailsSubTab.RecentIncome:
                        DrawRecentIncomeTab(innerRect, gameComponent);
                        break;
                }
            }
            catch (System.Exception ex)
            {
                Text.Font = GameFont.Small;
                Widgets.Label(innerRect, "QING_Suffering_Error".Translate() + ": " + ex.Message);
            }
        }

        /// <summary>
        /// 绘制概览标签页
        /// </summary>
        private void DrawOverviewTab(Rect rect, GameComponent_QingMing component, Map currentMap)
        {
            float contentHeight = CalculateOverviewContentHeight(component);
            Rect scrollRect = new(0f, 0f, rect.width - 20f, contentHeight);
            Rect viewRect = new(rect.x, rect.y, rect.width, rect.height);

            Widgets.BeginScrollView(viewRect, ref overviewScrollPosition, scrollRect);

            float curY = DrawBasicStats(new(0f, 0f, scrollRect.width, 180f), component, currentMap);
            curY += 15f;

            // 特性数量统计
            curY = DrawTraitLevelStats(new(0f, curY, scrollRect.width, 600f), component);
            curY += 15f;

            // 获取规则说明
            DrawAcquisitionRules(new(0f, curY, scrollRect.width, 500f));

            Widgets.EndScrollView();
        }

        private float CalculateOverviewContentHeight(GameComponent_QingMing component)
        {
            float height = 150f + 15f + 600f + 15f + 800f;
            return height;
        }

        private float DrawBasicStats(Rect rect, GameComponent_QingMing component, Map currentMap)
        {
            Widgets.DrawMenuSection(rect);

            Text.Font = GameFont.Medium;
            Rect titleRect = new(rect.x + 10f, rect.y + 10f, rect.width - 20f, 30f);
            Widgets.Label(titleRect, "QING_Suffering_Overview_Title".Translate());
            Text.Font = GameFont.Small;

            float y = rect.y + 50f;
            float x = rect.x + 10f;
            float colWidth = (rect.width - 40f) / 2f;

            DrawStatValue(new(x, y, colWidth, 25f), "QING_Suffering_TotalPoints".Translate(), component.TotalSufferingPoints.ToString());
            DrawStatValue(new(x + colWidth + 20f, y, colWidth, 25f), "QING_Suffering_DailyOutput".Translate(), component.DailySufferingOutput.Sum(kv => kv.Value).ToString());

            y += 30f;
            DrawStatValue(new(x, y, colWidth, 25f), "QING_Suffering_DifficultyLevel".Translate(), component.GetFormattedDifficultyLevel());

            DrawStatValue(new(x, y + 30f, colWidth, 25f), "QING_Suffering_ThreatFactor".Translate(), (StorytellerUtility_QingMing.GetThreatPointsFactor(component.ThreatLevel, currentMap) * 100f).ToString("F0") + "%");

            return rect.height;
        }

        private float DrawTraitLevelStats(Rect rect, GameComponent_QingMing component)
        {
            Widgets.DrawMenuSection(rect);

            Text.Font = GameFont.Medium;
            Rect titleRect = new(rect.x + 10f, rect.y + 10f, rect.width - 120f, 30f);
            Widgets.Label(titleRect, "QING_Suffering_TraitCountStats_Title".Translate());
            Text.Font = GameFont.Small;

            // 立即统计按钮
            Rect buttonRect = new(rect.x + rect.width - 110f, rect.y + 10f, 100f, 30f);
            if (Widgets.ButtonText(buttonRect, "QING_Suffering_RefreshNow".Translate()))
            {
                component.ForceUpdateTraitCount();
            }

            float y = rect.y + 50f;
            float x = rect.x + 10f;
            float width = rect.width - 20f;

            // 绘制表头
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = new Color(0.8f, 0.8f, 0.8f);
            
            // 表头背景
            Rect headerBgRect = new(x, y, width, 26f);
            GUI.color = new Color(0.3f, 0.3f, 0.3f);
            Widgets.DrawBoxSolid(headerBgRect, GUI.color);
            GUI.color = new Color(0.8f, 0.8f, 0.8f);
            
            // 表头文字
            Widgets.Label(new Rect(x + 5f, y + 4f, 100f, 18f), "特性");
            Widgets.Label(new Rect(x + 110f, y + 4f, 50f, 18f), "数量");
            Widgets.Label(new Rect(x + 165f, y + 4f, 50f, 18f), "加成");
            
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            
            y += 26f;

            var traitCountByRarity = component.GetTraitCountByRarity();
            var dailyOutputByRarity = component.GetDailyOutputByRarity();

            if (traitCountByRarity == null || dailyOutputByRarity == null)
            {
                Widgets.Label(new(x, y, width, 25f), "QING_Suffering_NoData".Translate());
                return rect.height;
            }

            int totalDailyChange = 0;
            int totalTraitCount = 0;

            var rarities = new[] { "B", "N", "R", "SR", "SSR", "UR" };
            foreach (var rarity in rarities)
            {
                int count = GetDictionaryValue(traitCountByRarity, rarity, 0);
                int output = GetDictionaryValue(dailyOutputByRarity, rarity, 0);
                totalDailyChange += output;
                totalTraitCount += count;

                if (count > 0 || output != 0)
                {
                    RarityType rarityType = GetRarityTypeFromString(rarity);
                    TraitRarityDef rarityDef = null;
                    Color rarityColor = Color.white;

                    try
                    {
                        rarityDef = TraitRarityDefCache.GetRarityDef(rarityType);
                        if (rarityDef != null)
                        {
                            rarityColor = rarityDef.GetColor();
                        }
                    }
                    catch
                    {
                        rarityColor = Color.white;
                    }

                    string outputStr = FormatSignedNumber(output);
                    Color outputColor = output > 0 ? Color.green : (output < 0 ? Color.red : Color.white);

                    Rect nameRect = new(x + 5f, y, 100f, 30f);
                    Rect countRect = new(x + 110f, y, 50f, 30f);
                    Rect outputRect = new(x + 165f, y, 50f, 30f);

                    // 设置垂直居中对齐
                    Text.Anchor = TextAnchor.MiddleLeft;
                    
                    GUI.color = rarityColor;
                    Widgets.Label(nameRect, ("QING_Suffering_Rarity_" + rarity).Translate());
                    GUI.color = Color.white;

                    Widgets.Label(countRect, count.ToString() + "个");
                    Text.Anchor = TextAnchor.MiddleRight;
                    GUI.color = outputColor;
                    Widgets.Label(outputRect, outputStr);
                    GUI.color = Color.white;
                    Text.Anchor = TextAnchor.UpperLeft;

                    y += 30f;
                }
            }

            y += 10f;
            string totalStr = FormatSignedNumber(totalDailyChange);
            Color totalColor = Color.white;
            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = totalColor;
            Widgets.Label(new Rect(x, y, width, 30f), "QING_Suffering_TotalDailyChange".Translate(totalStr, totalTraitCount));
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;

            return rect.height;
        }

        private RarityType GetRarityTypeFromString(string rarity)
        {
            return rarity switch
            {
                "B" => RarityType.B,
                "N" => RarityType.N,
                "R" => RarityType.R,
                "SR" => RarityType.SR,
                "SSR" => RarityType.SSR,
                "UR" => RarityType.UR,
                _ => RarityType.N
            };
        }

        /// <summary>
        /// 绘制获取规则说明
        /// </summary>
        private float DrawAcquisitionRules(Rect rect)
        {
            Widgets.DrawMenuSection(rect);

            Text.Font = GameFont.Medium;
            Rect titleRect = new(rect.x + 10f, rect.y + 10f, rect.width - 20f, 30f);
            Widgets.Label(titleRect, "QING_Suffering_DetailedRules_Title".Translate());
            Text.Font = GameFont.Small;

            // 计算内容高度
            float contentHeight = 800f;

            // 创建滚动区域
            Rect scrollOutRect = new(rect.x + 10f, rect.y + 50f, rect.width - 20f, rect.height - 60f);
            Rect scrollRect = new(0f, 0f, scrollOutRect.width, contentHeight);

            Widgets.BeginScrollView(scrollOutRect, ref acquisitionRulesScrollPosition, scrollRect);

            float y = 0f;
            float x = 0f;
            float width = scrollRect.width;

            // 特性每日产出规则
            Widgets.Label(new(x, y, width, 22f), "QING_Suffering_AcquisitionRules_Daily_Title".Translate());
            y += 24f;
            Widgets.Label(new Rect(x + 20f, y, width - 40f, 20f), "• " + "QING_Suffering_DetailedRules_B".Translate());
            y += 22f;
            Widgets.Label(new Rect(x + 20f, y, width - 40f, 20f), "• " + "QING_Suffering_DetailedRules_N".Translate());
            y += 22f;
            Widgets.Label(new Rect(x + 20f, y, width - 40f, 20f), "• " + "QING_Suffering_DetailedRules_R".Translate());
            y += 22f;
            Widgets.Label(new Rect(x + 20f, y, width - 40f, 20f), "• " + "QING_Suffering_DetailedRules_SR".Translate());
            y += 22f;
            Widgets.Label(new Rect(x + 20f, y, width - 40f, 20f), "• " + "QING_Suffering_DetailedRules_SSR".Translate());
            y += 22f;
            Widgets.Label(new Rect(x + 20f, y, width - 40f, 20f), "• " + "QING_Suffering_DetailedRules_UR".Translate());
            y += 24f;

            // 事件获取列表
            Widgets.Label(new Rect(x, y, width, 22f), "QING_Suffering_AcquisitionRules_Events_Title".Translate());
            y += 24f;

            Widgets.Label(new Rect(x + 20f, y, width - 40f, 20f), "• " + "QING_Suffering_AcquisitionRules_Injury".Translate());
            y += 22f;
            Widgets.Label(new Rect(x + 20f, y, width - 40f, 20f), "• " + "QING_Suffering_AcquisitionRules_Death".Translate());
            y += 22f;
            Widgets.Label(new Rect(x + 20f, y, width - 40f, 20f), "• " + "QING_Suffering_AcquisitionRules_FamilyLoss".Translate());
            y += 22f;
            Widgets.Label(new Rect(x + 20f, y, width - 40f, 20f), "• " + "QING_Suffering_AcquisitionRules_Illness".Translate());
            y += 22f;
            Widgets.Label(new Rect(x + 20f, y, width - 40f, 20f), "• " + "QING_Suffering_AcquisitionRules_BuildingDestroyed".Translate());
            y += 22f;
            Widgets.Label(new Rect(x + 20f, y, width - 40f, 20f), "• " + "QING_Suffering_AcquisitionRules_MechCluster".Translate());
            y += 22f;
            Widgets.Label(new Rect(x + 20f, y, width - 40f, 20f), "• " + "QING_Suffering_AcquisitionRules_AnimalDeath".Translate());
            y += 22f;
            Widgets.Label(new Rect(x + 20f, y, width - 40f, 20f), "• " + "QING_Suffering_AcquisitionRules_AnimalSick".Translate());
            y += 22f;
            Widgets.Label(new Rect(x + 20f, y, width - 40f, 20f), "• " + "QING_Suffering_AcquisitionRules_Raid".Translate());
            y += 22f;

           
            Widgets.Label(new Rect(x + 20f, y, width - 40f, 20f), "• " + "QING_Suffering_AcquisitionRules_Airstrike".Translate());
            y += 22f;
            Widgets.Label(new Rect(x + 20f, y, width - 40f, 20f), "• " + "QING_Suffering_AcquisitionRules_RiskyGambleFailed".Translate());
            y += 22f;
            Widgets.Label(new Rect(x + 20f, y, width - 40f, 20f), "• " + "QING_Suffering_AcquisitionRules_ThreatLevelIncrease".Translate());
            y += 22f;
            Widgets.Label(new Rect(x + 20f, y, width - 40f, 20f), "• " + "QING_Suffering_AcquisitionRules_RewardRefused".Translate());
            y += 22f;
            Widgets.Label(new Rect(x + 20f, y, width - 40f, 20f), "• " + "QING_Suffering_AcquisitionRules_NewBTrait".Translate());

            Widgets.EndScrollView();

            return rect.height;
        }

        private void DrawDailyOutputTab(Rect rect, GameComponent_QingMing component)
        {
            var pawnDetails = component.GetPawnDailyTraitDetails();
            if (pawnDetails == null)
            {
                Widgets.Label(rect, "QING_Suffering_NoData".Translate());
                return;
            }

            float contentHeight = CalculateDailyOutputContentHeight(pawnDetails);
            Rect scrollRect = new(0f, 0f, rect.width - 20f, contentHeight);
            Rect viewRect = new(rect.x, rect.y, rect.width, rect.height);

            Widgets.BeginScrollView(viewRect, ref dailyOutputScrollPosition, scrollRect);

            float curY = 0f;

            // 标题和说明
            Text.Font = GameFont.Medium;
            Widgets.Label(new(0f, curY, scrollRect.width, 30f), "QING_Suffering_DailyOutput_Title".Translate());
            Text.Font = GameFont.Small;
            Widgets.Label(new(0f, curY + 35f, scrollRect.width, 25f), "QING_Suffering_DailyOutput_Desc".Translate());
            
            // 倒计时显示
            int ticksUntilNext = component.TicksUntilNextDailyCalculation;
            int hoursUntilNext = ticksUntilNext / 2500;
            int minutesUntilNext = (ticksUntilNext % 2500) / 41;
            string countdownText = $"下次结算：{hoursUntilNext}小时{minutesUntilNext}分钟";
            Widgets.Label(new(0f, curY + 60f, scrollRect.width, 25f), countdownText);
            
            curY += 95f;

            // 按殖民者列出特性贡献
            foreach (var pawnDetail in pawnDetails)
            {
                if (pawnDetail == null || pawnDetail.pawn == null || pawnDetail.pawn.Destroyed)
                    continue;

                if (pawnDetail.traitContributions == null)
                    continue;

                // 殖民者信息
                Rect pawnRect = new(0f, curY, scrollRect.width, 50f);
                Widgets.DrawMenuSection(pawnRect);

                // 头像
                Rect avatarRect = new(5f, curY + 5f, 40f, 40f);
                Widgets.ThingIcon(avatarRect, pawnDetail.pawn);

                // 名称
                Text.Font = GameFont.Medium;
                Rect nameRect = new(55f, curY + 10f, scrollRect.width - 100f, 30f);
                Widgets.Label(nameRect, pawnDetail.pawn.LabelShort);
                Text.Font = GameFont.Small;

                // 总贡献
                string totalStr = FormatSignedNumber(pawnDetail.totalContribution);
                Rect totalRect = new(scrollRect.width - 80f, curY + 12f, 70f, 26f);
                Text.Anchor = TextAnchor.MiddleRight;
                Widgets.Label(totalRect, totalStr);
                Text.Anchor = TextAnchor.UpperLeft;

                curY += 55f;

                // 特性明细
                if (pawnDetail.traitContributions.Count > 0)
                {
                    // 直接显示每个特性的详细贡献
                    foreach (var tc in pawnDetail.traitContributions)
                    {
                        if (tc == null)
                            continue;

                        string tcStr = FormatSignedNumber(tc.contribution);
                        Widgets.Label(new Rect(55f, curY, scrollRect.width - 170f, 20f), $"• {tc.traitName} ({tc.rarity})");
                        Text.Anchor = TextAnchor.MiddleRight;
                        Widgets.Label(new Rect(scrollRect.width - 80f, curY, 70f, 20f), tcStr);
                        Text.Anchor = TextAnchor.UpperLeft;
                        curY += 20f;
                    }
                }
                curY += 10f;
            }

            Widgets.EndScrollView();
        }

        private float CalculateDailyOutputContentHeight(List<PawnDailyTraitDetail> pawnDetails)
        {
            float height = 70f;
            foreach (var pawnDetail in pawnDetails)
            {
                if (pawnDetail == null || pawnDetail.pawn == null || pawnDetail.pawn.Destroyed)
                    continue;

                height += 55f;
                if (pawnDetail.traitContributions != null && pawnDetail.traitContributions.Count > 0)
                {
                    height += pawnDetail.traitContributions.Count * 20f;
                }
                height += 10f;
            }
            return height;
        }

        private void DrawRecentIncomeTab(Rect rect, GameComponent_QingMing component)
        {
            var recordsByType = component.GetRecordsByType();
            if (recordsByType == null)
            {
                Widgets.Label(rect, "QING_Suffering_NoData".Translate());
                return;
            }

            float contentHeight = CalculateRecentIncomeContentHeight(recordsByType);
            Rect scrollRect = new(0f, 0f, rect.width - 20f, contentHeight);
            Rect viewRect = new(rect.x, rect.y, rect.width, rect.height);

            Widgets.BeginScrollView(viewRect, ref recentIncomeScrollPosition, scrollRect);

            float curY = 0f;

            // 标题
            Text.Font = GameFont.Medium;
            Widgets.Label(new(0f, curY, scrollRect.width, 30f), "QING_Suffering_Overview_Changes".Translate());
            Text.Font = GameFont.Small;
            curY += 50f;

            float x = 0f;
            float width = scrollRect.width;

            foreach (SufferingRecordType type in System.Enum.GetValues(typeof(SufferingRecordType)))
            {
                // 过滤掉每日特性类型，避免重复计算
                if (type == SufferingRecordType.DailyTrait)
                    continue;

                if (!recordsByType.ContainsKey(type) || recordsByType[type] == null || recordsByType[type].Count == 0)
                    continue;

                int total = recordsByType[type].Sum(r => r.amount);
                string typeLabel = GetRecordTypeLabel(type);
                string amountStr = FormatSignedNumber(total);

                // 折叠/展开按钮
                Rect foldRect = new(x, curY, 20f, 25f);
                bool isExpanded = expandedRecordTypes.ContainsKey(type) && expandedRecordTypes[type];
                if (Widgets.ButtonImage(foldRect, isExpanded ? TexButton.Collapse : TexButton.Reveal))
                {
                    expandedRecordTypes[type] = !isExpanded;
                }

                // 类型标题和总数
                Rect typeRect = new(x + 25f, curY, width - 25f - 80f, 25f);
                Widgets.Label(typeRect, typeLabel);
                Rect totalRect = new(x + width - 80f, curY, 80f, 25f);
                Text.Anchor = TextAnchor.MiddleRight;
                Widgets.Label(totalRect, amountStr);
                Text.Anchor = TextAnchor.UpperLeft;

                curY += 28f;

                // 展开显示详细记录
                if (isExpanded)
                {
                    foreach (var record in recordsByType[type])
                    {
                        if (record == null)
                            continue;

                        string timeStr = GetTimeString(record.tick);
                        string recordAmount = record.amount > 0 ? "+" + record.amount.ToString() : record.amount.ToString();
                        string pawnStr = record.relatedPawn != null ? record.relatedPawn.LabelShort : "";
                        string fullText = $"  {timeStr}: {recordAmount} - {record.reason}";
                        if (!string.IsNullOrEmpty(pawnStr))
                        {
                            fullText += $" ({pawnStr})";
                        }
                        if (!string.IsNullOrEmpty(record.detailedReason))
                        {
                            fullText += $" [{record.detailedReason}]";
                        }

                        Widgets.Label(new Rect(x + 25f, curY, width - 25f, 22f), fullText);
                        curY += 22f;
                    }
                    curY += 5f;
                }
            }

            Widgets.EndScrollView();
        }

        private float CalculateRecentIncomeContentHeight(Dictionary<SufferingRecordType, List<SufferingPointRecord>> recordsByType)
        {
            float height = 50f;
            foreach (SufferingRecordType type in System.Enum.GetValues(typeof(SufferingRecordType)))
            {
                if (!recordsByType.ContainsKey(type) || recordsByType[type].Count == 0)
                    continue;

                height += 28f;
                bool isExpanded = expandedRecordTypes.ContainsKey(type) && expandedRecordTypes[type];
                if (isExpanded)
                {
                    height += recordsByType[type].Count * 22f;
                    height += 5f;
                }
            }
            float minHeight = 100f;
            return height > minHeight ? height : minHeight;
        }
        #endregion
    }
}
