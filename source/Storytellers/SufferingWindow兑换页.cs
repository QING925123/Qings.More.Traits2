using RimWorld;
using UnityEngine;
using Verse;
using System.Collections.Generic;
using QING_Traits;

namespace QING_Traits.Storytellers
{
    public partial class SufferingWindow : Window
    {
        #region 兑换页
        private void DrawExchangeSubSidebar(Rect rect)
        {
            Widgets.DrawMenuSection(rect);

            float y = 10f;
            float buttonHeight = 30f;
            float gap = 5f;
            Rect buttonRect = new Rect(rect.x + 5f, y, rect.width - 10f, buttonHeight);

            DrawSidebarButton(buttonRect, "QING_SufferingWindow_Exchange_SubTab_BasicResources".Translate(), currentExchangeSubTab == ExchangeSubTab.BasicResources, () => currentExchangeSubTab = ExchangeSubTab.BasicResources);
            buttonRect.y += buttonHeight + gap;

            DrawSidebarButton(buttonRect, "QING_SufferingWindow_Exchange_SubTab_AdvancedMaterials".Translate(), currentExchangeSubTab == ExchangeSubTab.AdvancedMaterials, () => currentExchangeSubTab = ExchangeSubTab.AdvancedMaterials);
            buttonRect.y += buttonHeight + gap;

            DrawSidebarButton(buttonRect, "QING_SufferingWindow_Exchange_SubTab_SpecialItems".Translate(), currentExchangeSubTab == ExchangeSubTab.SpecialItems, () => currentExchangeSubTab = ExchangeSubTab.SpecialItems);
        }

        private void DrawExchangeContent(Rect rect)
        {
            try
            {
                Widgets.DrawMenuSection(rect);
                Rect innerRect = rect.ContractedBy(10f);

                Widgets.BeginScrollView(innerRect, ref contentScrollPosition, new Rect(0f, 0f, innerRect.width - 20f, 600f));

                Listing_Standard listing = new Listing_Standard();
                listing.Begin(new Rect(0f, 0f, innerRect.width - 20f, 600f));

                switch (currentExchangeSubTab)
                {
                    case ExchangeSubTab.BasicResources:
                        listing.Label("QING_SufferingWindow_Exchange_BasicResources_Placeholder".Translate());
                        listing.Gap();
                        listing.Label("QING_SufferingWindow_Exchange_BasicResources_Placeholder2".Translate());
                        break;
                    case ExchangeSubTab.AdvancedMaterials:
                        listing.Label("QING_SufferingWindow_Exchange_AdvancedMaterials_Placeholder".Translate());
                        listing.Gap();
                        listing.Label("QING_SufferingWindow_Exchange_AdvancedMaterials_Placeholder2".Translate());
                        break;
                    case ExchangeSubTab.SpecialItems:
                        listing.Label("QING_SufferingWindow_Exchange_SpecialItems_Placeholder".Translate());
                        listing.Gap();
                        listing.Label("QING_SufferingWindow_Exchange_SpecialItems_Placeholder2".Translate());
                        break;
                }

                listing.End();
                Widgets.EndScrollView();
            }
            catch (System.Exception ex)
            {
                Log.Error($"[青茗] 绘制兑换页失败: {ex.Message}\n{ex.StackTrace}");
            }
        }
        #endregion
    }
}
