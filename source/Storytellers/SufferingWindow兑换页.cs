using RimWorld;
using UnityEngine;
using Verse;
using System.Collections.Generic;
using QING_Traits;

namespace QING_Traits.Storytellers
{
    public partial class SufferingWindow : Window
    {
        #region 兑换页数据结构
        private class ExchangeItem
        {
            public string thingDefName;
            public int count;
            public int sufferingCost;
            public string label;

            public ExchangeItem(string thingDefName, int count, int sufferingCost)
            {
                this.thingDefName = thingDefName;
                this.count = count;
                this.sufferingCost = sufferingCost;
                var def = DefDatabase<ThingDef>.GetNamedSilentFail(thingDefName);
                this.label = def != null ? def.LabelCap : thingDefName;
            }
        }

        private List<ExchangeItem> basicResourcesExchangeItems;
        private List<ExchangeItem> advancedMaterialsExchangeItems;
        private List<ExchangeItem> specialItemsExchangeItems;

        private void InitializeExchangeItems()
        {
            if (basicResourcesExchangeItems == null)
            {
                basicResourcesExchangeItems = new List<ExchangeItem>
                {
                    new ExchangeItem("WoodLog", 50, 90),
                    new ExchangeItem("WoodLog", 100, 180),
                    new ExchangeItem("WoodLog", 300, 540),
                    new ExchangeItem("Steel", 50, 143),
                    new ExchangeItem("Steel", 100, 285),
                    new ExchangeItem("Steel", 300, 855),
                    new ExchangeItem("Silver", 50, 75),
                    new ExchangeItem("Silver", 100, 150),
                    new ExchangeItem("Silver", 300, 450)
                };
            }

            if (advancedMaterialsExchangeItems == null)
            {
                advancedMaterialsExchangeItems = new List<ExchangeItem>
                {
                    new ExchangeItem("ComponentIndustrial", 25, 1200),
                    new ExchangeItem("ComponentIndustrial", 50, 2400),
                    new ExchangeItem("ComponentSpacer", 1, 300),
                    new ExchangeItem("ComponentSpacer", 2, 600),
                    new ExchangeItem("Gold", 50, 750),
                    new ExchangeItem("Gold", 100, 1500),
                    new ExchangeItem("Plasteel", 50, 675),
                    new ExchangeItem("Plasteel", 100, 1350),
                    new ExchangeItem("Uranium", 50, 450),
                    new ExchangeItem("Uranium", 100, 900),
                    new ExchangeItem("Jade", 50, 375),
                    new ExchangeItem("Jade", 100, 750),
                    new ExchangeItem("Neutroamine", 50, 450),
                    new ExchangeItem("Neutroamine", 100, 900)
                };
            }

            if (specialItemsExchangeItems == null)
            {
                specialItemsExchangeItems = new List<ExchangeItem>
                {
                    new ExchangeItem("MechSerumResurrector", 1, 2550),
                    new ExchangeItem("MechSerumHealer", 1, 1950),
                    new ExchangeItem("PsychicAmplifier", 1, 3900),
                    new ExchangeItem("TraitExtractor", 1, 3750),
                    new ExchangeItem("TraitRemover", 1, 2250)
                    
                };
            }
        }
        #endregion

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
                InitializeExchangeItems();

                Widgets.DrawMenuSection(rect);
                Rect innerRect = rect.ContractedBy(10f);

                var component = GameComponent_QingMing.Instance;
                if (component == null)
                {
                    Text.Font = GameFont.Small;
                    Widgets.Label(innerRect, "QING_SufferingWindow_ComponentNotFound".Translate());
                    return;
                }

                int currentSuffering = component.TotalSufferingPoints;

                Text.Font = GameFont.Medium;
                Rect sufferingLabelRect = new Rect(innerRect.x, innerRect.y, innerRect.width, 30f);
                Widgets.Label(sufferingLabelRect, "QING_SufferingWindow_CurrentSuffering".Translate() + ": " + currentSuffering);
                Text.Font = GameFont.Small;

                Rect listRect = new Rect(innerRect.x, sufferingLabelRect.yMax + 10f, innerRect.width, innerRect.height - 40f);
                Widgets.BeginScrollView(listRect, ref contentScrollPosition, new Rect(0f, 0f, innerRect.width - 20f, GetExchangeContentHeight()));

                Listing_Standard listing = new Listing_Standard();
                listing.Begin(new Rect(0f, 0f, innerRect.width - 20f, GetExchangeContentHeight()));

