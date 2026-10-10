using System;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 其他设置页面模块
    /// </summary>
    public partial class Qing_Mod
    {
        /// <summary>
        /// 绘制其他设置页面
        /// </summary>
        /// <param name="inRect">绘制区域</param>
        private void DoOtherSettings(Rect inRect)
        {
            // 使用滚动视图
            Rect viewRect = new(0, 0, inRect.width - 20, 6000); // 增加高度以容纳所有设置
            Widgets.BeginScrollView(inRect, ref scrollPositionOther, viewRect);

            Listing_Standard listing = new();
            listing.Begin(viewRect);

            // 特性通知设置
            DrawSectionHeader(listing, "QING_Settings_Notification_Title".Translate());

            // 为特性通知设置添加独立区域
            Rect notificationArea = listing.GetRect(145f);
            Widgets.DrawMenuSection(notificationArea);
            Rect innerNotification = notificationArea.ContractedBy(15f, 10f);

            Listing_Standard notificationList = new();
            notificationList.Begin(innerNotification);

            // 1. 关闭特性通知
            Rect disableNotificationsRect = notificationList.GetRect(36f);
            Widgets.DrawHighlightIfMouseover(disableNotificationsRect);
            bool disableNotifications = !Settings.ShowTraitNotifications;
            Widgets.CheckboxLabeled(disableNotificationsRect, "    " + "QING_Settings_DisableTraitNotifications".Translate(), ref disableNotifications);
            if (disableNotifications != !Settings.ShowTraitNotifications)
            {
                Settings.ShowTraitNotifications = !disableNotifications;
                WriteSettings();
            }
            TooltipHandler.TipRegion(disableNotificationsRect, "QING_Settings_DisableTraitNotifications_Tooltip".Translate());

            notificationList.Gap(5f);

            // 2. 提示制作传奇物品
            Rect showLegendaryRect = notificationList.GetRect(36f);
            Widgets.DrawHighlightIfMouseover(showLegendaryRect);
            bool showLegendary = Settings.ShowLegendaryCraftNotifications;
            Widgets.CheckboxLabeled(showLegendaryRect, "    " + "QING_Settings_ShowLegendaryCraftNotifications".Translate(), ref Settings.ShowLegendaryCraftNotifications);
            if (showLegendary != Settings.ShowLegendaryCraftNotifications)
            {
                WriteSettings();
            }
            TooltipHandler.TipRegion(showLegendaryRect, "QING_Settings_ShowLegendaryCraftNotifications_Tooltip".Translate());

            notificationList.Gap(5f);

            // 3. 限伤飘字显示
            Rect limitMoteRect = notificationList.GetRect(36f);
            Widgets.DrawHighlightIfMouseover(limitMoteRect);
            bool showLimitMote = Settings.ShowLimitDamageMote;
            Widgets.CheckboxLabeled(limitMoteRect, "    " + "QING_Settings_ShowLimitDamageMote".Translate(), ref Settings.ShowLimitDamageMote);
            if (showLimitMote != Settings.ShowLimitDamageMote)
            {
                WriteSettings();
            }
            TooltipHandler.TipRegion(limitMoteRect, "QING_Settings_ShowLimitDamageMote_Desc".Translate());

            notificationList.End();

            // 预留更多空间给未来功能
            listing.Gap(30f);

            // 特性价格偏移设置
            DrawSectionHeader(listing, "QING_Settings_PriceOffset_Title".Translate());

            // 为特性价格偏移设置添加独立区域
            Rect priceOffsetArea = listing.GetRect(70f);
            Widgets.DrawMenuSection(priceOffsetArea);
            Rect innerPriceOffset = priceOffsetArea.ContractedBy(15f, 10f);

            Listing_Standard priceOffsetList = new();
            priceOffsetList.Begin(innerPriceOffset);

            // 取消特性价格偏移
            Rect disablePriceOffsetRect = priceOffsetList.GetRect(36f);
            Widgets.DrawHighlightIfMouseover(disablePriceOffsetRect);
            bool disablePriceOffset = Settings.DisableTraitPriceOffset;
            Widgets.CheckboxLabeled(disablePriceOffsetRect, "    " + "QING_Settings_DisablePriceOffset".Translate(), ref Settings.DisableTraitPriceOffset);
            if (disablePriceOffset != Settings.DisableTraitPriceOffset)
            {
                Settings.ApplyPriceSettings();
                WriteSettings();
            }
            TooltipHandler.TipRegion(disablePriceOffsetRect, "QING_Settings_DisablePriceOffset_Tooltip".Translate());

            priceOffsetList.End();

            listing.Gap(50f);

            // ========== 特性遗传设置 ==========
            DrawSectionHeader(listing, "QING_Settings_TraitInheritance_Title".Translate());

            // 1. 总开关
            Rect enableRect = listing.GetRect(36f);
            Widgets.DrawHighlightIfMouseover(enableRect);
            bool wasEnabled = Settings.TraitInheritanceEnabled;
            Widgets.CheckboxLabeled(enableRect, "    " + "QING_Settings_TraitInheritance_Enable".Translate(), ref Settings.TraitInheritanceEnabled);
            if (Settings.TraitInheritanceEnabled != wasEnabled)
            {
                WriteSettings();
            }
            TooltipHandler.TipRegion(enableRect, "QING_Settings_TraitInheritance_Enable_Tooltip".Translate());

            listing.Gap(10f);

            // 如果开启，显示详细设置
            if (Settings.TraitInheritanceEnabled)
            {
                // 使用菜单区域包裹详细设置
                Rect detailRect = listing.GetRect(360f);
                Widgets.DrawMenuSection(detailRect);
                Rect innerDetail = detailRect.ContractedBy(15f, 10f);

                Listing_Standard innerListing = new();
                innerListing.Begin(innerDetail);

                // 2. 遗传数量滑块
                innerListing.Label("QING_Settings_TraitInheritance_Count".Translate(Settings.TraitInheritanceCount));
                int newCount = (int)innerListing.Slider(Settings.TraitInheritanceCount, 1f, 5f);
                if (newCount != Settings.TraitInheritanceCount)
                {
                    Settings.TraitInheritanceCount = newCount;
                    WriteSettings();
                }
                innerListing.Gap(8f);

                // 3. 是否来自母亲
                Rect motherRect = innerListing.GetRect(30f);
                Widgets.DrawHighlightIfMouseover(motherRect);
                bool fromMother = Settings.TraitInheritanceFromMother;
                Widgets.CheckboxLabeled(motherRect, "    " + "QING_Settings_TraitInheritance_Mother".Translate(), ref Settings.TraitInheritanceFromMother);
                if (Settings.TraitInheritanceFromMother != fromMother)
                {
                    WriteSettings();
                }
                innerListing.Gap(5f);

                // 4. 是否来自父亲
                Rect fatherRect = innerListing.GetRect(30f);
                Widgets.DrawHighlightIfMouseover(fatherRect);
                bool fromFather = Settings.TraitInheritanceFromFather;
                Widgets.CheckboxLabeled(fatherRect, "    " + "QING_Settings_TraitInheritance_Father".Translate(), ref Settings.TraitInheritanceFromFather);
                if (Settings.TraitInheritanceFromFather != fromFather)
                {
                    WriteSettings();
                }
                innerListing.Gap(8f);

                // 检查是否至少选择了一方
                if (!Settings.TraitInheritanceFromMother && !Settings.TraitInheritanceFromFather)
                {
                    GUI.color = new Color(1f, 0.6f, 0.4f);
                    innerListing.Label("<color=#ff8866>⚠ " + "QING_Settings_TraitInheritance_Warning".Translate() + "</color>");
                    GUI.color = Color.white;
                    innerListing.Gap(5f);
                }

                // 5. 共有特性必然遗传
                Rect sharedRect = innerListing.GetRect(36f);
                Widgets.DrawHighlightIfMouseover(sharedRect);
                bool sharedAlways = Settings.TraitInheritanceSharedAlways;
                Widgets.CheckboxLabeled(sharedRect, "    " + "QING_Settings_TraitInheritance_Shared".Translate(), ref Settings.TraitInheritanceSharedAlways);
                if (Settings.TraitInheritanceSharedAlways != sharedAlways)
                {
                    WriteSettings();
                }
                TooltipHandler.TipRegion(sharedRect, "QING_Settings_TraitInheritance_Shared_Tooltip".Translate());

                innerListing.Gap(8f);

                // 说明文字（移到框内）
                GUI.color = new Color(0.7f, 0.7f, 0.7f);
                Text.Font = GameFont.Tiny;
                innerListing.Label("QING_Settings_TraitInheritance_Info".Translate());
                Text.Font = GameFont.Small;
                GUI.color = Color.white;

                innerListing.End();
            }
            else
            {
                // 未开启时的提示
                GUI.color = new Color(0.5f, 0.5f, 0.5f);
                Text.Font = GameFont.Tiny;
                Widgets.Label(listing.GetRect(30f), "QING_Settings_TraitInheritance_DisabledInfo".Translate());
                Text.Font = GameFont.Small;
                GUI.color = Color.white;
            }

            listing.Gap(30f);

            // ========== UI显示设置 ==========
            DrawSectionHeader(listing, "QING_Settings_UI_Title".Translate());

            // 使用菜单区域包裹UI显示设置
            Rect uiSettingsRect = listing.GetRect(590f);
            Widgets.DrawMenuSection(uiSettingsRect);
            Rect innerUIRect = uiSettingsRect.ContractedBy(15f, 10f);

            Listing_Standard uiListing = new();
            uiListing.Begin(innerUIRect);

            // 1. 显示附加热情
            Rect showPassionsRect = uiListing.GetRect(36f);
            Widgets.DrawHighlightIfMouseover(showPassionsRect);
            bool showPassions = Settings.ShowForcedPassions;
            Widgets.CheckboxLabeled(showPassionsRect, "    " + "QING_Settings_UI_ShowForcedPassions".Translate(), ref Settings.ShowForcedPassions);
            if (Settings.ShowForcedPassions != showPassions)
            {
                WriteSettings();
            }
            uiListing.Gap(5f);

            // 2. 显示禁用工作
            Rect showWorkTagsRect = uiListing.GetRect(36f);
            Widgets.DrawHighlightIfMouseover(showWorkTagsRect);
            bool showWorkTags = Settings.ShowDisabledWorkTags;
            Widgets.CheckboxLabeled(showWorkTagsRect, "    " + "QING_Settings_UI_ShowDisabledWorkTags".Translate(), ref Settings.ShowDisabledWorkTags);
            if (Settings.ShowDisabledWorkTags != showWorkTags)
            {
                WriteSettings();
            }
            uiListing.Gap(5f);

            // 3. 显示免疫健康状态
            Rect showImmuneHediffsRect = uiListing.GetRect(36f);
            Widgets.DrawHighlightIfMouseover(showImmuneHediffsRect);
            bool showImmuneHediffs = Settings.ShowImmuneHediffs;
            Widgets.CheckboxLabeled(showImmuneHediffsRect, "    " + "QING_Settings_UI_ShowImmuneHediffs".Translate(), ref Settings.ShowImmuneHediffs);
            if (Settings.ShowImmuneHediffs != showImmuneHediffs)
            {
                WriteSettings();
            }
            uiListing.Gap(5f);

            // 4. 显示互斥特性
            Rect showConflictingTraitsRect = uiListing.GetRect(36f);
            Widgets.DrawHighlightIfMouseover(showConflictingTraitsRect);
            bool showConflictingTraits = Settings.ShowConflictingTraits;
            Widgets.CheckboxLabeled(showConflictingTraitsRect, "    " + "QING_Settings_UI_ShowConflictingTraits".Translate(), ref Settings.ShowConflictingTraits);
            if (Settings.ShowConflictingTraits != showConflictingTraits)
            {
                WriteSettings();
            }
            uiListing.Gap(5f);

            // 5. 显示技能遗忘速度
            Rect showSkillForgetRateRect = uiListing.GetRect(36f);
            Widgets.DrawHighlightIfMouseover(showSkillForgetRateRect);
            bool showSkillForgetRate = Settings.ShowSkillForgetRate;
            Widgets.CheckboxLabeled(showSkillForgetRateRect, "    " + "QING_Settings_UI_ShowSkillForgetRate".Translate(), ref Settings.ShowSkillForgetRate);
            if (Settings.ShowSkillForgetRate != showSkillForgetRate)
            {
                WriteSettings();
            }
            uiListing.Gap(5f);

            // 6. 显示特性排序按钮
            Rect showTraitSortButtonRect = uiListing.GetRect(36f);
            Widgets.DrawHighlightIfMouseover(showTraitSortButtonRect);
            bool showTraitSortButton = Settings.showTraitSortButton;
            Widgets.CheckboxLabeled(showTraitSortButtonRect, "    " + "QING_Settings_UI_ShowTraitSortButton".Translate(), ref Settings.showTraitSortButton);
            if (Settings.showTraitSortButton != showTraitSortButton)
            {
                WriteSettings();
            }
            TooltipHandler.TipRegion(showTraitSortButtonRect, "QING_Settings_UI_ShowTraitSortButton_Tooltip".Translate());

            uiListing.Gap(5f);

            // 7. 显示联动解锁标签（DLC/联动Mod 归属标签，切换后即时生效）
            Rect showCompatTagsRect = uiListing.GetRect(36f);
            Widgets.DrawHighlightIfMouseover(showCompatTagsRect);
            bool showCompatTags = Settings.ShowTraitCompatTags;
            Widgets.CheckboxLabeled(showCompatTagsRect, "    " + "QING_Settings_UI_ShowCompatTags".Translate(), ref Settings.ShowTraitCompatTags);
            if (Settings.ShowTraitCompatTags != showCompatTags)
            {
                // 立即重建所有特性描述，无需重启游戏
                TraitCompatTagInjector.Apply(Settings.ShowTraitCompatTags);
                WriteSettings();
            }
            TooltipHandler.TipRegion(showCompatTagsRect, "QING_Settings_UI_ShowCompatTags_Tooltip".Translate());

            uiListing.Gap(8f);

            // 说明文字
            GUI.color = new Color(0.7f, 0.7f, 0.7f);
            Text.Font = GameFont.Tiny;
            Widgets.Label(uiListing.GetRect(40f), "QING_Settings_UI_Info".Translate());
            Text.Font = GameFont.Small;
            GUI.color = Color.white;

            uiListing.End();

            listing.Gap(30f);

            // ========== 染色覆盖设置 ==========
            DrawSectionHeader(listing, "QING_Settings_ColorOverride_Title".Translate());

            // 使用菜单区域包裹染色覆盖设置
            Rect colorOverrideRect = listing.GetRect(120f);
            Widgets.DrawMenuSection(colorOverrideRect);
            Rect innerColorOverrideRect = colorOverrideRect.ContractedBy(15f, 10f);

            Listing_Standard colorOverrideListing = new();
            colorOverrideListing.Begin(innerColorOverrideRect);

            // 强制特性染色开关
            Rect forceColorOverrideRect = colorOverrideListing.GetRect(36f);
            Widgets.DrawHighlightIfMouseover(forceColorOverrideRect);
            bool forceColorOverride = Settings.ForceColorOverride;
            Widgets.CheckboxLabeled(forceColorOverrideRect, "    " + "QING_Settings_ForceColorOverride".Translate(), ref Settings.ForceColorOverride);
            if (Settings.ForceColorOverride != forceColorOverride)
            {
                WriteSettings();
                // 设置变更后重新应用颜色和补丁
                TraitRaritySystem.TraitColorLoader.ReloadColors();
                Qing_PatchManager.ReapplyColorPatches();
            }
            TooltipHandler.TipRegion(forceColorOverrideRect, "QING_Settings_ForceColorOverride_Tooltip".Translate());

            colorOverrideListing.Gap(8f);

            // 说明文字
            GUI.color = new Color(0.7f, 0.7f, 0.7f);
            Text.Font = GameFont.Tiny;
            Widgets.Label(colorOverrideListing.GetRect(40f), "QING_Settings_ForceColorOverride_Info".Translate());
            Text.Font = GameFont.Small;
            GUI.color = Color.white;

            colorOverrideListing.End();

            listing.Gap(30f);

            // ========== 缓存统计（CacheRegistry 实时数据） ==========
            DrawCacheStatisticsSection(listing);

            listing.End();
            Widgets.EndScrollView();
        }
    }
}