using System;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.Sound;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 通用设置页面模块
    /// </summary>
    public partial class Qing_Mod
    {
        private Vector2 scrollPositionGeneral;

        /// <summary>
        /// 绘制通用设置页面
        /// </summary>
        /// <param name="inRect">绘制区域</param>
        private void DoGeneralSettings(Rect inRect)
        {
            // 计算总内容高度
            float totalContentHeight = 0f;
            totalContentHeight += 50f; // 分组1: 全局系统控制
            totalContentHeight += 20f; // Gap
            totalContentHeight += 160f; // 分组2: 生存者特性限制
            totalContentHeight += 20f; // Gap
            totalContentHeight += 60f; // 提示文本

            // 确保内容高度至少等于视图高度
            if (totalContentHeight < inRect.height)
            {
                totalContentHeight = inRect.height;
            }

            // 创建滚动视图
            Rect viewRect = new(0, 0, inRect.width - 16f, totalContentHeight);
            Widgets.BeginScrollView(inRect, ref scrollPositionGeneral, viewRect);

            float curY = 0f;

            // --- 分组 1: 全局系统控制 ---
            Rect section1Rect = new(0, curY, viewRect.width, 50f);
            DrawSectionHeader(section1Rect, "QING_Settings_General_Title".Translate());

            Rect logRect = new(0, curY + 30f, viewRect.width, 36f);
            Widgets.DrawHighlightIfMouseover(logRect);
            Widgets.CheckboxLabeled(logRect, "    " + "QING_Settings_DebugLog".Translate(), ref Settings.ShowDebugLog);
            TooltipHandler.TipRegion(logRect, "QING_Settings_DebugLog_Desc".Translate());

            curY += 100f;

            // --- 分组 2: 生存者特性限制 ---
            Rect section2Rect = new(0, curY, viewRect.width, 30f);
            DrawSectionHeader(section2Rect, "QING_Settings_TraitSlots_Title".Translate());

            Rect slotArea = new(0, curY + 30f, viewRect.width, 130f);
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

            curY += 180f;

            GUI.color = new Color(0.7f, 0.7f, 0.7f);
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(0, curY, viewRect.width, 40f), "QING_Settings_TraitSlots_Note".Translate());
            Text.Font = GameFont.Small;
            GUI.color = Color.white;

            Widgets.EndScrollView();
        }
    }
}
