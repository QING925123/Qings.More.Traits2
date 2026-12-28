#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.EventSystem;

/// <summary>配方每产出一堆物品判断一次。原料取自实际配方输入，成品品质在其他普通后置补丁处理后读取。</summary>
public sealed class CraftResultFilter
{
    public RecipeDef? recipeDef;
    public ThingDef? productDef;
    public ThingDef? madeFrom;
    public ThingCategoryDef? productCategory;
    public List<ThingDef>? ingredients;
    public QualityCategory? minQuality, maxQuality;
    public float minMarketValue;
    public int minStackCount = 1;
    public bool countItems;

    internal bool Valid => minStackCount > 0 && float.IsFinite(minMarketValue) && minMarketValue >= 0
        && !(minQuality > maxQuality) && (ingredients == null || ingredients.Count > 0 && !ingredients.Contains(null!));

    internal int Units(in CraftOutcome outcome)
    {
        var item = outcome.Product;
        if (item == null || !Valid || item.stackCount < minStackCount ||
            recipeDef != null && recipeDef != outcome.Recipe ||
            productDef != null && productDef != item.def ||
            madeFrom != null && madeFrom != item.Stuff ||
            productCategory != null && !item.def.IsWithinCategory(productCategory)) return 0;
        if (minQuality.HasValue || maxQuality.HasValue)
        {
            if (!item.TryGetQuality(out var quality) || quality < minQuality || quality > maxQuality) return 0;
        }
        if (ingredients != null)
        {
            var actual = outcome.Input;
            if (actual == null) return 0;
            for (int i = 0; i < ingredients.Count; i++)
            {
                bool present = false;
                for (int j = 0; j < actual.Count; j++)
                    if (actual[j]?.def == ingredients[i]) { present = true; break; }
                if (!present) return 0;
            }
        }
        if (minMarketValue > 0 && item.MarketValue < minMarketValue) return 0;
        return countItems ? item.stackCount : 1;
    }
}

internal readonly record struct CraftOutcome(RecipeDef Recipe, Thing Product, List<Thing>? Input);
