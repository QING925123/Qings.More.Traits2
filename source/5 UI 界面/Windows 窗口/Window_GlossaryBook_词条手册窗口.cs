using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    using QING_Traits.TraitRaritySystem;

    /// <summary>
    /// 青的更多特性说明书 — 主窗口
    /// 左侧目录树 + 右侧内容区 + 底部导航 + 字体缩放 + 自定义UI美化
    /// </summary>
    public class Window_GlossaryBook : Window
    {
        // ==================== 常量 ====================
        private const float SidebarWidth = 260f;
        private const float NavBarHeight = 38f;
        private const float BreadcrumbHeight = 28f;
        private const float ItemHeight = 28f;
        private const float SectionIndent = 16f;

        // 新配色方案：铜金/灰蓝主调
        private static readonly Color AccentColor = new(0.7f, 0.55f, 0.3f);
        private static readonly Color AccentLight = new(0.85f, 0.7f, 0.4f);
        private static readonly Color AccentDark = new(0.5f, 0.4f, 0.2f);
        private static readonly Color PanelBgColor = new(0.06f, 0.06f, 0.08f, 0.95f);
        private static readonly Color SidebarBgColor = new(0.09f, 0.09f, 0.11f, 0.9f);
        private static readonly Color ContentBgColor = new(0.07f, 0.07f, 0.09f, 0.92f);
        private static readonly Color SeparatorColor = new(0.3f, 0.25f, 0.2f, 0.4f);
        private static readonly Color ScrollbarThumbColor = new(0.35f, 0.3f, 0.2f, 0.7f);
        private static readonly Color ScrollbarTrackColor = new(0f, 0f, 0f, 0.1f);
        private static readonly Color HoverHighlightColor = new(0.25f, 0.2f, 0.15f, 0.5f);

        // ==================== 状态 ====================
        private string currentPageId = "ch1_author";
        private int fontSizeLevel = 1;
        private static readonly GameFont[] FontLevels = [GameFont.Tiny, GameFont.Small, GameFont.Medium];

        private Vector2 sidebarScroll;
        private Vector2 contentScroll;
        private readonly Dictionary<string, List<MarkdownLine>> mdCache = [];

        private float contentScrollTargetY = 0f;
        private bool contentSmoothScrollActive = false;

        // 特性浏览器状态
        private string browserSearchText = "";
        private int browserRarityFilter = -1;
        private string browserModFilter = "All";
        private Vector2 browserScroll;
        private bool browserNeedsRefresh = true;
        private readonly List<TraitBrowserEntry> browserFilteredEntries = [];
        private List<string> browserModSources = [];
        private float browserFadeAlpha = 1f;

        #region 特性 tooltip 缓存（避免每帧为每行重建完整 Pawn）

        // 旧实现：每帧、每行都**立即**调用 GetTraitFullTooltip →
        // CreateTemporaryPawnForTooltip 会 new 一个完整 Pawn（story / ageTracker / health /
        // needs / skills（遍历 DefDatabase<SkillDef>.AllDefs 逐个 new SkillRecord）/ abilities /
        // ideo / genes / psychicEntropy + HediffSet），再跑 trait.TipString(pawn)。
        // 一屏十几行 × 每帧 = 每帧十几次 Pawn 构造，是词条手册卡顿的主因。
        //
        // 现在改为三段式：
        //   ①TooltipHandler 用惰性取词器 —— 只有鼠标悬停在该行时才求值；
        //   ②求值结果按 (Def, 等级, 来源模组) 缓存 —— 反复悬停同一行不再重算；
        //   ③占位 Pawn 惰性创建一次后复用（TipString 只读不写，复用安全）。

        /// <summary>特性完整 tooltip 缓存（Key = 特性 Def + 等级 + 来源模组名）</summary>
        private readonly Dictionary<(TraitDef def, int degree, string modName), string> traitTooltipCache = [];

        /// <summary>tooltip 专用的占位 Pawn（惰性创建后复用）</summary>
        private Pawn tooltipPlaceholderPawn;

        /// <summary>缓存条目上限：超过则整体清空，避免长时间游玩后无界增长</summary>
        private const int TraitTooltipCacheLimit = 512;

        #endregion

        private GUIStyle customVerticalScrollbar;
        private GUIStyle customVerticalScrollbarThumb;

        public Window_GlossaryBook()
        {
            doCloseX = true;
            forcePause = true;
            draggable = true;
            resizeable = true;
            doCloseButton = false;
            absorbInputAroundWindow = true;

            BookContentDef.EnsureInitialized();
            EnsurePageCached(currentPageId);
        }

        public override Vector2 InitialSize => new(950f, 680f);

        public override void DoWindowContents(Rect inRect)
        {
            // 平滑滚动
            if (contentSmoothScrollActive)
            {
                contentScroll.y = Mathf.Lerp(contentScroll.y, contentScrollTargetY, 0.2f);
                if (Mathf.Abs(contentScroll.y - contentScrollTargetY) < 0.5f)
                {
                    contentScroll.y = contentScrollTargetY;
                    contentSmoothScrollActive = false;
                }
            }

            // 浏览器淡入
            if (browserFadeAlpha < 1f)
            {
                browserFadeAlpha += Time.deltaTime * 5f;
                if (browserFadeAlpha > 1f) browserFadeAlpha = 1f;
            }

            GUI.color = PanelBgColor;
            GUI.DrawTexture(inRect, BaseContent.WhiteTex);
            GUI.color = Color.white;

            DrawWindowBorder(inRect);

            Rect topAccent = new(inRect.x + 3f, inRect.y + 3f, inRect.width - 6f, 2f);
            DrawTitleAccent(topAccent);

            float topY = inRect.y + 10f;
            Rect titleRect = new(inRect.x + 10f, topY, inRect.width - 20f, 32f);
            DrawTitleBar(titleRect);

            float belowTitle = titleRect.yMax + 4f;
            Rect sidebarRect = new(inRect.x + 6f, belowTitle, SidebarWidth, inRect.yMax - belowTitle - NavBarHeight - 6f);
            DrawSidebar(sidebarRect);

            float sepX = sidebarRect.xMax + 4f;
            GUI.color = SeparatorColor;
            Widgets.DrawLineVertical(sepX, sidebarRect.y, sidebarRect.height);
            GUI.color = Color.white;

            float contentX = sepX + 6f;
            Rect contentArea = new(contentX, belowTitle, inRect.xMax - contentX - 6f, inRect.yMax - belowTitle - NavBarHeight - 6f);

            var currentPage = BookContentDef.GetPage(currentPageId);
            if (currentPage != null && currentPage.pageType == "trait_browser")
                DrawTraitBrowser(contentArea);
            else
                DrawContentArea(contentArea);

            Rect navRect = new(inRect.x + 6f, inRect.yMax - NavBarHeight - 4f, inRect.width - 12f, NavBarHeight);
            DrawNavBar(navRect);
        }

        private void DrawWindowBorder(Rect inRect)
        {
            Rect borderRect = inRect.ContractedBy(2f);

            // 手动绘制 2px 宽的边框（解决 Widgets.DrawBox 参数类型问题）
            GUI.color = AccentDark;
            GUI.DrawTexture(new Rect(borderRect.x, borderRect.y, borderRect.width, 2f), BaseContent.WhiteTex);                   // 上
            GUI.DrawTexture(new Rect(borderRect.x, borderRect.yMax - 2f, borderRect.width, 2f), BaseContent.WhiteTex);           // 下
            GUI.DrawTexture(new Rect(borderRect.x, borderRect.y, 2f, borderRect.height), BaseContent.WhiteTex);                 // 左
            GUI.DrawTexture(new Rect(borderRect.xMax - 2f, borderRect.y, 2f, borderRect.height), BaseContent.WhiteTex);         // 右
            GUI.color = Color.white;

            // 高光线（左、上边缘）
            GUI.color = new Color(AccentLight.r, AccentLight.g, AccentLight.b, 0.3f);
            Widgets.DrawLineHorizontal(borderRect.x, borderRect.y, borderRect.width);
            Widgets.DrawLineVertical(borderRect.x, borderRect.y, borderRect.height);
            GUI.color = Color.white;

            DrawCornerMarks(inRect);
        }

        private void DrawCornerMarks(Rect inRect)
        {
            string mark = "♦";
            Text.Font = GameFont.Tiny;
            Vector2 size = Text.CalcSize(mark);
            Color markColor = new(AccentLight.r, AccentLight.g, AccentLight.b, 0.7f);

            GUI.color = markColor;
            Widgets.Label(new Rect(inRect.x + 6f, inRect.y + 6f, size.x, size.y), mark);
            Widgets.Label(new Rect(inRect.xMax - size.x - 6f, inRect.y + 6f, size.x, size.y), mark);
            Widgets.Label(new Rect(inRect.x + 6f, inRect.yMax - size.y - 6f, size.x, size.y), mark);
            Widgets.Label(new Rect(inRect.xMax - size.x - 6f, inRect.yMax - size.y - 6f, size.x, size.y), mark);
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
        }

        private void DrawTitleAccent(Rect rect)
        {
            float third = rect.width / 3f;
            Rect left = new(rect.x, rect.y, third, rect.height);
            Rect mid = new(rect.x + third, rect.y, third, rect.height);
            Rect right = new(rect.x + 2 * third, rect.y, third, rect.height);

            GUI.color = new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.6f);
            GUI.DrawTexture(left, BaseContent.WhiteTex);
            GUI.color = new Color(0.7f, 0.5f, 0.9f, 0.5f);
            GUI.DrawTexture(mid, BaseContent.WhiteTex);
            GUI.color = new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.6f);
            GUI.DrawTexture(right, BaseContent.WhiteTex);
            GUI.color = Color.white;
        }

        private void DrawTitleBar(Rect rect)
        {
            GUI.color = new Color(0.18f, 0.14f, 0.1f, 0.9f);
            GUI.DrawTexture(rect, BaseContent.WhiteTex);
            GUI.color = Color.white;

            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = new Color(0.9f, 0.8f, 0.65f);
            Widgets.Label(rect, "QING_GlossaryBook_Title".Translate());
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private void DrawSidebar(Rect rect)
        {
            GUI.color = SidebarBgColor;
            GUI.DrawTexture(rect, BaseContent.WhiteTex);
            GUI.color = Color.white;
            DrawBackgroundTexture(rect);

            Rect headerRect = new(rect.x + 8f, rect.y + 4f, rect.width - 16f, 28f);
            Text.Font = GameFont.Tiny;
            GUI.color = new Color(0.65f, 0.55f, 0.45f);
            Widgets.Label(headerRect, "QING_GlossaryBook_SidebarTitle".Translate());
            GUI.color = Color.white;
            Text.Font = GameFont.Small;

            float headerHeight = headerRect.yMax - rect.y;
            float totalHeight = headerHeight + 8f;
            foreach (var page in BookContentDef.AllPages)
                totalHeight += ItemHeight;

            Rect viewRect = new(rect.x, rect.y, rect.width - 18f, totalHeight);
            PushCustomScrollbarStyle();
            Widgets.BeginScrollView(rect, ref sidebarScroll, viewRect);
            PopCustomScrollbarStyle();

            float curY = rect.y + headerHeight + 8f;
            foreach (var page in BookContentDef.AllPages)
            {
                Rect itemRect = new(rect.x + 4f + page.depth * SectionIndent, curY, rect.width - 8f - page.depth * SectionIndent, ItemHeight);
                bool isActive = page.id == currentPageId;
                bool isHover = Mouse.IsOver(itemRect);

                if (isActive)
                {
                    GUI.color = new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.5f);
                    GUI.DrawTexture(itemRect, BaseContent.WhiteTex);
                    GUI.color = AccentLight;
                    Rect activeBar = new(itemRect.x, itemRect.y, 3f, itemRect.height);
                    GUI.DrawTexture(activeBar, BaseContent.WhiteTex);
                    GUI.color = Color.white;
                }
                else if (isHover)
                {
                    GUI.color = HoverHighlightColor;
                    GUI.DrawTexture(itemRect, BaseContent.WhiteTex);
                    GUI.color = Color.white;
                }

                Text.Font = page.depth == 0 ? GameFont.Small : GameFont.Tiny;
                GUI.color = isActive ? new Color(0.95f, 0.9f, 0.8f) : new Color(0.75f, 0.7f, 0.6f);
                Widgets.Label(itemRect, page.DisplayLabel);
                GUI.color = Color.white;
                Text.Font = GameFont.Small;

                if (!page.IsSectionHeader && Widgets.ButtonInvisible(itemRect))
                    NavigateTo(page.id);

                curY += ItemHeight;
            }
            Widgets.EndScrollView();
        }

        private void DrawContentArea(Rect rect)
        {
            GUI.color = ContentBgColor;
            GUI.DrawTexture(rect, BaseContent.WhiteTex);
            GUI.color = Color.white;
            DrawBackgroundTexture(rect);

            Rect innerRect = rect.ContractedBy(8f);
            var currentPage = BookContentDef.GetPage(currentPageId);
            if (currentPage == null) return;

            Rect breadRect = new(innerRect.x, innerRect.y, innerRect.width, BreadcrumbHeight);
            DrawBreadcrumb(breadRect, currentPage);

            float contentY = breadRect.yMax + 6f;
            Rect mdRect = new(innerRect.x, contentY, innerRect.width, innerRect.yMax - contentY);

            if (mdCache.TryGetValue(currentPageId, out var lines) && lines != null && lines.Count > 0)
            {
                MarkdownRenderer.OnLinkClicked = url =>
                {
                    if (BookContentDef.GetPage(url) != null)
                    {
                        NavigateTo(url);
                        return;
                    }
                    try { Application.OpenURL(url); } catch { }
                };

                MarkdownRenderer.BodyFont = FontLevels[fontSizeLevel];
                PushCustomScrollbarStyle();
                MarkdownRenderer.Render(mdRect, lines, ref contentScroll);
                PopCustomScrollbarStyle();
            }
            else
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = new Color(0.4f, 0.4f, 0.45f, 0.7f);
                Widgets.Label(mdRect, "QING_GlossaryBook_Placeholder".Translate());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
            }
        }

        // ------------------- 特性浏览器 -------------------

        private struct TraitBrowserEntry
        {
            public TraitDef def;
            public TraitDegreeData degreeData;
            public RarityType rarity;
            public string modName;
        }

        private void DrawTraitBrowser(Rect rect)
        {
            GUI.color = ContentBgColor;
            GUI.DrawTexture(rect, BaseContent.WhiteTex);
            GUI.color = Color.white;
            DrawBackgroundTexture(rect);

            Rect innerRect = rect.ContractedBy(8f);
            var page = BookContentDef.GetPage(currentPageId);
            if (page == null) return;

            float y = innerRect.y;
            Rect breadRect = new(innerRect.x, y, innerRect.width, BreadcrumbHeight);
            DrawBreadcrumb(breadRect, page);
            y = breadRect.yMax + 2f;

            Rect titleRect = new(innerRect.x, y, innerRect.width, 28f);
            Text.Font = GameFont.Small;
            GUI.color = new Color(0.8f, 0.75f, 0.65f);
            // 玩家可见：标题栏统一用 DisplayLabel，保证切到英文时标题也跟着翻译
            Widgets.Label(titleRect, page.DisplayLabel);
            GUI.color = Color.white;
            Text.Font = FontLevels[fontSizeLevel];
            y = titleRect.yMax + 3f;

            GUI.color = SeparatorColor;
            Widgets.DrawLineHorizontal(innerRect.x, y, innerRect.width);
            GUI.color = Color.white;
            y += 6f;

            Rect filterRect = new(innerRect.x, y, innerRect.width, 30f);
            DrawTraitBrowserFilter(filterRect);
            y = filterRect.yMax + 4f;

            if (browserModSources.Count == 0)
                RefreshBrowserModSources();
            if (browserNeedsRefresh)
                RefreshBrowserFilter();

            const float rowHeight = 34f;
            const float rarityWidth = 44f;
            const float sourceWidth = 130f;

            float listY = y;
            Rect titleRowRect = new(innerRect.x, listY, innerRect.width - 16f, 24f);
            GUI.color = new Color(1f, 1f, 1f, 0.35f);
            Widgets.DrawLineHorizontal(titleRowRect.x, titleRowRect.yMax, titleRowRect.width);
            GUI.color = Color.white;

            float cx = titleRowRect.x + 4f;
            Text.Font = GameFont.Tiny;
            GUI.color = new Color(0.65f, 0.55f, 0.45f);
            Widgets.Label(new Rect(cx, titleRowRect.y, rarityWidth, titleRowRect.height), "QING_Glossary_Col_Rarity".Translate());
            cx += rarityWidth;
            float nameW = titleRowRect.width - rarityWidth - sourceWidth - 10f;
            Widgets.Label(new Rect(cx, titleRowRect.y, nameW, titleRowRect.height), "QING_Glossary_Col_TraitName".Translate());
            cx += nameW;
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(new Rect(cx, titleRowRect.y, sourceWidth, titleRowRect.height), "QING_Glossary_Col_Source".Translate());
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;
            Text.Font = FontLevels[fontSizeLevel];

            listY = titleRowRect.yMax;

            Rect listRect = new(innerRect.x, listY, innerRect.width, innerRect.yMax - listY);
            float contentHeight = browserFilteredEntries.Count * rowHeight;
            Rect scrollRect = new(0f, 0f, listRect.width - 20f, Mathf.Max(contentHeight, listRect.height));

            Color prevColor = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, browserFadeAlpha);

            PushCustomScrollbarStyle();
            Widgets.BeginScrollView(listRect, ref browserScroll, scrollRect);
            PopCustomScrollbarStyle();

            GameFont bodyFont = FontLevels[fontSizeLevel];
            Text.Font = bodyFont;
            float curY = 0f;

            for (int i = 0; i < browserFilteredEntries.Count; i++)
            {
                var entry = browserFilteredEntries[i];
                Rect rowRect = new(0f, curY, scrollRect.width, rowHeight);

                if (i % 2 == 0)
                {
                    GUI.color = new Color(1f, 1f, 1f, 0.04f);
                    GUI.DrawTexture(rowRect, BaseContent.WhiteTex);
                    GUI.color = Color.white;
                }

                if (Mouse.IsOver(rowRect))
                {
                    GUI.color = HoverHighlightColor;
                    GUI.DrawTexture(rowRect, BaseContent.WhiteTex);
                    GUI.color = Color.white;
                }

                float rx = 4f;
                var (rarityTag, rarityColor) = GetRarityInfo(entry.rarity);
                Rect rarityRect = new(rx, curY + 7f, rarityWidth, 20f);
                GUI.color = rarityColor;
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(rarityRect, rarityTag);
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                Text.Font = bodyFont;
                rx += rarityWidth;

                string displayName = entry.degreeData.LabelCap;
                Rect nameRect = new(rx, curY + 2f, nameW, 30f);
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(nameRect, displayName);
                // 惰性取词器：只有鼠标悬停在该行时才构建 tooltip（原实现每帧每行都构建）。
                // 闭包捕获的是「本轮局部副本」，避免循环变量在下一轮被改写；
                // uniqueId 用「特性 shortHash + 等级」组合，保证悬停位置稳定、不同行不互相串扰。
                TraitDef tooltipDef = entry.def;
                TraitDegreeData tooltipData = entry.degreeData;
                string tooltipModName = entry.modName;
                TooltipHandler.TipRegion(nameRect,
                    () => GetTraitFullTooltip(tooltipDef, tooltipData, tooltipModName),
                    Gen.HashCombineInt(tooltipDef.shortHash, tooltipData.degree));
                Text.Anchor = TextAnchor.UpperLeft;
                rx += nameW;

                Rect sourceRect = new(rx, curY + 2f, sourceWidth, 30f);
                Text.Anchor = TextAnchor.MiddleLeft;
                GUI.color = new Color(0.6f, 0.6f, 0.65f);
                Text.Font = GameFont.Tiny;
                Widgets.Label(sourceRect, entry.modName);
                Text.Font = bodyFont;
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;

                curY += rowHeight;
            }

            float infoY = curY + 4f;
            Rect infoRect = new(0f, infoY, scrollRect.width, 22f);
            Text.Font = GameFont.Tiny;
            GUI.color = new Color(0.4f, 0.4f, 0.45f, 0.6f);
            Text.Anchor = TextAnchor.MiddleLeft;

            int totalCount = 0, setCount = 0;
            foreach (var def in DefDatabase<TraitDef>.AllDefsListForReading)
            {
                totalCount += def.degreeDatas.Count;
                foreach (var dd in def.degreeDatas)
                {
                    var r = TraitColorLoader.GetTraitRarityType(def, dd.degree);
                    if (r != RarityType.Unset) setCount++;
                }
            }
            Widgets.Label(infoRect, "QING_Glossary_StatsInfo".Translate(browserFilteredEntries.Count, totalCount, setCount));
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;
            Text.Font = bodyFont;

            Widgets.EndScrollView();
            GUI.color = prevColor;
        }

        private void DrawTraitBrowserFilter(Rect rect)
        {
            GUI.color = new Color(0.12f, 0.1f, 0.15f, 0.9f);
            GUI.DrawTexture(rect, BaseContent.WhiteTex);
            GUI.color = Color.white;

            Text.Font = GameFont.Tiny;
            float btnH = 22f;
            float btnY = rect.y + (rect.height - btnH) / 2f;
            float x = rect.x + 4f;

            string[] rarityLabels = ["QING_Glossary_Filter_All".Translate(), "B", "N", "R", "SR", "SSR", "UR"];
            for (int i = 0; i < rarityLabels.Length; i++)
            {
                int idx = i - 1;
                Rect btnRect = new(x, btnY, 30f, btnH);
                bool isActive = browserRarityFilter == idx;
                Color activeColor = isActive
                    ? (idx == -1 ? AccentColor : GetRarityInfo(FilterIndexToRarity(idx)).color)
                    : new Color(0.3f, 0.28f, 0.35f);

                GUI.color = activeColor;
                if (Widgets.ButtonText(btnRect, rarityLabels[i]))
                {
                    browserRarityFilter = idx;
                    browserNeedsRefresh = true;
                    browserFadeAlpha = 0.2f;
                }
                GUI.color = Color.white;
                x += 33f;
            }

            x += 4f;
            Rect unsetBtnRect = new(x, btnY, 40f, btnH);
            bool isUnsetActive = browserRarityFilter == -2;
            GUI.color = isUnsetActive ? Color.gray : new Color(0.25f, 0.25f, 0.3f);
            if (Widgets.ButtonText(unsetBtnRect, "QING_Glossary_Filter_Unset".Translate()))
            {
                browserRarityFilter = -2;
                browserNeedsRefresh = true;
                browserFadeAlpha = 0.2f;
            }
            GUI.color = Color.white;
            x += 44f;

            x += 4f;
            Rect sourceRect = new(x, btnY, 140f, btnH);
            GUI.color = new Color(0.3f, 0.28f, 0.35f);
            string sourceLabel = browserModFilter.Length > 18 ? browserModFilter.Substring(0, 18) + "…" : browserModFilter;
            if (Widgets.ButtonText(sourceRect, $"  {sourceLabel}"))
            {
                var options = new List<FloatMenuOption> { new("QING_Glossary_Filter_AllMods".Translate(), () => { browserModFilter = "All"; browserNeedsRefresh = true; browserFadeAlpha = 0.2f; }) };
                foreach (var s in browserModSources)
                    options.Add(new FloatMenuOption(s, () => { browserModFilter = s; browserNeedsRefresh = true; browserFadeAlpha = 0.2f; }));
                Find.WindowStack.Add(new FloatMenu(options));
            }
            GUI.color = Color.white;
            x += 148f;

            float searchW = rect.xMax - x - 4f;
            if (searchW < 80f) searchW = 80f;
            Rect searchRect = new(x, btnY, searchW, btnH);
            GUI.color = new Color(0.15f, 0.15f, 0.18f, 0.9f);
            GUI.DrawTexture(searchRect, BaseContent.WhiteTex);
            GUI.color = Color.white;

            string prevSearch = browserSearchText;
            browserSearchText = Widgets.TextField(searchRect, browserSearchText);
            if (browserSearchText != prevSearch)
            {
                browserNeedsRefresh = true;
                browserFadeAlpha = 0.2f;
            }

            if (string.IsNullOrEmpty(browserSearchText))
            {
                Text.Anchor = TextAnchor.MiddleLeft;
                GUI.color = new Color(0.4f, 0.4f, 0.45f);
                Widgets.Label(new Rect(searchRect.x + 4f, searchRect.y, searchRect.width - 4f, searchRect.height), "QING_Glossary_SearchPlaceholder".Translate());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
            }

            Text.Font = FontLevels[fontSizeLevel];
        }

        private void DrawBreadcrumb(Rect rect, BookPage page)
        {
            var breadcrumbs = new List<BookPage>();
            var cur = page;
            while (cur != null)
            {
                breadcrumbs.Insert(0, cur);
                cur = cur.parentId != null ? BookContentDef.GetPage(cur.parentId) : null;
            }

            Text.Font = GameFont.Tiny;
            float x = rect.x;
            for (int i = 0; i < breadcrumbs.Count; i++)
            {
                var bp = breadcrumbs[i];
                string label = bp.DisplayLabel.Length > 12 ? bp.DisplayLabel.Substring(0, 12) + "…" : bp.DisplayLabel;
                Vector2 size = Text.CalcSize(label);
                Rect crumbRect = new(x, rect.y, size.x + 4f, rect.height);

                GUI.color = i < breadcrumbs.Count - 1
                    ? new Color(0.5f, 0.45f, 0.35f, 0.8f)
                    : new Color(0.85f, 0.8f, 0.65f, 1f);
                Widgets.Label(crumbRect, label);
                GUI.color = Color.white;
                x += size.x + 4f;

                if (i < breadcrumbs.Count - 1)
                {
                    string sep = " > ";
                    Vector2 sepSize = Text.CalcSize(sep);
                    GUI.color = new Color(0.4f, 0.35f, 0.25f, 0.6f);
                    Widgets.Label(new Rect(x, rect.y, sepSize.x, rect.height), sep);
                    GUI.color = Color.white;
                    x += sepSize.x;
                }
            }
            Text.Font = GameFont.Small;
        }

        private void DrawNavBar(Rect rect)
        {
            GUI.color = new Color(0.12f, 0.1f, 0.14f, 0.92f);
            GUI.DrawTexture(rect, BaseContent.WhiteTex);
            GUI.color = Color.white;

            GUI.color = SeparatorColor;
            Widgets.DrawLineHorizontal(rect.x, rect.y, rect.width);
            GUI.color = Color.white;

            float btnHeight = 28f;
            float btnY = rect.y + (rect.height - btnHeight) / 2f;
            var prev = BookContentDef.GetPrevPage(currentPageId);
            var next = BookContentDef.GetNextPage(currentPageId);
            float centerX = rect.x + rect.width / 2f;

            Rect prevRect = new(centerX - 180f, btnY, 130f, btnHeight);
            GUI.color = prev != null ? AccentColor : new Color(0.3f, 0.3f, 0.3f);
            if (prev != null && Widgets.ButtonText(prevRect, "◀  " + "QING_GlossaryBook_Prev".Translate()))
                NavigateTo(prev.id);
            GUI.color = Color.white;

            Rect homeRect = new(centerX - 45f, btnY, 90f, btnHeight);
            GUI.color = new Color(0.6f, 0.55f, 0.4f);
            if (Widgets.ButtonText(homeRect, "QING_GlossaryBook_Home".Translate()))
                NavigateTo("ch1_author");
            GUI.color = Color.white;

            Rect nextRect = new(centerX + 50f, btnY, 130f, btnHeight);
            GUI.color = next != null ? AccentColor : new Color(0.3f, 0.3f, 0.3f);
            if (next != null && Widgets.ButtonText(nextRect, "QING_GlossaryBook_Next".Translate() + "  ▶"))
                NavigateTo(next.id);
            GUI.color = Color.white;

            float fontSizeY = rect.y + (rect.height - 24f) / 2f;
            Rect fontDownRect = new(rect.xMax - 90f, fontSizeY, 28f, 24f);
            GUI.color = AccentColor;
            if (Widgets.ButtonText(fontDownRect, "A⁻"))
                fontSizeLevel = Mathf.Max(0, fontSizeLevel - 1);
            GUI.color = Color.white;

            Rect fontLabelRect = new(rect.xMax - 58f, fontSizeY, 30f, 24f);
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = new Color(0.5f, 0.5f, 0.6f);
            Text.Font = GameFont.Tiny;
            string[] fontLabels = ["QING_Glossary_Font_Small".Translate(), "QING_Glossary_Font_Medium".Translate(), "QING_Glossary_Font_Large".Translate()];
            if (Widgets.ButtonText(fontLabelRect, fontLabels[fontSizeLevel], false, false))
                fontSizeLevel = 1;
            Text.Font = GameFont.Small;
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;

            Rect fontUpRect = new(rect.xMax - 28f, fontSizeY, 28f, 24f);
            GUI.color = AccentColor;
            if (Widgets.ButtonText(fontUpRect, "A⁺"))
                fontSizeLevel = Mathf.Min(FontLevels.Length - 1, fontSizeLevel + 1);
            GUI.color = Color.white;
        }

        // ==================== 导航 & 缓存 ====================

        private void NavigateTo(string pageId)
        {
            if (pageId == currentPageId) return;
            if (BookContentDef.GetPage(pageId) == null) return;

            currentPageId = pageId;
            EnsurePageCached(pageId);
            contentScrollTargetY = 0f;
            contentSmoothScrollActive = true;
        }

        private void EnsurePageCached(string pageId)
        {
            if (mdCache.ContainsKey(pageId)) return;
            var page = BookContentDef.GetPage(pageId);
            if (page == null) { mdCache[pageId] = null; return; }

            if (page.IsSectionHeader)
            {
                mdCache[pageId] = GenerateTocContent(page);
                return;
            }
            if (page.IsDataPage)
            {
                mdCache[pageId] = [];
                return;
            }

            string mdText = BookContentDef.LoadMdContent(pageId);
            mdCache[pageId] = mdText != null ? MarkdownRenderer.Parse(mdText) : null;
        }

        private static List<MarkdownLine> GenerateTocContent(BookPage chapter)
        {
            // 玩家可见：标题与目录项一律改用 DisplayLabel（内部走 labelKey.Translate()），
            // 否则 BookPage 构造函数里写死的中文 label 会直接暴露给英文玩家
            if (chapter.children.Count == 0)
                return MarkdownRenderer.Parse($"# {chapter.DisplayLabel}\n\n{"QING_GlossaryBook_NoSubpages".Translate()}");

            string md = $"# {chapter.DisplayLabel}\n\n**{"QING_GlossaryBook_ContainsFollowing".Translate()}**\n\n";
            foreach (var child in chapter.children)
            {
                md += $"{(child.depth == 2 ? "  " : "")}- **{child.DisplayLabel}**\n";
                foreach (var grandchild in child.children)
                    md += $"    - {grandchild.DisplayLabel}\n";
            }
            return MarkdownRenderer.Parse(md);
        }

        // ==================== 背景纹理 & 滚动条 ====================

        private void DrawBackgroundTexture(Rect rect)
        {
            try
            {
                GUI.color = new Color(1f, 1f, 1f, 0.06f);
                GUI.DrawTexture(rect, TexUI.GrayTextBG);
                GUI.color = Color.white;
            }
            catch { }
        }

        private void PushCustomScrollbarStyle()
        {
            if (customVerticalScrollbar == null)
            {
                customVerticalScrollbar = new GUIStyle(GUI.skin.verticalScrollbar);
                customVerticalScrollbarThumb = new GUIStyle(GUI.skin.verticalScrollbarThumb);

                Texture2D thumbTex = SolidColorTexture(ScrollbarThumbColor);
                customVerticalScrollbarThumb.normal.background = thumbTex;
                customVerticalScrollbarThumb.hover.background = thumbTex;
                customVerticalScrollbarThumb.active.background = thumbTex;
                customVerticalScrollbarThumb.fixedWidth = 8f;

                Texture2D trackTex = SolidColorTexture(ScrollbarTrackColor);
                customVerticalScrollbar.normal.background = trackTex;
                customVerticalScrollbar.hover.background = trackTex;
                customVerticalScrollbar.active.background = trackTex;
                customVerticalScrollbar.fixedWidth = 8f;
            }

            GUI.skin.verticalScrollbar = customVerticalScrollbar;
            GUI.skin.verticalScrollbarThumb = customVerticalScrollbarThumb;
        }

        private void PopCustomScrollbarStyle()
        {
            GUI.skin.verticalScrollbar = null;
            GUI.skin.verticalScrollbarThumb = null;
        }

        private static Texture2D SolidColorTexture(Color color)
        {
            Texture2D tex = new(1, 1);
            tex.SetPixel(0, 0, color);
            tex.Apply();
            return tex;
        }

        // ==================== 浏览器辅助（与之前完全一致） ====================

        private void RefreshBrowserModSources()
        {
            var sources = new HashSet<string>();
            foreach (var def in DefDatabase<TraitDef>.AllDefsListForReading)
            {
                string name = def.modContentPack?.Name ?? "Unknown";
                if (name != "Unknown") sources.Add(name);
            }
            browserModSources = [.. sources.OrderBy(s => s)];
        }

        private void RefreshBrowserFilter()
        {
            browserFilteredEntries.Clear();
            foreach (var def in DefDatabase<TraitDef>.AllDefsListForReading)
            {
                foreach (var degreeData in def.degreeDatas)
                {
                    var rarity = TraitColorLoader.GetTraitRarityType(def, degreeData.degree);
                    if (browserRarityFilter >= 0)
                    {
                        if (rarity != FilterIndexToRarity(browserRarityFilter)) continue;
                    }
                    else if (browserRarityFilter == -2)
                    {
                        if (rarity != RarityType.Unset) continue;
                    }

                    if (browserModFilter != "All" && (def.modContentPack?.Name ?? "Unknown") != browserModFilter)
                        continue;

                    if (!string.IsNullOrEmpty(browserSearchText))
                    {
                        string s = browserSearchText.ToLower();
                        if (!degreeData.LabelCap.ToLower().Contains(s) &&
                            (degreeData.description == null || !degreeData.description.ToLower().Contains(s)))
                            continue;
                    }

                    browserFilteredEntries.Add(new TraitBrowserEntry
                    {
                        def = def,
                        degreeData = degreeData,
                        rarity = rarity,
                        modName = def.modContentPack?.Name ?? "Unknown"
                    });
                }
            }

            browserFilteredEntries.Sort((a, b) =>
            {
                int ra = GetRaritySortOrder(a.rarity), rb = GetRaritySortOrder(b.rarity);
                if (ra != rb) return ra.CompareTo(rb);
                int cmp = string.Compare(a.def.defName, b.def.defName, StringComparison.Ordinal);
                return cmp != 0 ? cmp : a.degreeData.degree.CompareTo(b.degreeData.degree);
            });

            browserNeedsRefresh = false;
        }

        private static RarityType FilterIndexToRarity(int filterIndex) => filterIndex switch
        {
            0 => RarityType.B,
            1 => RarityType.N,
            2 => RarityType.R,
            3 => RarityType.SR,
            4 => RarityType.SSR,
            5 => RarityType.UR,
            _ => RarityType.Unset
        };

        private static int GetRaritySortOrder(RarityType rarity) => rarity switch
        {
            RarityType.B => 0,
            RarityType.N => 1,
            RarityType.R => 2,
            RarityType.SR => 3,
            RarityType.SSR => 4,
            RarityType.UR => 5,
            _ => 9
        };

        private static (string tag, Color color) GetRarityInfo(RarityType rarity)
        {
            if (rarity == RarityType.Unset) return ("[?]", Color.gray);
            var def = TraitRarityDefCache.GetRarityDef(rarity);
            if (def != null)
            {
                string label = def.label.Length > 6 ? def.label.Substring(0, 6) : def.label;
                return ($"[{label}]", def.GetColor());
            }
            return rarity switch
            {
                RarityType.B => ("[B]", new Color(0.54f, 0.54f, 0.54f)),
                RarityType.N => ("[N]", Color.white),
                RarityType.R => ("[R]", new Color(0.12f, 0.56f, 1f)),
                RarityType.SR => ("[SR]", new Color(0.61f, 0.19f, 1f)),
                RarityType.SSR => ("[SSR]", new Color(1f, 0.65f, 0f)),
                RarityType.UR => ("[UR]", new Color(1f, 0.19f, 0.19f)),
                _ => ("[?]", Color.gray)
            };
        }

        /// <summary>
        /// 获取特性完整 tooltip（带缓存）。
        /// 由 TooltipHandler 的惰性取词器调用 —— 鼠标不悬停就不会进这里。
        /// </summary>
        private string GetTraitFullTooltip(TraitDef def, TraitDegreeData data, string modName)
        {
            // 防御：Def 可能因模组重载而失效，此时不缓存，直接走兜底文案
            if (def == null || data == null)
            {
                return BuildFallbackGlossaryDescription(def, data, modName);
            }

            var key = (def, data.degree, modName ?? "");
            if (traitTooltipCache.TryGetValue(key, out string cached))
            {
                return cached;
            }

            string result = BuildTraitFullTooltip(def, data, modName);

            // 简单容量控制：到达上限先整体清空（模组重载 Def 后旧条目也会因此失效）
            if (traitTooltipCache.Count >= TraitTooltipCacheLimit)
            {
                traitTooltipCache.Clear();
            }

            traitTooltipCache[key] = result;
            return result;
        }

        /// <summary>
        /// 实际构建逻辑（原 GetTraitFullTooltip 的方法体，仅在缓存未命中时执行）。
        /// </summary>
        private string BuildTraitFullTooltip(TraitDef def, TraitDegreeData data, string modName)
        {
            try
            {
                Pawn pawn = GetTooltipPlaceholderPawn();
                Trait trait = new(def, data.degree, false);
                string tip = trait.TipString(pawn);
                if (!string.IsNullOrEmpty(tip) && tip.Trim().Length >= 10)
                {
                    tip = FormatGlossaryDescription(tip);
                    System.Text.StringBuilder sb = new();
                    sb.Append(tip);
                    if (def.conflictingTraits?.Count > 0)
                    {
                        sb.AppendLine();
                        sb.AppendLine();
                        sb.AppendLine("QING_Glossary_Tip_ConflictingTraits".Translate().Colorize(Color.yellow));
                        var labels = def.conflictingTraits.Where(c => c != null).Select(GetConflictTraitLabel).Where(l => !string.IsNullOrEmpty(l));
                        sb.AppendLine($"  - {string.Join("、", labels)}");
                    }
                    sb.AppendLine();
                    sb.AppendLine($"<color=#888888>{"QING_Glossary_Tip_Source".Translate()}: {modName} | {def.defName}</color>");
                    return sb.ToString();
                }
            }
            catch { }
            return BuildFallbackGlossaryDescription(def, data, modName);
        }

        private static string BuildFallbackGlossaryDescription(TraitDef def, TraitDegreeData data, string modName)
        {
            // 防御：Def 或等级数据缺失时（模组重载 Def 导致引用失效等）不要往下走，
            // 否则 data.description / def.forcedPassions / def.disabledWorkTags 会抛 NullReferenceException
            if (def == null || data == null)
            {
                return def?.description ?? data?.description ?? "";
            }

            System.Text.StringBuilder sb = new();
            string desc = data.description ?? def.description ?? "";
            sb.Append(FormatGlossaryDescription(desc));

            bool hasStats = data.skillGains.Count > 0 ||
                            (data.statOffsets != null && data.statOffsets.Count > 0) ||
                            (data.statFactors != null && data.statFactors.Count > 0) ||
                            !Mathf.Approximately(data.hungerRateFactor, 1f) ||
                            !Mathf.Approximately(data.painFactor, 1f);
            if (hasStats) { sb.AppendLine(); sb.AppendLine(); }

            foreach (var sg in data.skillGains)
                sb.AppendLine($"  · {sg.skill.LabelCap}: <color={(sg.amount > 0 ? "#00FF00" : "#FF0000")}>{sg.amount.ToStringWithSign()}</color>");

            if (data.statOffsets != null)
                foreach (var off in data.statOffsets)
                    sb.AppendLine($"  · {off.stat.LabelCap}: <color={(off.ValueToStringAsOffset.StartsWith("+") ? "#00FF00" : "#FF0000")}>{off.ValueToStringAsOffset}</color>");

            if (data.statFactors != null)
                foreach (var fac in data.statFactors)
                    sb.AppendLine($"  · {fac.stat.LabelCap}: <color={(fac.ToStringAsFactor.Contains("+") ? "#00FF00" : "#FF0000")}>{fac.ToStringAsFactor}</color>");

            if (!Mathf.Approximately(data.hungerRateFactor, 1f))
                sb.AppendLine($"  · {"HungerRate".Translate().CapitalizeFirst()}: <color={(data.hungerRateFactor < 1f ? "#00FF00" : "#FF0000")}>{data.hungerRateFactor.ToStringByStyle(ToStringStyle.PercentOne, ToStringNumberSense.Factor)}</color>");
            if (!Mathf.Approximately(data.painFactor, 1f))
                sb.AppendLine($"  · {"Pain".Translate().CapitalizeFirst()}: <color={(data.painFactor < 1f ? "#00FF00" : "#FF0000")}>{data.painFactor.ToStringByStyle(ToStringStyle.PercentOne, ToStringNumberSense.Factor)}</color>");

            if (def.forcedPassions?.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("QING_Glossary_Tip_ForcedPassions".Translate().Colorize(Color.yellow));
                foreach (var s in def.forcedPassions) sb.AppendLine($"  - {s.LabelCap}");
            }
            if (def.disabledWorkTags != WorkTags.None)
            {
                sb.AppendLine();
                sb.AppendLine("QING_Glossary_Tip_DisabledWork".Translate().Colorize(Color.yellow));
                foreach (WorkTags tag in Enum.GetValues(typeof(WorkTags)))
                    if (tag != WorkTags.None && def.disabledWorkTags.HasFlag(tag))
                        sb.AppendLine($"  - {("WorkTag_" + tag).Translate()}");
            }
            var imm = def.GetModExtension<TraitHediffImmunityExtension>();
            if (imm?.immuneHediffs?.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("QING_Glossary_Tip_ImmuneHediffs".Translate().Colorize(Color.yellow));
                sb.AppendLine($"  - {string.Join("、", imm.immuneHediffs.Where(h => h != null).Select(h => h.LabelCap))}");
            }
            if (def.conflictingTraits?.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("QING_Glossary_Tip_ConflictingTraits".Translate().Colorize(Color.yellow));
                var labels = def.conflictingTraits.Where(c => c != null).Select(GetConflictTraitLabel).Where(l => !string.IsNullOrEmpty(l));
                sb.AppendLine($"  - {string.Join("、", labels)}");
            }
            sb.AppendLine();
            sb.AppendLine($"<color=#888888>{"QING_Glossary_Tip_Source".Translate()}: {modName} | {def.defName}</color>");
            return sb.ToString();
        }

        private static Pawn CreateTemporaryPawnForTooltip()
        {
            Pawn p = new() { Name = new NameSingle("QING_Placeholder_PawnNameDef".Translate()), gender = Gender.Male };
            p.story = new(p) { traits = new(p) };
            p.ageTracker = new(p);
            p.health = new(p);
            p.needs = new(p);
            p.skills = new(p);
            if (p.skills != null)
            {
                p.skills.skills = [];
                foreach (SkillDef sd in DefDatabase<SkillDef>.AllDefs)
                    p.skills.skills.Add(new SkillRecord(p, sd));
            }
            p.health.hediffSet = new HediffSet(p);
            p.abilities = new(p);
            p.ideo = new(p);
            try { p.genes = new(p); } catch { }
            p.psychicEntropy = new(p);
            return p;
        }

        /// <summary>
        /// 惰性获取 tooltip 占位 Pawn：首次调用创建，之后一直复用。
        /// 只在 UI 线程的 tooltip 取词路径上调用，无需加锁。
        /// </summary>
        private Pawn GetTooltipPlaceholderPawn()
        {
            if (tooltipPlaceholderPawn == null)
            {
                tooltipPlaceholderPawn = CreateTemporaryPawnForTooltip();
            }
            return tooltipPlaceholderPawn;
        }

        private static string FormatGlossaryDescription(string input) =>
            input?.Replace("{PAWN_nameDef}", "QING_Placeholder_PawnNameDef".Translate())
                 .Replace("{PAWN_pronoun}", "QING_Placeholder_PawnPronoun".Translate())
                 .Replace("{PAWN_possessive}", "QING_Placeholder_PawnPossessive".Translate())
                 .Replace("{PAWN_objective}", "QING_Placeholder_PawnObjective".Translate())
                 .Replace("[PAWN_nameDef]", "QING_Placeholder_PawnNameDef".Translate())
                 .Replace("[PAWN_pronoun]", "QING_Placeholder_PawnPronoun".Translate())
                 .Replace("[PAWN_possessive]", "QING_Placeholder_PawnPossessive".Translate())
                 .Replace("[PAWN_objective]", "QING_Placeholder_PawnObjective".Translate()) ?? "";

        private static string GetConflictTraitLabel(TraitDef traitDef)
        {
            if (traitDef == null) return "";
            if (traitDef.degreeDatas?.Count > 0 && !string.IsNullOrEmpty(traitDef.degreeDatas[0].LabelCap))
                return traitDef.degreeDatas[0].LabelCap;
            return !string.IsNullOrEmpty(traitDef.LabelCap) ? traitDef.LabelCap : traitDef.defName;
        }
    }
}