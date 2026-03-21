using RimWorld;
using UnityEngine;
using Verse;
using System.Collections.Generic;
using QING_Traits;

namespace QING_Traits.Storytellers
{
    public partial class SufferingWindow : Window
    {
        #region 挑战页
        private void DrawChallengesSubSidebar(Rect rect)
        {
            Widgets.DrawMenuSection(rect);

            float y = 10f;
            float buttonHeight = 30f;
            float gap = 5f;
            Rect buttonRect = new Rect(rect.x + 5f, y, rect.width - 10f, buttonHeight);

            DrawSidebarButton(buttonRect, "QING_SufferingWindow_Challenges_SubTab_Daily".Translate(), currentChallengesSubTab == ChallengesSubTab.DailyChallenges, () => currentChallengesSubTab = ChallengesSubTab.DailyChallenges);
            buttonRect.y += buttonHeight + gap;

            DrawSidebarButton(buttonRect, "QING_SufferingWindow_Challenges_SubTab_Weekly".Translate(), currentChallengesSubTab == ChallengesSubTab.WeeklyChallenges, () => currentChallengesSubTab = ChallengesSubTab.WeeklyChallenges);
            buttonRect.y += buttonHeight + gap;

            DrawSidebarButton(buttonRect, "QING_SufferingWindow_Challenges_SubTab_Special".Translate(), currentChallengesSubTab == ChallengesSubTab.SpecialChallenges, () => currentChallengesSubTab = ChallengesSubTab.SpecialChallenges);
        }

        private void DrawChallengesContent(Rect rect)
        {
            try
            {
                Widgets.DrawMenuSection(rect);
                Rect innerRect = rect.ContractedBy(10f);

                Widgets.BeginScrollView(innerRect, ref contentScrollPosition, new Rect(0f, 0f, innerRect.width - 20f, 600f));

                Listing_Standard listing = new Listing_Standard();
                listing.Begin(new Rect(0f, 0f, innerRect.width - 20f, 600f));

                switch (currentChallengesSubTab)
                {
                    case ChallengesSubTab.DailyChallenges:
                        listing.Label("QING_SufferingWindow_Challenges_Daily_Placeholder".Translate());
                        listing.Gap();
                        listing.Label("QING_SufferingWindow_Challenges_Daily_Placeholder2".Translate());
                        break;
                    case ChallengesSubTab.WeeklyChallenges:
                        listing.Label("QING_SufferingWindow_Challenges_Weekly_Placeholder".Translate());
                        listing.Gap();
                        listing.Label("QING_SufferingWindow_Challenges_Weekly_Placeholder2".Translate());
                        break;
                    case ChallengesSubTab.SpecialChallenges:
                        listing.Label("QING_SufferingWindow_Challenges_Special_Placeholder".Translate());
                        listing.Gap();
                        listing.Label("QING_SufferingWindow_Challenges_Special_Placeholder2".Translate());
                        break;
                }

                listing.End();
                Widgets.EndScrollView();
            }
            catch (System.Exception ex)
            {
                Log.Error($"[青茗] 绘制挑战页失败: {ex.Message}\n{ex.StackTrace}");
            }
        }
        #endregion
    }
}
