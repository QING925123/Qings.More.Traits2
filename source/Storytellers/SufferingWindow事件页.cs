using RimWorld;
using UnityEngine;
using Verse;
using System.Collections.Generic;
using QING_Traits;

namespace QING_Traits.Storytellers
{
    public partial class SufferingWindow : Window
    {
        #region 事件页
        private void DrawEventsSubSidebar(Rect rect)
        {
            Widgets.DrawMenuSection(rect);

            float y = 10f;
            float buttonHeight = 30f;
            float gap = 5f;
            Rect buttonRect = new Rect(rect.x + 5f, y, rect.width - 10f, buttonHeight);

            DrawSidebarButton(buttonRect, "QING_SufferingWindow_Events_SubTab_Buff".Translate(), currentEventsSubTab == EventsSubTab.BuffEvents, () => currentEventsSubTab = EventsSubTab.BuffEvents);
            buttonRect.y += buttonHeight + gap;

            DrawSidebarButton(buttonRect, "QING_SufferingWindow_Events_SubTab_Special".Translate(), currentEventsSubTab == EventsSubTab.SpecialEvents, () => currentEventsSubTab = EventsSubTab.SpecialEvents);
            buttonRect.y += buttonHeight + gap;

            DrawSidebarButton(buttonRect, "QING_SufferingWindow_Events_SubTab_Story".Translate(), currentEventsSubTab == EventsSubTab.StoryEvents, () => currentEventsSubTab = EventsSubTab.StoryEvents);
        }

        private void DrawEventsContent(Rect rect)
        {
            try
            {
                Widgets.DrawMenuSection(rect);
                Rect innerRect = rect.ContractedBy(10f);

                Widgets.BeginScrollView(innerRect, ref contentScrollPosition, new Rect(0f, 0f, innerRect.width - 20f, 600f));

                Listing_Standard listing = new Listing_Standard();
                listing.Begin(new Rect(0f, 0f, innerRect.width - 20f, 600f));

                switch (currentEventsSubTab)
                {
                    case EventsSubTab.BuffEvents:
                        listing.Label("QING_SufferingWindow_Events_Buff_Placeholder".Translate());
                        listing.Gap();
                        listing.Label("QING_SufferingWindow_Events_Buff_Placeholder2".Translate());
                        break;
                    case EventsSubTab.SpecialEvents:
                        listing.Label("QING_SufferingWindow_Events_Special_Placeholder".Translate());
                        listing.Gap();
                        listing.Label("QING_SufferingWindow_Events_Special_Placeholder2".Translate());
                        break;
                    case EventsSubTab.StoryEvents:
                        listing.Label("QING_SufferingWindow_Events_Story_Placeholder".Translate());
                        listing.Gap();
                        listing.Label("QING_SufferingWindow_Events_Story_Placeholder2".Translate());
                        break;
                }

                listing.End();
                Widgets.EndScrollView();
            }
            catch (System.Exception ex)
            {
                Log.Error($"[青茗] 绘制事件页失败: {ex.Message}\n{ex.StackTrace}");
            }
        }
        #endregion
    }
}
