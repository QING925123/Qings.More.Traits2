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
        /// 其他设置页的内容总高度（上一帧由 Listing 实测得到）。
        ///
        /// 原实现把这个值写死成 6000，导致滚动条长度与实际内容无关：
        /// 内容只有 1800 时，滚动条滑块仍只有视口的 1/8 长，拖一下能滚出大片空白。
        /// 这里改为「上一帧实测、本帧使用」——Listing 在 End() 之后 CurHeight
        /// 就是本次真实累加高度，下一帧拿它当 viewRect.height，滚动条立刻贴合内容。
        /// </summary>
        private float otherContentHeight = 2000f;

        /// <summary>
        /// 取一块面板区域并推进列表面板的游标。
        ///
        /// 【为什么不能直接用 listing.GetRect】
        /// 1.7 的 Verse.Listing.GetRect 在开头会调用 NewColumnIfNeeded(height)，实现是：
        ///     if (!maxOneColumn &amp;&amp; curY + neededHeight &gt; listingRect.height) NewColumn();
        ///     NewColumn() 里 curX += ColumnWidth + 17f; curY = 0f;
        /// 「其他」页是单列长表单，只要某一块的高度超过当前列的剩余空间（缓存统计就有 1400 多），
        /// 就会触发换列，整块被画到 curX ≈ 视口宽度 + 17 的位置——也就是右侧可视区之外，
        /// 表现为「面板边框都没有、内容彻底消失」。
        /// 这里改为读 CurHeight 自己定位、再用 Gap 推进；Gap 的实现只有 curY += gapHeight，
        /// 永远不会换列，所以单列表单用它承载大块是安全的。
        /// </summary>
        private static Rect NextBlock(Listing_Standard listing, float height)
        {
            Rect rect = new(0f, listing.CurHeight, listing.ColumnWidth, height);
            listing.Gap(height);
            return rect;
        }

        /// <summary>
        /// 绘制其他设置页面
        /// </summary>
        /// <param name="inRect">绘制区域</param>
        private void DoOtherSettings(Rect inRect)
        {
            // 使用滚动视图（高度取上一帧实测值，避免写死魔法数字）
            float contentWidth = inRect.width - QingTheme.ScrollbarW;
            Rect viewRect = new(0f, 0f, contentWidth, Mathf.Max(otherContentHeight, inRect.height));

            QingUIScroll.Begin(inRect, ref scrollPositionOther, viewRect, QingUIScroll.IdOther);

            Listing_Standard listing = new();
            listing.Begin(viewRect);

            // 特性通知设置
            DrawSectionHeader(listing, "QING_Settings_Notification_Title".Translate());

            // 为特性通知设置添加独立区域
            // 高度按自绘开关的实际行高重算：3 行 × (RowH 34 + GapS 4) = 114，加上下内边距 10×2。
            Rect notificationArea = NextBlock(listing, 138f);
            QingUI.Panel(notificationArea);
            Rect innerNotification = notificationArea.ContractedBy(15f, 10f);

            Listing_Standard notificationList = new();
            notificationList.Begin(innerNotification);

            // 1. 关闭特性通知（反向存储：勾选 = 不通知）
            bool disableNotifications = !Settings.ShowTraitNotifications;
            QingUIControls.Toggle(notificationList.GetRect(QingTheme.RowH),
                "QING_Settings_DisableTraitNotifications".Translate(), ref disableNotifications,
                "QING_Settings_DisableTraitNotifications_Tooltip");
            if (disableNotifications != !Settings.ShowTraitNotifications)
            {
                Settings.ShowTraitNotifications = !disableNotifications;
                WriteSettings();
            }
            notificationList.Gap(QingTheme.GapS);

            // 2. 提示制作传奇物品
            bool showLegendary = Settings.ShowLegendaryCraftNotifications;
            QingUIControls.Toggle(notificationList.GetRect(QingTheme.RowH),
                "QING_Settings_ShowLegendaryCraftNotifications".Translate(),
                ref Settings.ShowLegendaryCraftNotifications,
                "QING_Settings_ShowLegendaryCraftNotifications_Tooltip");
            if (showLegendary != Settings.ShowLegendaryCraftNotifications)
            {
                WriteSettings();
            }
            notificationList.Gap(QingTheme.GapS);

            // 3. 限伤飘字显示
            bool showLimitMote = Settings.ShowLimitDamageMote;
            QingUIControls.Toggle(notificationList.GetRect(QingTheme.RowH),
                "QING_Settings_ShowLimitDamageMote".Translate(),
                ref Settings.ShowLimitDamageMote,
                "QING_Settings_ShowLimitDamageMote_Desc");
            if (showLimitMote != Settings.ShowLimitDamageMote)
            {
                WriteSettings();
            }

            notificationList.End();

            // 预留更多空间给未来功能
            listing.Gap(30f);

            // 特性价格偏移设置
            DrawSectionHeader(listing, "QING_Settings_PriceOffset_Title".Translate());

            // 为特性价格偏移设置添加独立区域
            // 高度 = 1 行 RowH 34 + 上下内边距 10×2 + 余量
            Rect priceOffsetArea = NextBlock(listing, 58f);
            QingUI.Panel(priceOffsetArea);
            Rect innerPriceOffset = priceOffsetArea.ContractedBy(15f, 10f);

            Listing_Standard priceOffsetList = new();
            priceOffsetList.Begin(innerPriceOffset);

            // 取消特性价格偏移
            bool disablePriceOffset = Settings.DisableTraitPriceOffset;
            QingUIControls.Toggle(priceOffsetList.GetRect(QingTheme.RowH),
                "QING_Settings_DisablePriceOffset".Translate(), ref Settings.DisableTraitPriceOffset,
                "QING_Settings_DisablePriceOffset_Tooltip");
            if (disablePriceOffset != Settings.DisableTraitPriceOffset)
            {
                Settings.ApplyPriceSettings();
                WriteSettings();
            }

            priceOffsetList.End();

            listing.Gap(50f);

            // ========== 特性遗传设置 ==========
            DrawSectionHeader(listing, "QING_Settings_TraitInheritance_Title".Translate());

            // 1. 总开关
            bool wasEnabled = Settings.TraitInheritanceEnabled;
            QingUIControls.Toggle(NextBlock(listing, QingTheme.RowH),
                "QING_Settings_TraitInheritance_Enable".Translate(), ref Settings.TraitInheritanceEnabled,
                "QING_Settings_TraitInheritance_Enable_Tooltip");
            if (Settings.TraitInheritanceEnabled != wasEnabled)
            {
                WriteSettings();
            }

            listing.Gap(10f);

            // 如果开启，显示详细设置
            if (Settings.TraitInheritanceEnabled)
            {
                // 高度按自绘控件重算：数量标签 22 + 滑块 26 + Gap8
                //   + 母亲 34 + Gap5 + 父亲 34 + Gap8
                //   + [警告行 22 + Gap5（仅未选任何一方时）]
                //   + 共有 34 + 上下内边距 20
                // 面板下的说明小字已按用户裁定撤除，内容拆进各控件 tooltip，
                // 所以这里比原来少了 42+8。
                Rect detailRect = NextBlock(listing, 230f);
                QingUI.Panel(detailRect);
                Rect innerDetail = detailRect.ContractedBy(15f, 10f);

                Listing_Standard innerListing = new();
                innerListing.Begin(innerDetail);

                // 2. 遗传数量滑块（换成自绘滑块，才能挂 tooltip）
                innerListing.Label("QING_Settings_TraitInheritance_Count".Translate(Settings.TraitInheritanceCount));
                Rect countRow = innerListing.GetRect(QingTheme.SliderH);
                int newCount = Mathf.RoundToInt(QingUIControls.Slider(
                    countRow, Settings.TraitInheritanceCount, 1f, 5f, 1300, QingTheme.AccentCyan,
                    "QING_Settings_TraitInheritance_Count_Tooltip"));
                if (newCount != Settings.TraitInheritanceCount)
                {
                    Settings.TraitInheritanceCount = newCount;
                    WriteSettings();
                }
                innerListing.Gap(8f);

                // 3. 是否来自母亲
                bool fromMother = Settings.TraitInheritanceFromMother;
                QingUIControls.Toggle(innerListing.GetRect(QingTheme.RowH),
                    "QING_Settings_TraitInheritance_Mother".Translate(), ref Settings.TraitInheritanceFromMother,
                    "QING_Settings_TraitInheritance_Mother_Tooltip");
                if (Settings.TraitInheritanceFromMother != fromMother)
                {
                    WriteSettings();
                }
                innerListing.Gap(5f);

                // 4. 是否来自父亲
                bool fromFather = Settings.TraitInheritanceFromFather;
                QingUIControls.Toggle(innerListing.GetRect(QingTheme.RowH),
                    "QING_Settings_TraitInheritance_Father".Translate(), ref Settings.TraitInheritanceFromFather,
                    "QING_Settings_TraitInheritance_Father_Tooltip");
                if (Settings.TraitInheritanceFromFather != fromFather)
                {
                    WriteSettings();
                }
                innerListing.Gap(8f);

                // 检查是否至少选择了一方
                if (!Settings.TraitInheritanceFromMother && !Settings.TraitInheritanceFromFather)
                {
                    using (QingUI.WithColor(new Color(1f, 0.6f, 0.4f)))
                    {
                        innerListing.Label("<color=#ff8866>⚠ " + "QING_Settings_TraitInheritance_Warning".Translate() + "</color>");
                    }
                    innerListing.Gap(5f);
                }

                // 5. 共有特性必然遗传
                bool sharedAlways = Settings.TraitInheritanceSharedAlways;
                QingUIControls.Toggle(innerListing.GetRect(QingTheme.RowH),
                    "QING_Settings_TraitInheritance_Shared".Translate(), ref Settings.TraitInheritanceSharedAlways,
                    "QING_Settings_TraitInheritance_Shared_Tooltip");
                if (Settings.TraitInheritanceSharedAlways != sharedAlways)
                {
                    WriteSettings();
                }

                innerListing.End();
            }
            // 未开启时不再挂「说明」小字：总开关的 tooltip 已经讲清这个系统在做什么。
            // 留这一行空注释是为了让后来的人知道「这里本来有一段文字，是被有意删掉的」，
            // 而不是以为漏写了。

            listing.Gap(30f);

            // ========== UI显示设置 ==========
            DrawSectionHeader(listing, "QING_Settings_UI_Title".Translate());

            // 使用菜单区域包裹UI显示设置
            // 高度 = 8 行开关 × (RowH + GapS) + 段尾 GapM + 上下内边距 20
            // （说明小字已撤除，比原来少 40）
            Rect uiSettingsRect = NextBlock(listing, 380f);
            QingUI.Panel(uiSettingsRect);
            Rect innerUIRect = uiSettingsRect.ContractedBy(15f, 10f);

            Listing_Standard uiListing = new();
            uiListing.Begin(innerUIRect);

            // 1. 显示附加热情
            bool showPassions = Settings.ShowForcedPassions;
            QingUIControls.Toggle(uiListing.GetRect(QingTheme.RowH),
                "QING_Settings_UI_ShowForcedPassions".Translate(), ref Settings.ShowForcedPassions,
                "QING_Settings_UI_ShowForcedPassions_Tooltip");
            if (Settings.ShowForcedPassions != showPassions)
            {
                WriteSettings();
            }
            uiListing.Gap(QingTheme.GapS);

            // 2. 显示禁用工作
            bool showWorkTags = Settings.ShowDisabledWorkTags;
            QingUIControls.Toggle(uiListing.GetRect(QingTheme.RowH),
                "QING_Settings_UI_ShowDisabledWorkTags".Translate(), ref Settings.ShowDisabledWorkTags,
                "QING_Settings_UI_ShowDisabledWorkTags_Tooltip");
            if (Settings.ShowDisabledWorkTags != showWorkTags)
            {
                WriteSettings();
            }
            uiListing.Gap(QingTheme.GapS);

            // 3. 显示免疫健康状态
            bool showImmuneHediffs = Settings.ShowImmuneHediffs;
            QingUIControls.Toggle(uiListing.GetRect(QingTheme.RowH),
                "QING_Settings_UI_ShowImmuneHediffs".Translate(), ref Settings.ShowImmuneHediffs,
                "QING_Settings_UI_ShowImmuneHediffs_Tooltip");
            if (Settings.ShowImmuneHediffs != showImmuneHediffs)
            {
                WriteSettings();
            }
            uiListing.Gap(QingTheme.GapS);

            // 4. 显示互斥特性
            bool showConflictingTraits = Settings.ShowConflictingTraits;
            QingUIControls.Toggle(uiListing.GetRect(QingTheme.RowH),
                "QING_Settings_UI_ShowConflictingTraits".Translate(), ref Settings.ShowConflictingTraits,
                "QING_Settings_UI_ShowConflictingTraits_Tooltip");
            if (Settings.ShowConflictingTraits != showConflictingTraits)
            {
                WriteSettings();
            }
            uiListing.Gap(QingTheme.GapS);

            // 5. 显示技能遗忘速度
            bool showSkillForgetRate = Settings.ShowSkillForgetRate;
            QingUIControls.Toggle(uiListing.GetRect(QingTheme.RowH),
                "QING_Settings_UI_ShowSkillForgetRate".Translate(), ref Settings.ShowSkillForgetRate,
                "QING_Settings_UI_ShowSkillForgetRate_Tooltip");
            if (Settings.ShowSkillForgetRate != showSkillForgetRate)
            {
                WriteSettings();
            }
            uiListing.Gap(QingTheme.GapS);

            // 6. 显示特性排序按钮
            bool showTraitSortButton = Settings.showTraitSortButton;
            QingUIControls.Toggle(uiListing.GetRect(QingTheme.RowH),
                "QING_Settings_UI_ShowTraitSortButton".Translate(), ref Settings.showTraitSortButton,
                "QING_Settings_UI_ShowTraitSortButton_Tooltip");
            if (Settings.showTraitSortButton != showTraitSortButton)
            {
                WriteSettings();
            }
            uiListing.Gap(QingTheme.GapS);

            // 7. 显示联动解锁标签（DLC/联动Mod 归属标签，切换后即时生效）
            bool showCompatTags = Settings.ShowTraitCompatTags;
            QingUIControls.Toggle(uiListing.GetRect(QingTheme.RowH),
                "QING_Settings_UI_ShowCompatTags".Translate(), ref Settings.ShowTraitCompatTags,
                "QING_Settings_UI_ShowCompatTags_Tooltip");
            if (Settings.ShowTraitCompatTags != showCompatTags)
            {
                // 立即重建所有特性描述，无需重启游戏
                TraitCompatTagInjector.Apply(Settings.ShowTraitCompatTags);
                WriteSettings();
            }
            uiListing.Gap(QingTheme.GapS);

            // 7.5 显示特性池标签（注入式：特性自身不带标签，显示时才补「特性池：xxx」一行）
            bool showTraitPoolTags = Settings.ShowTraitPoolTags;
            QingUIControls.Toggle(uiListing.GetRect(QingTheme.RowH),
                "QING_Settings_UI_ShowTraitPoolTags".Translate(), ref Settings.ShowTraitPoolTags,
                "QING_Settings_UI_ShowTraitPoolTags_Tooltip");
            if (Settings.ShowTraitPoolTags != showTraitPoolTags)
            {
                WriteSettings();
            }
            uiListing.Gap(QingTheme.GapS);

            // 7.6 儿童成长时刻排除「阅历」标签特性
            // 原版成长时刻的候选权重取 TraitDef 自身 commonality，不认本 Mod 的刷新率设置，
            // 所以「需要人生履历才成立」的特性会随机长到小孩身上。开这个就按标签剔掉。
            bool excludeExperience = Settings.ExcludeExperienceTraitsFromGrowth;
            QingUIControls.Toggle(uiListing.GetRect(QingTheme.RowH),
                "QING_Settings_UI_ExcludeExperienceTraits".Translate(), ref Settings.ExcludeExperienceTraitsFromGrowth,
                "QING_Settings_UI_ExcludeExperienceTraits_Tooltip");
            if (Settings.ExcludeExperienceTraitsFromGrowth != excludeExperience)
            {
                WriteSettings();
            }
            uiListing.Gap(QingTheme.GapS);

            // 8. 界面动画（P4）：扫描线、呼吸光、开关拇指滑行、数值跳动。
            // 默认关 —— 纯装饰性动效，不该在玩家只想改个设置时挡路；
            // 低配机与晕动症玩家也默认不受影响，想要科技感的人自己打开。
            bool enableUIAnimations = Settings.EnableUIAnimations;
            QingUIControls.Toggle(uiListing.GetRect(QingTheme.RowH),
                "QING_Settings_UI_Animations".Translate(), ref Settings.EnableUIAnimations,
                "QING_Settings_UI_Animations_Desc");
            if (Settings.EnableUIAnimations != enableUIAnimations)
            {
                WriteSettings();
            }
            uiListing.Gap(QingTheme.GapM);

            uiListing.End();

            listing.Gap(30f);

            // ========== 染色覆盖设置 ==========
            DrawSectionHeader(listing, "QING_Settings_ColorOverride_Title".Translate());

            // 使用菜单区域包裹染色覆盖设置
            // 高度 = 1 行 RowH 34 + 上下内边距 20（说明小字已撤除）
            Rect colorOverrideRect = NextBlock(listing, 64f);
            QingUI.Panel(colorOverrideRect);
            Rect innerColorOverrideRect = colorOverrideRect.ContractedBy(15f, 10f);

            Listing_Standard colorOverrideListing = new();
            colorOverrideListing.Begin(innerColorOverrideRect);

            // 强制特性染色开关
            bool forceColorOverride = Settings.ForceColorOverride;
            QingUIControls.Toggle(colorOverrideListing.GetRect(QingTheme.RowH),
                "QING_Settings_ForceColorOverride".Translate(), ref Settings.ForceColorOverride,
                "QING_Settings_ForceColorOverride_Tooltip");
            if (Settings.ForceColorOverride != forceColorOverride)
            {
                WriteSettings();
                // 设置变更后重新应用颜色和补丁
                TraitRaritySystem.TraitColorLoader.ReloadColors();
                Qing_PatchManager.ReapplyColorPatches();
            }

            colorOverrideListing.End();

            listing.Gap(30f);

            // ========== 缓存统计（CacheRegistry 实时数据） ==========
            DrawCacheStatisticsSection(listing);

            listing.End();
            QingUIScroll.End();

            // Listing.End() 之后 CurHeight 即本次真实内容高度；留 8px 余量，
            // 避免最后一行文字下缘被滚动区裁掉（Tiny 字号的 descender 会压线）。
            otherContentHeight = Mathf.Max(listing.CurHeight + QingTheme.GapM, inRect.height);
        }
    }
}