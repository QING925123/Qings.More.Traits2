using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 工业营养仓配方选择标签页 - 显示配方选择、材料清单和生产进度
    /// </summary>
    public class ITab_NutrientTank_Recipes : ITab
    {
        private static readonly Vector2 WinSize = new(480f, 400f);

        /// <summary>目标营养仓组件</summary>
        private CompIndustrialNutrientTank Tank => SelThing?.TryGetComp<CompIndustrialNutrientTank>();

        public override bool IsVisible => Tank != null;

        public ITab_NutrientTank_Recipes()
        {
            labelKey = "QING_NutrientTank_TabLabel";
            tutorTag = "QING_NutrientTank";
            size = WinSize;
        }

        protected override void FillTab()
        {
            var tank = Tank;
            if (tank == null)
                return;

            var props = tank.Props;
            if (props?.recipes == null)
                return;

            Rect rect = new(10f, 10f, size.x - 20f, size.y - 20f);
            Listing_Standard listing = new();
            listing.Begin(rect);

            // 标题
            Text.Font = GameFont.Medium;
            listing.Label("QING_NutrientTank_TabTitle".Translate());
            Text.Font = GameFont.Small;
            listing.GapLine();
            listing.Gap(6f);

            // 配方选择区域
            listing.Label("QING_NutrientTank_SelectRecipe".Translate());
            listing.Gap(4f);

            for (int i = 0; i < props.recipes.Count; i++)
            {
                var recipe = props.recipes[i];
                bool isSelected = tank.SelectedRecipe == recipe;

                // 配方按钮
                Rect buttonRect = listing.GetRect(32f);
                if (Widgets.ButtonText(buttonRect, recipe.labelKey.Translate()))
                {
                    if (isSelected)
                        tank.ClearRecipe();
                    else
                        tank.SelectRecipe(i);
                }

                // 选中标记
                if (isSelected)
                {
                    Rect checkRect = new(buttonRect.x + buttonRect.width - 24f, buttonRect.y + 4f, 24f, 24f);
                    GUI.color = Color.green;
                    Widgets.Label(checkRect, "✓");
                    GUI.color = Color.white;
                }

                listing.Gap(2f);
            }

            listing.GapLine();
            listing.Gap(6f);

            // 当前配方详情
            var selectedRecipe = tank.SelectedRecipe;
            if (selectedRecipe != null)
            {
                listing.Label("QING_NutrientTank_CurrentRecipe".Translate(selectedRecipe.labelKey.Translate()));
                listing.Gap(4f);

                // 材料清单
                listing.Label("QING_NutrientTank_MaterialsList".Translate());
                listing.Gap(2f);

                if (selectedRecipe.ingredients != null)
                {
                    foreach (var req in selectedRecipe.ingredients)
                    {
                        int stored = tank.GetStoredCount(req.thingDef);
                        ThingDef thingDef = ThingDef.Named(req.thingDef);
                        string itemName = thingDef?.LabelCap ?? req.thingDef;
                        bool satisfied = stored >= req.count;

                        Rect itemRect = listing.GetRect(28f);
                        Widgets.DrawHighlightIfMouseover(itemRect);

                        // 物品图标
                        if (thingDef != null)
                        {
                            Rect iconRect = new(itemRect.x, itemRect.y, 24f, 24f);
                            Widgets.ThingIcon(iconRect, thingDef);
                        }

                        // 物品名称和数量
                        Rect labelRect = new(itemRect.x + 28f, itemRect.y, itemRect.width - 100f, 28f);
                        Widgets.Label(labelRect, $"{itemName}");

                        // 进度显示
                        Rect countRect = new(itemRect.x + itemRect.width - 80f, itemRect.y, 80f, 28f);
                        string countText = satisfied ? "✓" : $"{stored}/{req.count}";
                        GUI.color = satisfied ? Color.green : Color.yellow;
                        Widgets.Label(countRect, countText);
                        GUI.color = Color.white;
                    }
                }

                listing.Gap(6f);

                // 生产状态
                if (tank.IsProducing)
                {
                    float progress = tank.ProgressPercent;
                    float daysLeft = (selectedRecipe.productionDuration * (1f - progress)) / 60000f;

                    listing.Label("QING_NutrientTank_ProductionProgress".Translate(
                        (progress * 100f).ToString("F0") + "%",
                        daysLeft.ToString("F1")));

                    // 进度条
                    Rect barRect = listing.GetRect(24f);
                    Widgets.FillableBar(barRect, progress);
                }
                else if (tank.CheckAllMaterialsReady())
                {
                    listing.Label("QING_NutrientTank_MaterialsReady".Translate());
                }
                else
                {
                    listing.Label("QING_NutrientTank_WaitingMaterials".Translate());
                }
            }
            else
            {
                listing.Label("QING_NutrientTank_NoRecipeSelected".Translate());
            }

            listing.End();
        }
    }
}