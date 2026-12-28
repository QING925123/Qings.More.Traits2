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
        /// 「其他」页是单列长表单，只要某一块的高度超过当前列的剩余空间，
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
            Rect notificationArea = NextBlock(listing, 3 * (QingTheme.RowH + QingTheme.GapS) + 24f);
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

            // 3. 数据生成站通知
            bool showGenerator = Settings.ShowDataGeneratorNotifications;
            QingUIControls.Toggle(notificationList.GetRect(QingTheme.RowH),
                "QING_Settings_ShowDataGeneratorNotifications".Translate(),
                ref Settings.ShowDataGeneratorNotifications,
                "QING_Settings_ShowDataGeneratorNotifications_Tooltip");
            if (showGenerator != Settings.ShowDataGeneratorNotifications)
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



            listing.End();
            QingUIScroll.End();

            // Listing.End() 之后 CurHeight 即本次真实内容高度；留 8px 余量，
            // 避免最后一行文字下缘被滚动区裁掉（Tiny 字号的 descender 会压线）。
            otherContentHeight = Mathf.Max(listing.CurHeight + QingTheme.GapM, inRect.height);
        }
    }
}
