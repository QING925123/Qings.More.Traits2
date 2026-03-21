using RimWorld;
using UnityEngine;
using Verse;
using System.Collections.Generic;

namespace QING_Traits.Storytellers
{
    public partial class SufferingWindow : Window
    {
        // 主标签页枚举
        private enum MainTab
        {
            Details,
            Exchange,
            Challenges,
            Events,
            Rituals
        }

        // 详情页的子标签页
        private enum DetailsSubTab
        {
            Overview,
            DailyOutput,
            RecentIncome
        }

        // 兑换页的子标签页
        private enum ExchangeSubTab
        {
            BasicResources,
            AdvancedMaterials,
            SpecialItems
        }

        // 挑战页的子标签页
        private enum ChallengesSubTab
        {
            DailyChallenges,
            WeeklyChallenges,
            SpecialChallenges
        }

        // 事件页的子标签页
        private enum EventsSubTab
        {
            BuffEvents,
            SpecialEvents,
            StoryEvents
        }

        // 仪式页的子标签页
        private enum RitualsSubTab
        {
            WeatherRituals,
            TraitRituals,
            OtherRituals
        }

        // 当前选中的主标签
        private MainTab currentMainTab = MainTab.Details;

        // 各主标签页的当前子标签
        private DetailsSubTab currentDetailsSubTab = DetailsSubTab.Overview;
        private ExchangeSubTab currentExchangeSubTab = ExchangeSubTab.BasicResources;
        private ChallengesSubTab currentChallengesSubTab = ChallengesSubTab.DailyChallenges;
        private EventsSubTab currentEventsSubTab = EventsSubTab.BuffEvents;
        private RitualsSubTab currentRitualsSubTab = RitualsSubTab.WeatherRituals;

        // 滚动位置
        private Vector2 overviewScrollPosition = Vector2.zero;
        private Vector2 dailyOutputScrollPosition = Vector2.zero;
        private Vector2 recentIncomeScrollPosition = Vector2.zero;
        private Vector2 contentScrollPosition = Vector2.zero;
        private Vector2 acquisitionRulesScrollPosition = Vector2.zero;

        // 展开记录类型
        private readonly Dictionary<SufferingRecordType, bool> expandedRecordTypes = [];

        public override Vector2 InitialSize
        {
            get
            {
                return new(900f, 650f);
            }
        }

        public SufferingWindow()
        {
            try
            {
                doCloseButton = false;
                doCloseX = true;
                forcePause = false;
                absorbInputAroundWindow = true;
            }
            catch (System.Exception ex)
            {
                Log.Error($"[青茗] 窗口初始化失败: {ex.Message}\n{ex.StackTrace}");
            }
        }

        public override void DoWindowContents(Rect inRect)
        {
            try
            {
                // 绘制主侧边栏和主内容区
                Rect sidebarRect = new(inRect.x, inRect.y, 180f, inRect.height);
                Rect mainContentRect = new(sidebarRect.xMax + 5f, inRect.y, inRect.width - sidebarRect.width - 5f, inRect.height);

                // 绘制主侧边栏
                DrawMainSidebar(sidebarRect);

                // 绘制主内容区（包含子侧边栏和内容）
                DrawMainContent(mainContentRect);
            }
            catch (System.Exception ex)
            {
                Log.Error($"[青茗] 窗口绘制失败: {ex.Message}\n{ex.StackTrace}");
                Text.Font = GameFont.Small;
                Widgets.Label(inRect, "窗口绘制出错，请查看日志");
            }
        }