                List<ExchangeItem> currentItems = currentExchangeSubTab switch
                {
                    ExchangeSubTab.BasicResources => basicResourcesExchangeItems,
                    ExchangeSubTab.AdvancedMaterials => advancedMaterialsExchangeItems,
                    ExchangeSubTab.SpecialItems => specialItemsExchangeItems,
                    _ => new List<ExchangeItem>()
                };

                foreach (var item in currentItems)
                {
                    DrawExchangeItem(listing, item, currentSuffering);
                }

                listing.End();
                Widgets.EndScrollView();
            }
            catch (System.Exception ex)
            {
                Log.Error($"[青茗] 绘制兑换页失败: {ex.Message}\n{ex.StackTrace}");
            }
        }

        private float GetExchangeContentHeight()
        {
            InitializeExchangeItems();
            List<ExchangeItem> currentItems = currentExchangeSubTab switch
            {
                ExchangeSubTab.BasicResources => basicResourcesExchangeItems,
                ExchangeSubTab.AdvancedMaterials => advancedMaterialsExchangeItems,
                ExchangeSubTab.SpecialItems => specialItemsExchangeItems,
                _ => new List<ExchangeItem>()
            };
            return currentItems.Count * 60f;
        }

        private void DrawExchangeItem(Listing_Standard listing, ExchangeItem item, int currentSuffering)
        {
            Rect itemRect = listing.GetRect(55f);
            listing.Gap(5f);

            Widgets.DrawMenuSection(itemRect);

            var def = DefDatabase<ThingDef>.GetNamedSilentFail(item.thingDefName);
            if (def == null)
                return;

            Rect iconRect = new Rect(itemRect.x + 5f, itemRect.y + 5f, 45f, 45f);
            Widgets.ThingIcon(iconRect, def);

            Rect labelRect = new Rect(iconRect.xMax + 10f, itemRect.y + 5f, itemRect.width - 160f, 25f);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(labelRect, item.label);

            Rect countRect = new Rect(iconRect.xMax + 10f, itemRect.y + 30f, itemRect.width - 160f, 20f);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(countRect, $"x{item.count}");

            Rect costRect = new Rect(itemRect.xMax - 150f, itemRect.y + 5f, 145f, 20f);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleRight;
            Widgets.Label(costRect, "QING_SufferingWindow_Cost".Translate() + ": " + item.sufferingCost);

            Rect buttonRect = new Rect(itemRect.xMax - 150f, itemRect.y + 30f, 145f, 20f);
            bool canAfford = currentSuffering >= item.sufferingCost;
            
            if (canAfford)
            {
                if (Widgets.ButtonText(buttonRect, "QING_SufferingWindow_Exchange".Translate()))
                {
                    TryExchange(item);
                }
            }
            else
            {
                GUI.color = new Color(0.5f, 0.5f, 0.5f);
                Widgets.ButtonText(buttonRect, "QING_SufferingWindow_NotEnough".Translate());
                GUI.color = Color.white;
            }

            Text.Anchor = TextAnchor.UpperLeft;
        }

        private void TryExchange(ExchangeItem item)
        {
            var component = GameComponent_QingMing.Instance;
            if (component == null)
                return;

            if (component.TotalSufferingPoints < item.sufferingCost)
                return;

            var def = DefDatabase<ThingDef>.GetNamedSilentFail(item.thingDefName);
            if (def == null)
                return;

            var map = Find.CurrentMap;
            if (map == null)
            {
                Messages.Message("QING_SufferingWindow_NoMap".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            var dropSpot = DropCellFinder.TradeDropSpot(map);
            if (dropSpot == IntVec3.Invalid)
            {
                Messages.Message("QING_SufferingWindow_NoDropSpot".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            Thing thing = ThingMaker.MakeThing(def);
            
            int stackLimit = def.stackLimit;
            int remainingCount = item.count;
            
            while (remainingCount > 0)
            {
                int spawnCount = Mathf.Min(remainingCount, stackLimit);
                thing.stackCount = spawnCount;
                DropPodUtility.DropThingsNear(dropSpot, map, new List<Thing> { thing });
                remainingCount -= spawnCount;
            }

            component.AddSufferingPoints(-item.sufferingCost, "QING_Suffering_Exchange".Translate(), null, SufferingRecordType.DailyTrait);

            string message = "QING_SufferingWindow_ExchangeSuccess".Translate(item.label, item.count, item.sufferingCost);
            Messages.Message(message, MessageTypeDefOf.PositiveEvent);
        }
        #endregion
    }
}
