using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    using QING_Traits.TraitRaritySystem;

    /// <summary>绘制特性浏览器、筛选标签与筛选面板。</summary>
    public partial class Window_GlossaryBook
    {
        // ------------------- 特性浏览器 -------------------

        private static Color NameInk(RarityType rank)
        {
            if (QingBookTheme.Night) return QingBookTheme.TextBody;
            return rank switch
            {
                RarityType.B => new(.27f,.29f,.31f),
                RarityType.R => new(.08f,.30f,.50f),
                RarityType.SR => new(.39f,.15f,.53f),
                RarityType.SSR => new(.49f,.24f,0),
                RarityType.UR => new(.56f,.12f,.15f),
                _ => QingBookTheme.TextBody
            };
        }

        private struct TraitBrowserEntry
        {
            public TraitDef def;
            public TraitDegreeData degreeData;
            public RarityType rarity;
            public string modName;

            /// <summary>行显示名（degreeData.LabelCap 在筛选刷新时算一次）</summary>
            public string displayName;

            /// <summary>惰性 tooltip 取词器（随条目缓存，避免每帧 new 闭包）</summary>
            public Func<string> tooltip;

            /// <summary>tooltip 唯一 id（特性 shortHash + 等级）</summary>
            public int tooltipId;
        }

        private void DrawTraitBrowser(Rect rect)
        {
            Rect innerRect = rect.ContractedBy(Pad);
            innerRect.width -= QingTheme.ScrollbarW;

            var page = BookContentDef.GetPage(currentPageId);
            if (page == null) return;

            float y = innerRect.y;
            Rect breadRect = new(innerRect.x, y, innerRect.width, BreadcrumbHeight);
            DrawBreadcrumb(breadRect, page);
            y = breadRect.yMax + 2f;

            Rect titleRect = new(innerRect.x, y, innerRect.width, 26f);
            Color prevColor = GUI.color;
            TextAnchor prevAnchor = Text.Anchor;

            GameFont originalFont = Text.Font;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = QingBookTheme.TextHeading;
            DrawBrowserTools(titleRect);
            y = titleRect.yMax + 4f;

            Widgets.DrawBoxSolid(new Rect(innerRect.x, y, innerRect.width, 1f), QingBookTheme.SeparatorIn);
            y += 8f;

            Rect filterRect = new(innerRect.x, y, innerRect.width, innerRect.width < 540f ? 56f : 28f);
            DrawTraitBrowserFilter(filterRect);
            y = filterRect.yMax + 6f;

            if (browserModSources.Count == 0)
                RefreshBrowserModSources();
            if (browserNeedsRefresh)
                RefreshBrowserFilter();

            // ── 列布局 ──
            // 旧实现的错位 bug：列头用 (innerRect.width - 16, cx = x + 4)，行用
            // (listRect.width - 20, rx = 4)，两套基准各差 4px 且宽度基准不同，
            // 于是表头和内容永远对不齐。现在两者共用 listWidth 与同一个列起点。
            const float rowHeight = 34f;
            const float rarityWidth = 52f;
            float sourceWidth = Math.Min(130, innerRect.width * .30f);

            float listWidth = innerRect.width;
            float nameWidth = listWidth - rarityWidth - sourceWidth - QingTheme.ScrollbarW;

            // ── 列头 ──
            Rect headerRow = new(innerRect.x, y, listWidth, 22f);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = QingBookTheme.TextMuted;

            float hx = headerRow.x;
            Widgets.Label(new Rect(hx, headerRow.y, rarityWidth, headerRow.height), Localize("QING_Glossary_Col_Rarity"));
            hx += rarityWidth;
            Widgets.Label(new Rect(hx, headerRow.y, nameWidth, headerRow.height), Localize("QING_Glossary_Col_TraitName"));
            hx += nameWidth;
            Widgets.Label(new Rect(hx, headerRow.y, sourceWidth, headerRow.height), Localize("QING_Glossary_Col_Source"));

            Widgets.DrawBoxSolid(
                new Rect(headerRow.x, headerRow.yMax, headerRow.width, 1f),
                QingBookTheme.SeparatorIn);

            float listY = headerRow.yMax + 2f;

            Rect listRect = new(innerRect.x, listY, listWidth, innerRect.yMax - listY);
            float contentHeight = browserFilteredEntries.Count * rowHeight + 30f;
            Rect scrollRect = new(0f, 0f, listRect.width - QingTheme.ScrollbarW, Mathf.Max(contentHeight, listRect.height));

            // 淡入：切换筛选时列表从 0.2α 渐显到 1
            GUI.color = new Color(1f, 1f, 1f, browserFadeAlpha);

            PushCustomScrollbarStyle();
            Widgets.BeginScrollView(listRect, ref browserScroll, scrollRect);
            PopCustomScrollbarStyle();

            GameFont bodyFont = FontLevels[fontSizeLevel];
            Text.Font = bodyFont;
            float curY = 0f;
            int entryCount = browserFilteredEntries.Count;

            // 视口裁剪（#25）：只绘制滚动窗口内可见行 ±1 行缓冲，斑马纹仍按 i % 2 保持语义。
            int firstVisible = Mathf.Max(0, (int)(browserScroll.y / rowHeight) - 1);
            int lastVisible = Mathf.Min(entryCount, (int)((browserScroll.y + listRect.height) / rowHeight) + 2);

            for (int i = firstVisible; i < lastVisible; i++)
            {
                var entry = browserFilteredEntries[i];
                curY = i * rowHeight;
                Rect rowRect = new(0f, curY, scrollRect.width, rowHeight);

                // 斑马纹：极淡暖白，只用来提示行边界，不抢稀有色块的注意力
                if (selected?.Data == entry.degreeData && selected.Def == entry.def)
                    Widgets.DrawBoxSolid(rowRect, QingBookTheme.RowActiveBg);
                else if (i % 2 == 0)
                {
                    Widgets.DrawBoxSolid(rowRect, QingBookTheme.RowStripe);
                }

                if (Mouse.IsOver(rowRect))
                {
                    Widgets.DrawBoxSolid(rowRect, QingBookTheme.RowHoverBg);
                }

                float rx = 0f;
                var (rarityTag, rarityColor) = GetRarityInfo(entry.rarity);

                // 稀有度：从「一行彩色文字」改成「描边胶囊」——
                // 文字色在暗底上很难一眼分辨强弱，带底色的胶囊才能横向扫读。
                Rect pillRect = new(rx, curY + (rowHeight - 18f) * 0.5f, rarityWidth - 8f, 18f);
                Widgets.DrawBoxSolidWithOutline(
                    pillRect,
                    new Color(.14f,.15f,.17f),
                    new Color(rarityColor.r, rarityColor.g, rarityColor.b, 0.65f),
                    1);
                GUI.color = Color.white;
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(pillRect, rarityTag);
                GUI.color = Color.white;
                Text.Font = bodyFont;
                rx += rarityWidth;

                string displayName = entry.displayName;
                Rect nameRect = new(rx, curY, nameWidth, rowHeight);
                Text.Anchor = TextAnchor.MiddleLeft;
                GUI.color = NameInk(entry.rarity);
                Widgets.Label(nameRect, displayName.Truncate(nameRect.width));
                GUI.color = Color.white;
                // 惰性取词器：Func 在 RefreshBrowserFilter 构建行数据时创建一次并随条目缓存，
                // 不再每帧、每行 new 一个闭包；uniqueId 用「特性 shortHash + 等级」组合，
                // 保证悬停位置稳定、不同行不互相串扰。
                TraitMechanismHover.Selection(nameRect, entry.def, entry.degreeData, new TipSignal(entry.tooltip, entry.tooltipId));
                if (Widgets.ButtonInvisible(rowRect)) OpenTrait(entry.def, entry.degreeData);
                rx += nameWidth;

                Rect sourceRect = new(rx, curY, sourceWidth, rowHeight);
                GUI.color = QingBookTheme.TextMuted;
                Text.Font = GameFont.Small;
                Widgets.Label(sourceRect, entry.modName.Truncate(sourceRect.width));
                Text.Font = bodyFont;
                GUI.color = Color.white;
            }

            // 页脚位置仍锚定在完整列表末尾（而不是最后一个可见行）
            curY = entryCount * rowHeight;

            // 页脚统计。旧实现在**每帧**双重遍历 DefDatabase<TraitDef>.AllDefsListForReading
            // 算这两组数字 —— 特性多的时候这一处就是白烧 CPU。现在只在首帧算一次。
            EnsureStatsCached();

            float infoY = curY + 6f;
            Rect infoRect = new(0f, infoY, scrollRect.width, 20f);
            Text.Font = GameFont.Tiny;
            GUI.color = QingBookTheme.TextMuted;
            Text.Anchor = TextAnchor.MiddleLeft;

            Widgets.Label(infoRect, GetStatsInfoLabel());
            Text.Anchor = prevAnchor;
            GUI.color = Color.white;
            Text.Font = originalFont;

            Widgets.EndScrollView();
            GUI.color = prevColor;
        }

        /// <summary>
        /// 自绘筛选胶囊。返回是否被点击。
        ///
        /// 旧实现对 Widgets.ButtonText 直接设 GUI.color —— 那会把按钮的底图、描边、
        /// 悬停高亮一起乘上颜色系数，结果是几种脏兮兮的色块。自绘胶囊只控制
        /// 「底 + 边 + 文字」三层，颜色语义干净。
        /// </summary>
        private static bool DrawFilterChip(Rect rect, string label, bool active, Color accent)
        {
            bool hover = Mouse.IsOver(rect);

            Widgets.DrawBoxSolidWithOutline(
                rect,
                active
                    ? QingBookTheme.RowActiveBg
                    : (hover ? QingBookTheme.PaperBgAlt : QingBookTheme.PaperBgDeep),
                active ? accent : QingBookTheme.SeparatorIn,
                1);

            Color prevColor = GUI.color;
            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = active
                ? QingBookTheme.TextHover
                : (hover ? QingBookTheme.TextBody : QingBookTheme.TextDim);
            Widgets.Label(rect, label);

            GUI.color = prevColor;
            Text.Font = prevFont;
            Text.Anchor = prevAnchor;

            return Widgets.ButtonInvisible(rect);
        }

        private void DrawTraitBrowserFilter(Rect rect)
        {
            // 筛选条做成纸面上的一道凹槽，而不是旧实现那块紫灰色补丁
            Widgets.DrawBoxSolidWithOutline(rect, QingBookTheme.PaperBgDeep, QingBookTheme.SeparatorIn, 1);

            Text.Font = GameFont.Tiny;
            float btnH = 20f;
            float btnY = rect.y + 4f;
            float x = rect.x + 6f;

            EnsureLocalizationCache();
            cachedRarityFilterLabels ??= [Localize("QING_Glossary_Filter_All"), "B", "N", "R", "SR", "SSR", "UR"];
            string[] rarityLabels = cachedRarityFilterLabels;
            for (int i = 0; i < rarityLabels.Length; i++)
            {
                int idx = i - 1;
                Rect btnRect = new(x, btnY, 30f, btnH);
                bool isActive = browserRarityFilter == idx;
                Color accent = idx == -1 ? QingBookTheme.Gilding : GetRarityInfo(FilterIndexToRarity(idx)).color;

                if (DrawFilterChip(btnRect, rarityLabels[i], isActive, accent))
                {
                    browserRarityFilter = idx;
                    browserNeedsRefresh = true;
                    browserFadeAlpha = 0.2f;
                }

                x += 32f;
            }

            x += 4f;
            Rect unsetBtnRect = new(x, btnY, 44f, btnH);
            if (DrawFilterChip(unsetBtnRect, Localize("QING_Glossary_Filter_Unset"), browserRarityFilter == -2, QingBookTheme.TextMuted))
            {
                browserRarityFilter = -2;
                browserNeedsRefresh = true;
                browserFadeAlpha = 0.2f;
            }
            x += 48f;

            if (rect.height > 28f)
            {
                x = rect.x + 6f;
                btnY += 28f;
            }
            // ── 来源下拉 ──
            Rect sourceRect = new(x, btnY, 140f, btnH);
            if (cachedSourceLabelKey != browserModFilter)
            {
                cachedSourceLabelKey = browserModFilter;
                cachedSourceLabel = browserModFilter.Length > 16 ? browserModFilter.Substring(0, 16) + "…" : browserModFilter;
            }
            string sourceLabel = browserModFilter == "All" ? Localize("QING_Glossary_Filter_AllMods") : cachedSourceLabel;
            bool isAllMods = browserModFilter == "All";
            if (DrawFilterChip(sourceRect, sourceLabel, !isAllMods, QingBookTheme.Gilding))
            {
                var options = new List<FloatMenuOption> { new(Localize("QING_Glossary_Filter_AllMods"), () => { browserModFilter = "All"; browserNeedsRefresh = true; browserFadeAlpha = 0.2f; }) };
                foreach (var s in browserModSources)
                    options.Add(new FloatMenuOption(s, () => { browserModFilter = s; browserNeedsRefresh = true; browserFadeAlpha = 0.2f; }));
                Find.WindowStack.Add(new FloatMenu(options));
            }
            x += 148f;

            // ── 搜索框 ──
            // 注意：Widgets.TextField 用的是 GUI.skin.textField（原版深灰底 + 描边），
            // 它会自己画底，所以这里不再预先铺一层自定义底色（那会盖出突兀的亮方块）。
            float searchW = rect.xMax - x - 6f;
            if (searchW < 80f) searchW = 80f;
            Rect searchRect = new(x, btnY, searchW, btnH);

            string prevSearch = browserSearchText;
            GUI.SetNextControlName("QingManualFilter");
            browserSearchText = PaperField(searchRect, browserSearchText);
            if (browserSearchText != prevSearch)
            {
                browserNeedsRefresh = true;
                browserFadeAlpha = 0.2f;
            }

            if (string.IsNullOrEmpty(browserSearchText))
            {
                Color prevColor = GUI.color;
                TextAnchor prevAnchor = Text.Anchor;
                Text.Anchor = TextAnchor.MiddleLeft;
                GUI.color = QingBookTheme.TextMuted;
                Widgets.Label(
                    new Rect(searchRect.x + 6f, searchRect.y, searchRect.width - 8f, searchRect.height),
                    Localize("QING_Glossary_SearchPlaceholder"));
                GUI.color = prevColor;
                Text.Anchor = prevAnchor;
            }

            Text.Font = FontLevels[fontSizeLevel];
        }
    }
}
