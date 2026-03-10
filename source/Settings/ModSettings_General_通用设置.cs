using System;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 通用设置页面模块
    /// </summary>
    public partial class Qing_Mod
    {
        /// <summary>
        /// 绘制通用设置页面
        /// </summary>
        /// <param name="inRect">绘制区域</param>
        private void DoGeneralSettings(Rect inRect)
        {
            Listing_Standard listing = new();
            listing.Begin(inRect);

            // --- 分组 1: 全局系统控制 ---
            DrawSectionHeader(listing, "QING_Settings_General_Title".Translate());

            Rect logRect = listing.GetRect(36f);
            Widgets.DrawHighlightIfMouseover(logRect);
            Widgets.CheckboxLabeled(logRect, "    " + "QING_Settings_DebugLog".Translate(), ref Settings.ShowDebugLog);
            TooltipHandler.TipRegion(logRect, "QING_Settings_DebugLog_Desc".Translate());

            listing.Gap(24f);

            // --- 分组 2: 生存者特性限制 ---
            DrawSectionHeader(listing, "QING_Settings_TraitSlots_Title".Translate());

            Rect slotArea = listing.GetRect(130f);
            Widgets.DrawMenuSection(slotArea);
            Rect innerSlot = slotArea.ContractedBy(15f, 10f);

            Listing_Standard inner = new();
            inner.Begin(innerSlot);
            inner.Label($"{"QING_Settings_MinTraitSlots".Translate()}: <color=#88ff88>{Settings.minTraitSlots}</color>");
            Settings.minTraitSlots = (int)inner.Slider(Settings.minTraitSlots, 0f, 10f);
            inner.Gap(12f);
            inner.Label($"{"QING_Settings_MaxTraitSlots".Translate()}: <color=#ff8888>{Settings.maxTraitSlots}</color>");
            Settings.maxTraitSlots = (int)inner.Slider(Settings.maxTraitSlots, 1f, 10f);
            if (Settings.maxTraitSlots < Settings.minTraitSlots) Settings.maxTraitSlots = Settings.minTraitSlots;
            inner.End();

            listing.Gap(15f);
            GUI.color = new Color(0.7f, 0.7f, 0.7f);
            Text.Font = GameFont.Tiny;
            Widgets.Label(listing.GetRect(40f), "QING_Settings_TraitSlots_Note".Translate());
            Text.Font = GameFont.Small;
            GUI.color = Color.white;

            listing.End();
        }
    }
}