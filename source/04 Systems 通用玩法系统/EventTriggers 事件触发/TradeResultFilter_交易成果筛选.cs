#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.EventSystem;

public enum TradeMeasure { Transactions, Bought, Sold, Purchases, Sales, NetIncome, Kinds }

/// <summary>仅计算筛选范围内的非货币商品。件数和金额均以玩家为视角。</summary>
public sealed class TradeResultFilter
{
    public ThingDef? itemDef;
    public ThingCategoryDef? itemCategory;
    public int minBought, minSold, minKinds;
    public float minSales, minPurchases;
    public float? minNetIncome;
    public TradeMeasure measure;

    internal bool Valid => minBought >= 0 && minSold >= 0 && minKinds >= 0 &&
        float.IsFinite(minSales) && minSales >= 0 && float.IsFinite(minPurchases) && minPurchases >= 0 &&
        float.IsFinite(minNetIncome ?? 0);

    internal int Units(TradeLine[]? lines)
    {
        if (lines == null || !Valid) return 0;
        long bought = 0, sold = 0;
        double sales = 0, purchases = 0;
        int kinds = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            ref readonly var row = ref lines[i];
            if (itemDef != null && row.Item != itemDef ||
                itemCategory != null && !row.Item.IsWithinCategory(itemCategory)) continue;
            if (row.Sale) { sold += row.Quantity; sales += row.Price; }
            else { bought += row.Quantity; purchases += row.Price; }
            if (row.FirstOfKind) kinds++;
        }
        if (bought + sold == 0 || bought < minBought || sold < minSold || kinds < minKinds ||
            sales < minSales || purchases < minPurchases || sales - purchases < minNetIncome) return 0;
        double units = measure switch
        {
            TradeMeasure.Transactions => 1,
            TradeMeasure.Bought => bought,
            TradeMeasure.Sold => sold,
            TradeMeasure.Sales => sales,
            TradeMeasure.Purchases => purchases,
            TradeMeasure.NetIncome => sales - purchases,
            TradeMeasure.Kinds => kinds,
            _ => 0
        };
        // 沿用整数进度字段。单笔金额四舍五入，亏损不倒扣进度。
        return units > 0 ? (int)Math.Min(int.MaxValue, Math.Round(units, MidpointRounding.AwayFromZero)) : 0;
    }
}

/// <summary>TryExecute 末尾会 Reset，快照不保存可变 Tradeable 或角色引用。</summary>
internal readonly record struct TradeLine(ThingDef Item, bool Sale, int Quantity, float Price, bool FirstOfKind)
{
    internal static TradeLine[] Capture(List<Tradeable> lines)
    {
        int count = 0;
        foreach (var row in lines)
            if (row.ActionToDo != TradeAction.None && !row.IsCurrency && !row.IsFavor && row.ThingDef != null) count++;
        if (count == 0) return [];
        var result = new TradeLine[count];
        // 同 Def 的不同品质、材质只计一种。仅对成交行去重一次，供全部规则复用。
        HashSet<ThingDef>? seen = count > 1 ? new(count) : null;
        int index = 0;
        foreach (var row in lines)
        {
            var action = row.ActionToDo;
            if (action == TradeAction.None || row.IsCurrency || row.IsFavor || row.ThingDef == null) continue;
            int quantity = Math.Abs(row.CountToTransfer);
            result[index++] = new(row.ThingDef, action == TradeAction.PlayerSells, quantity,
                quantity * row.GetPriceFor(action), seen == null || seen.Add(row.ThingDef));
        }
        return result;
    }
}