        /// <summary>
        /// 绘制主侧边栏
        /// </summary>
        private void DrawMainSidebar(Rect rect)
        {
            try
            {
                Widgets.DrawMenuSection(rect);

                // 标题
                Rect titleRect = new(rect.x + 10f, rect.y + 10f, rect.width - 20f, 30f);
                Text.Font = GameFont.Medium;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(titleRect, "QING_SufferingWindow_Title".Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;

                // 分隔线
                Widgets.DrawLineHorizontal(rect.x + 5f, titleRect.yMax + 5f, rect.width - 10f);

                // 按钮区域
                float y = titleRect.yMax + 15f;
                float buttonHeight = 30f;
                float gap = 5f;
                Rect buttonRect = new(rect.x + 5f, y, rect.width - 10f, buttonHeight);

                // 苦难详情
                DrawSidebarButton(buttonRect, "QING_SufferingWindow_MainTab_Details".Translate(), currentMainTab == MainTab.Details, () => currentMainTab = MainTab.Details);
                buttonRect.y += buttonHeight + gap;

                // 物资兑换
                DrawSidebarButton(buttonRect, "QING_SufferingWindow_MainTab_Exchange".Translate(), currentMainTab == MainTab.Exchange, () => currentMainTab = MainTab.Exchange);
                buttonRect.y += buttonHeight + gap;

                // 苦难挑战
                DrawSidebarButton(buttonRect, "QING_SufferingWindow_MainTab_Challenges".Translate(), currentMainTab == MainTab.Challenges, () => currentMainTab = MainTab.Challenges);
                buttonRect.y += buttonHeight + gap;

                // 苦难事件
                DrawSidebarButton(buttonRect, "QING_SufferingWindow_MainTab_Events".Translate(), currentMainTab == MainTab.Events, () => currentMainTab = MainTab.Events);
                buttonRect.y += buttonHeight + gap;

                // 异象仪式
                GUI.color = new Color(1f, 0.8f, 0.8f);
                DrawSidebarButton(buttonRect, "QING_SufferingWindow_MainTab_Rituals".Translate(), currentMainTab == MainTab.Rituals, () => currentMainTab = MainTab.Rituals);
                GUI.color = Color.white;
            }
            catch (System.Exception ex)
            {
                Log.Error($"[青茗] 绘制主侧边栏失败: {ex.Message}\n{ex.StackTrace}");
            }
        }

        /// <summary>
        /// 绘制侧边栏按钮
        /// </summary>
        private void DrawSidebarButton(Rect rect, string label, bool isActive, System.Action onClick)
        {
            if (isActive)
            {
                Widgets.DrawBoxSolid(rect, new Color(0.3f, 0.15f, 0.15f));
            }

            if (Widgets.ButtonInvisible(rect))
            {
                onClick();
            }

            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(rect, label);
            Text.Anchor = TextAnchor.UpperLeft;
        }

        /// <summary>
        /// 绘制主内容区
        /// </summary>
        private void DrawMainContent(Rect rect)
        {
            try
            {
                // 子侧边栏宽度
                float subSidebarWidth = 150f;

                Rect subSidebarRect = new(rect.x, rect.y, subSidebarWidth, rect.height);
                Rect contentRect = new(subSidebarRect.xMax + 5f, rect.y, rect.width - subSidebarWidth - 5f, rect.height);

                // 根据当前主标签绘制对应的子侧边栏和内容
                switch (currentMainTab)
                {
                    case MainTab.Details:
                        DrawDetailsSubSidebar(subSidebarRect);
                        DrawDetailsContent(contentRect);
                        break;
                    case MainTab.Exchange:
                        DrawExchangeSubSidebar(subSidebarRect);
                        DrawExchangeContent(contentRect);
                        break;
                    case MainTab.Challenges:
                        DrawChallengesSubSidebar(subSidebarRect);
                        DrawChallengesContent(contentRect);
                        break;
                    case MainTab.Events:
                        DrawEventsSubSidebar(subSidebarRect);
                        DrawEventsContent(contentRect);
                        break;
                    case MainTab.Rituals:
                        DrawRitualsSubSidebar(subSidebarRect);
                        DrawRitualsContent(contentRect);
                        break;
                }
            }
            catch (System.Exception ex)
            {
                Log.Error($"[青茗] 绘制主内容区失败: {ex.Message}\n{ex.StackTrace}");
                Text.Font = GameFont.Small;
                Widgets.Label(rect, "内容区绘制出错，请查看日志");
            }
        }
    }
}
