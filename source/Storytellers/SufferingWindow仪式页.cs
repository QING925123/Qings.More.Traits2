using RimWorld;
using UnityEngine;
using Verse;
using QING_Traits;

namespace QING_Traits.Storytellers
{
    public partial class SufferingWindow : Window
    {
        #region 仪式页
        private void DrawRitualsSubSidebar(Rect rect)
        {
            Widgets.DrawMenuSection(rect);

            float y = 10f;
            float buttonHeight = 30f;
            float gap = 5f;
            Rect buttonRect = new(rect.x + 5f, y, rect.width - 10f, buttonHeight);

            GUI.color = new(1f, 0.8f, 0.8f);
            DrawSidebarButton(buttonRect, "QING_SufferingWindow_Rituals_SubTab_Weather".Translate(), currentRitualsSubTab == RitualsSubTab.WeatherRituals, () => currentRitualsSubTab = RitualsSubTab.WeatherRituals);
            buttonRect.y += buttonHeight + gap;

            DrawSidebarButton(buttonRect, "QING_SufferingWindow_Rituals_SubTab_Trait".Translate(), currentRitualsSubTab == RitualsSubTab.TraitRituals, () => currentRitualsSubTab = RitualsSubTab.TraitRituals);
            buttonRect.y += buttonHeight + gap;

            DrawSidebarButton(buttonRect, "QING_SufferingWindow_Rituals_SubTab_Other".Translate(), currentRitualsSubTab == RitualsSubTab.OtherRituals, () => currentRitualsSubTab = RitualsSubTab.OtherRituals);
            GUI.color = Color.white;
        }

        private void DrawRitualsContent(Rect rect)
        {
            try
            {
                Widgets.DrawMenuSection(rect);
                Rect innerRect = rect.ContractedBy(10f);

                Widgets.BeginScrollView(innerRect, ref contentScrollPosition, new(0f, 0f, innerRect.width - 20f, 600f));

                Listing_Standard listing = new();
                listing.Begin(new(0f, 0f, innerRect.width - 20f, 600f));

                // 检查是否有DLC
                listing.Label("QING_SufferingWindow_Rituals_DLCRequired".Translate());
                listing.Gap();

                switch (currentRitualsSubTab)
                {
                    case RitualsSubTab.WeatherRituals:
                        listing.Label("QING_SufferingWindow_Rituals_Weather_Placeholder".Translate());
                        listing.Gap();
                        listing.Label("QING_SufferingWindow_Rituals_Weather_Placeholder2".Translate());
                        break;
                    case RitualsSubTab.TraitRituals:
                        listing.Label("QING_SufferingWindow_Rituals_Trait_Placeholder".Translate());
                        listing.Gap();
                        listing.Label("QING_SufferingWindow_Rituals_Trait_Placeholder2".Translate());
                        break;
                    case RitualsSubTab.OtherRituals:
                        listing.Label("QING_SufferingWindow_Rituals_Other_Placeholder".Translate());
                        listing.Gap();
                        listing.Label("QING_SufferingWindow_Rituals_Other_Placeholder2".Translate());
                        break;
                }

                listing.End();
                Widgets.EndScrollView();
            }
            catch (System.Exception ex)
            {
                Log.Error($"[青茗] 绘制仪式页失败: {ex.Message}\n{ex.StackTrace}");
            }
        }
        #endregion
    }
}
