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
    /// 青的更多特性说明书 — 主窗口（书卷风）
    ///
    /// 外观由 QingBookWindowDrawing 通过 1.7 的 IWindowDrawing 整体接管：
    /// 皮革封面 + 纸面 + 烫金描边 + 四角角标全部画在背景层，
    /// 本类只负责「纸面内部的版面」，不再自己画任何边框。
    ///
    /// 版面：标题带 → 左目录 / 右内容 → 底部导航（页脚装饰在 LateWindowOnGUI）。
    /// </summary>
    public class Window_GlossaryBook : Window
    {
        // ==================== 常量 ====================
        private const float SidebarWidth = 250f;
        private const float NavBarHeight = 34f;
        private const float BreadcrumbHeight = 24f;
        private const float SectionIndent = 14f;

        /// <summary>纸面内边距（纸面本身已由绘制层让出 BookMargin，这里只是纸内的呼吸空）</summary>
        private const float Pad = 10f;

        /// <summary>
        /// 目录行高按层级递减：章节标题要压得住场，三级条目要紧凑。
        /// 旧实现三级一律 28px —— 29 项排下来分不出主次，是「乱」的主要来源。
        /// </summary>
        private static float GetItemHeight(int depth) => depth switch
        {
            0 => 30f,
            1 => 24f,
            _ => 21f,
        };

        // 配色一律直取 QingBookTheme（暖皮革 + 烫金），见 QingBookTheme_书卷主题令牌.cs。
        // 旧实现在这里硬编码了 10 个色值（暖铜 + 冷蓝灰混搭），其中 DrawTitleAccent 还带一段
        // 全工程孤例的紫色 —— 那些色值已全部删除，不要在这里重新引入局部色。

        // ==================== 状态 ====================
        private string currentPageId = "ch1_author";
        private int fontSizeLevel = 1;
        private static readonly GameFont[] FontLevels = [GameFont.Tiny, GameFont.Small, GameFont.Medium];

        private Vector2 sidebarScroll;
        private Vector2 contentScroll;
        private readonly Dictionary<string, List<MarkdownLine>> mdCache = [];

        /// <summary>
        /// 正文内链回调。缓存在字段里而不是每帧写 lambda ——
        /// 每帧新建委托会给 UI 线程添一次无谓的 GC 分配。
        /// </summary>
        private Action<string> markdownLinkHandler;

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

        /// <summary>页脚统计缓存：全部特性等级数</summary>
        private int cachedTotalDegreeCount;

        /// <summary>页脚统计缓存：已配置稀有度的等级数</summary>
        private int cachedSetDegreeCount;

        /// <summary>统计缓存是否已计算。Def 在运行中不变，算一次够用</summary>
        private bool statsCacheValid;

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

        /// <summary>Push 时保存的原始滚动条样式，Pop 时原样还原（旧实现置 null，会砸掉全局 skin）</summary>
        private GUIStyle previousVerticalScrollbar;
        private GUIStyle previousVerticalScrollbarThumb;

        /// <summary>
        /// 用书卷风绘制器替换原版默认绘制。
        /// 1.7 的 Window 构造接受 IWindowDrawing，注入后窗口背景/关闭按钮/剪裁组
        /// 全部走我们的实现 —— 不需要 Harmony，也不影响任何原版窗口。
        /// </summary>
        public Window_GlossaryBook() : base(new QingBookWindowDrawing())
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

        /// <summary>
        /// 窗口内缩距离必须与绘制层的皮革环宽度一致：
        /// 绘制层把纸面画在 rect.ContractedBy(BookMargin) 上，
        /// 这里返回同一个值，DoWindowContents 收到的就是纸面内的局部坐标。
        /// </summary>
        protected override float Margin => QingBookTheme.BookMargin;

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

            // 背景（皮革封面 + 纸面 + 烫金边 + 角标）已由 QingBookWindowDrawing 在
            // DoWindowContents 之前画好，这里**绝不能再铺一层底色** ——
            // 旧实现就是在这一步用不透明面板色盖掉了原版窗口背景。

            // ── 标题带 ──
            Rect titleRect = new(inRect.x + Pad, inRect.y + 5f, inRect.width - Pad * 2f, 30f);
            DrawTitleBar(titleRect);

            // 标题下的烫金分隔线：用三段渐隐代替旧实现的「三分之一紫、两侧铜」色带，
            // 中间亮、两端自然消失，视觉上像烫印的压痕而不是贴上去的标签。
            QingUI.FadeLine(
                inRect.x + Pad,
                titleRect.yMax + 3f,
                inRect.width - Pad * 2f,
                QingBookTheme.GildingDim);

            float belowTitle = titleRect.yMax + 12f;
            float bodyBottom = inRect.yMax - NavBarHeight - Pad;
            float bodyHeight = bodyBottom - belowTitle;

            // ── 左：目录 ──
            Rect sidebarRect = new(inRect.x + Pad, belowTitle, SidebarWidth, bodyHeight);
            DrawSidebar(sidebarRect);

            // ── 右：内容 ──
            // 不再画竖直分隔线：侧栏底色(PaperBgAlt)与内容底色(PaperBg)差 0.045 明度，
            // 靠明度差分区比画一条线干净得多。
            float contentX = sidebarRect.xMax + 10f;
            Rect contentArea = new(contentX, belowTitle, inRect.xMax - contentX - Pad, bodyHeight);

            var currentPage = BookContentDef.GetPage(currentPageId);
            if (currentPage != null && currentPage.pageType == "trait_browser")
                DrawTraitBrowser(contentArea);
            else
                DrawContentArea(contentArea);

            // ── 底部导航 ──
            Rect navRect = new(inRect.x + Pad, inRect.yMax - NavBarHeight - 2f, inRect.width - Pad * 2f, NavBarHeight);
            DrawNavBar(navRect);
        }

        /// <summary>
        /// 窗口页脚：纸面底部居中的一小段烫金装饰线。
        /// 挂在 Window.LateWindowOnGUI 上 —— 1.7 会在内容剪裁组结束后调用，
        /// 正好可以在纸面最下沿补一笔书脚的收束感，不占内容空间。
        /// </summary>
        protected override void LateWindowOnGUI(Rect inRect)
        {
            if (inRect.width < 80f)
            {
                return;
            }

            float cx = inRect.center.x;
            float y = inRect.yMax - 0.5f;
            Widgets.DrawBoxSolid(new Rect(cx - 28f, y, 56f, 1f), QingBookTheme.GildingDim);
            Widgets.DrawBoxSolid(new Rect(cx - 3f, y - 2f, 6f, 5f), QingBookTheme.Gilding);
        }

        /// <summary>
        /// 标题带。
        ///
        /// 旧实现在这里铺了一块 (0.18,0.14,0.1,0.9) 的不透明底板，等于在纸面上贴了张纸条。
        /// 现在直接写在纸面上：文字居中，两端各一道渐隐短横线向外延伸 ——
        /// 烫金印在纸上的观感，而不是「标题栏」这种 UI 原件。
        /// </summary>
        private void DrawTitleBar(Rect rect)
        {
            Color prevColor = GUI.color;
            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;

            string title = "QING_GlossaryBook_Title".Translate();

            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = QingBookTheme.TextHeading;
            Widgets.Label(rect, title);
            Vector2 size = Text.CalcSize(title);

            // 两侧装饰横线：从标题文字外侧 12px 起，向纸面边缘渐隐
            float lineY = rect.center.y;
            float leftStart = rect.center.x - size.x * 0.5f - 12f;
            float rightStart = rect.center.x + size.x * 0.5f + 12f;

            DrawFlourishLeft(rect.x + 8f, lineY, leftStart - (rect.x + 8f));
            DrawFlourishRight(rightStart, lineY, rect.xMax - 8f - rightStart);

            GUI.color = prevColor;
            Text.Font = prevFont;
            Text.Anchor = prevAnchor;
        }

        /// <summary>标题左侧装饰线：靠标题一端亮，向外渐隐</summary>
        private static void DrawFlourishLeft(float x, float y, float width)
        {
            if (width <= 2f)
            {
                return;
            }

            Widgets.DrawBoxSolid(new Rect(x + width * 0.45f, y, width * 0.55f, 1f), QingBookTheme.GildingDim);
            Widgets.DrawBoxSolid(new Rect(x, y, width * 0.45f, 1f), QingBookTheme.SeparatorIn);
            Widgets.DrawBoxSolid(new Rect(x + width - 2f, y - 1f, 2f, 3f), QingBookTheme.Gilding);
        }

        /// <summary>标题右侧装饰线：镜像</summary>
        private static void DrawFlourishRight(float x, float y, float width)
        {
            if (width <= 2f)
            {
                return;
            }

            Widgets.DrawBoxSolid(new Rect(x, y, width * 0.55f, 1f), QingBookTheme.GildingDim);
            Widgets.DrawBoxSolid(new Rect(x + width * 0.55f, y, width * 0.45f, 1f), QingBookTheme.SeparatorIn);
            Widgets.DrawBoxSolid(new Rect(x, y - 1f, 2f, 3f), QingBookTheme.Gilding);
        }

        /// <summary>
        /// 左侧目录。
        ///
        /// 旧实现的问题：29 个条目一律 28px 行高、一律同款底色、章节标题不可点却和
        /// 可点条目长得一模一样 —— 扫一眼分不出层级，只觉得「乱」。
        ///
        /// 现在：① 行高按层级递减（章 30 / 节 24 / 三级 21）；② 章节带序号并在行前留空；
        /// ③ 只有三级条目有悬停反馈（能点的才有反馈）；④ 当前项用 3px 烫金竖条标记，
        /// 而不是整块高亮 —— 整块高亮会和「悬停」抢注意力。
        /// </summary>
        private void DrawSidebar(Rect rect)
        {
            // 侧栏做成「嵌进纸面的凹槽」：比纸面亮一档 + 1px 近黑压边
            Widgets.DrawBoxSolidWithOutline(rect, QingBookTheme.PaperBgAlt, QingBookTheme.InkEdge, 1);

            Color prevColor = GUI.color;
            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;

            // ── 表头 ──
            Rect headerRect = new(rect.x + 10f, rect.y + 7f, rect.width - 20f, 18f);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = QingBookTheme.TextMuted;
            Widgets.Label(headerRect, "QING_GlossaryBook_SidebarTitle".Translate());

            Widgets.DrawBoxSolid(
                new Rect(headerRect.x, headerRect.yMax + 3f, headerRect.width, 1f),
                QingBookTheme.SeparatorIn);

            // ── 列表 ──
            float listTop = headerRect.yMax + 9f;
            Rect viewport = new(rect.x + 1f, listTop, rect.width - 2f, rect.yMax - listTop - 1f);

            // 先算内容总高（行高按层级 + 章节之间 6px 留白）
            float totalHeight = 4f;
            foreach (var page in BookContentDef.AllPages)
            {
                totalHeight += GetItemHeight(page.depth);
                if (page.depth == 0)
                {
                    totalHeight += 6f;
                }
            }

            float viewWidth = viewport.width - QingTheme.ScrollbarW;
            Rect viewRect = new(0f, 0f, viewWidth, totalHeight);

            PushCustomScrollbarStyle();
            Widgets.BeginScrollView(viewport, ref sidebarScroll, viewRect);
            PopCustomScrollbarStyle();

            float curY = 4f;
            int chapterNo = 0;
            bool firstSection = true;

            foreach (var page in BookContentDef.AllPages)
            {
                bool isSection = page.depth == 0;

                if (isSection)
                {
                    if (!firstSection)
                    {
                        curY += 6f;
                    }

                    firstSection = false;
                    chapterNo++;
                }

                float itemHeight = GetItemHeight(page.depth);
                float indent = page.depth * SectionIndent;
                Rect itemRect = new(indent, curY, viewWidth - indent, itemHeight);

                bool isActive = page.id == currentPageId;
                bool isHover = !isSection && Mouse.IsOver(itemRect);

                // 当前项：淡烫金底 + 左 3px 竖条
                if (isActive)
                {
                    Widgets.DrawBoxSolid(itemRect, QingBookTheme.RowActiveBg);
                    Widgets.DrawBoxSolid(new Rect(itemRect.x, itemRect.y, 3f, itemRect.height), QingBookTheme.Gilding);
                }
                else if (isHover)
                {
                    Widgets.DrawBoxSolid(itemRect, QingBookTheme.RowHoverBg);
                }

                if (isSection)
                {
                    // 章节序号：两位数字，弱烫金色，作为「卷次」的视觉锚点
                    Text.Font = GameFont.Tiny;
                    GUI.color = QingBookTheme.GildingDim;
                    Widgets.Label(new Rect(itemRect.x + 4f, itemRect.y, 20f, itemHeight), chapterNo.ToString("00"));

                    Text.Font = GameFont.Small;
                    GUI.color = isActive ? QingBookTheme.TextHover : QingBookTheme.TextHeading;
                    Widgets.Label(
                        new Rect(itemRect.x + 26f, itemRect.y, itemRect.width - 30f, itemHeight),
                        page.DisplayLabel);
                }
                else
                {
                    Text.Font = GameFont.Tiny;
                    GUI.color = isActive
                        ? QingBookTheme.TextHover
                        : (isHover ? QingBookTheme.TextBody : QingBookTheme.TextDim);
                    Widgets.Label(
                        new Rect(itemRect.x + 10f, itemRect.y, itemRect.width - 14f, itemHeight),
                        page.DisplayLabel);
                }

                if (!isSection && Widgets.ButtonInvisible(itemRect))
                {
                    NavigateTo(page.id);
                }

                curY += itemHeight;
            }

            Widgets.EndScrollView();

            GUI.color = prevColor;
            Text.Font = prevFont;
            Text.Anchor = prevAnchor;
        }

        private void DrawContentArea(Rect rect)
        {
            // 内容区不再铺自己的底色：纸面就是内容区，多铺一层会把侧栏的明度差抹平，
            // 那正是旧版「整个窗口糊成一块」的根源。
            // 旧实现还会在纸面上叠一层 TexUI.GrayTextBG 噪点（α=0.06），
            // 那是深色噪点贴图，压在暖褐纸面上等于撒了一层灰 —— 已移除。

            Rect innerRect = rect.ContractedBy(Pad);

            // 右侧留出滚动条宽度，否则末行会被滚动条压住
            innerRect.width -= QingTheme.ScrollbarW;

            var currentPage = BookContentDef.GetPage(currentPageId);
            if (currentPage == null) return;

            Rect breadRect = new(innerRect.x, innerRect.y, innerRect.width, BreadcrumbHeight);
            DrawBreadcrumb(breadRect, currentPage);

            float contentY = breadRect.yMax + 6f;
            Rect mdRect = new(innerRect.x, contentY, innerRect.width, innerRect.yMax - contentY);

            if (mdCache.TryGetValue(currentPageId, out var lines) && lines != null && lines.Count > 0)
            {
                // 通过作用域注入「书卷暖色 + 当前字号 + 内链回调」，出作用域自动还原。
                // 老代码是直接裸赋值 MarkdownRenderer.BodyFont / OnLinkClicked ——
                // 那两个都是静态字段，关掉这本手册之后，设置面板里的作者说明
                // 会沿用这里的字号和回调，属于跨界面污染。
                using (new MarkdownRenderer.Scope(
                    font: FontLevels[fontSizeLevel],
                    onLinkClicked: markdownLinkHandler ??= HandleMarkdownLink,
                    palette: MarkdownPalette.Book))
                {
                    PushCustomScrollbarStyle();
                    MarkdownRenderer.Render(mdRect, lines, ref contentScroll);
                    PopCustomScrollbarStyle();
                }
            }
            else
            {
                Color prevColor = GUI.color;
                TextAnchor prevAnchor = Text.Anchor;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = QingBookTheme.TextMuted;
                Widgets.Label(mdRect, "QING_GlossaryBook_Placeholder".Translate());
                GUI.color = prevColor;
                Text.Anchor = prevAnchor;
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

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = QingBookTheme.TextHeading;
            // 玩家可见：标题栏统一用 DisplayLabel，保证切到英文时标题也跟着翻译
            Widgets.Label(titleRect, page.DisplayLabel);
            y = titleRect.yMax + 4f;

            Widgets.DrawBoxSolid(new Rect(innerRect.x, y, innerRect.width, 1f), QingBookTheme.SeparatorIn);
            y += 8f;

            Rect filterRect = new(innerRect.x, y, innerRect.width, 28f);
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
            const float sourceWidth = 130f;

            float listWidth = innerRect.width;
            float nameWidth = listWidth - rarityWidth - sourceWidth - 8f;

            // ── 列头 ──
            Rect headerRow = new(innerRect.x, y, listWidth, 22f);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = QingBookTheme.TextMuted;

            float hx = headerRow.x;
            Widgets.Label(new Rect(hx, headerRow.y, rarityWidth, headerRow.height), "QING_Glossary_Col_Rarity".Translate());
            hx += rarityWidth;
            Widgets.Label(new Rect(hx, headerRow.y, nameWidth, headerRow.height), "QING_Glossary_Col_TraitName".Translate());
            hx += nameWidth;
            Widgets.Label(new Rect(hx, headerRow.y, sourceWidth, headerRow.height), "QING_Glossary_Col_Source".Translate());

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

            for (int i = 0; i < browserFilteredEntries.Count; i++)
            {
                var entry = browserFilteredEntries[i];
                Rect rowRect = new(0f, curY, scrollRect.width, rowHeight);

                // 斑马纹：极淡暖白，只用来提示行边界，不抢稀有色块的注意力
                if (i % 2 == 0)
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
                    new Color(rarityColor.r, rarityColor.g, rarityColor.b, 0.16f),
                    new Color(rarityColor.r, rarityColor.g, rarityColor.b, 0.65f),
                    1);
                GUI.color = rarityColor;
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(pillRect, rarityTag);
                GUI.color = Color.white;
                Text.Font = bodyFont;
                rx += rarityWidth;

                string displayName = entry.degreeData.LabelCap;
                Rect nameRect = new(rx, curY, nameWidth, rowHeight);
                Text.Anchor = TextAnchor.MiddleLeft;
                GUI.color = QingBookTheme.TextBody;
                Widgets.Label(nameRect, displayName);
                GUI.color = Color.white;
                // 惰性取词器：只有鼠标悬停在该行时才构建 tooltip（原实现每帧每行都构建）。
                // 闭包捕获的是「本轮局部副本」，避免循环变量在下一轮被改写；
                // uniqueId 用「特性 shortHash + 等级」组合，保证悬停位置稳定、不同行不互相串扰。
                TraitDef tooltipDef = entry.def;
                TraitDegreeData tooltipData = entry.degreeData;
                string tooltipModName = entry.modName;
                TooltipHandler.TipRegion(nameRect,
                    () => GetTraitFullTooltip(tooltipDef, tooltipData, tooltipModName),
                    Gen.HashCombineInt(tooltipDef.shortHash, tooltipData.degree));
                rx += nameWidth;

                Rect sourceRect = new(rx, curY, sourceWidth, rowHeight);
                GUI.color = QingBookTheme.TextMuted;
                Text.Font = GameFont.Tiny;
                Widgets.Label(sourceRect, entry.modName);
                Text.Font = bodyFont;
                GUI.color = Color.white;

                curY += rowHeight;
            }

            // 页脚统计。旧实现在**每帧**双重遍历 DefDatabase<TraitDef>.AllDefsListForReading
            // 算这两组数字 —— 特性多的时候这一处就是白烧 CPU。现在只在首帧算一次。
            EnsureStatsCached();

            float infoY = curY + 6f;
            Rect infoRect = new(0f, infoY, scrollRect.width, 20f);
            Text.Font = GameFont.Tiny;
            GUI.color = QingBookTheme.TextMuted;
            Text.Anchor = TextAnchor.MiddleLeft;

            Widgets.Label(infoRect, "QING_Glossary_StatsInfo".Translate(browserFilteredEntries.Count, cachedTotalDegreeCount, cachedSetDegreeCount));
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;
            Text.Font = bodyFont;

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
                    ? new Color(accent.r, accent.g, accent.b, 0.30f)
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
            float btnY = rect.y + (rect.height - btnH) * 0.5f;
            float x = rect.x + 6f;

            string[] rarityLabels = ["QING_Glossary_Filter_All".Translate(), "B", "N", "R", "SR", "SSR", "UR"];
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
            if (DrawFilterChip(unsetBtnRect, "QING_Glossary_Filter_Unset".Translate(), browserRarityFilter == -2, QingBookTheme.TextMuted))
            {
                browserRarityFilter = -2;
                browserNeedsRefresh = true;
                browserFadeAlpha = 0.2f;
            }
            x += 48f;

            // ── 来源下拉 ──
            Rect sourceRect = new(x, btnY, 140f, btnH);
            string sourceLabel = browserModFilter.Length > 16 ? browserModFilter.Substring(0, 16) + "…" : browserModFilter;
            bool isAllMods = browserModFilter == "All";
            if (DrawFilterChip(sourceRect, sourceLabel, !isAllMods, QingBookTheme.Gilding))
            {
                var options = new List<FloatMenuOption> { new("QING_Glossary_Filter_AllMods".Translate(), () => { browserModFilter = "All"; browserNeedsRefresh = true; browserFadeAlpha = 0.2f; }) };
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
            browserSearchText = Widgets.TextField(searchRect, browserSearchText);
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
                    "QING_Glossary_SearchPlaceholder".Translate());
                GUI.color = prevColor;
                Text.Anchor = prevAnchor;
            }

            Text.Font = FontLevels[fontSizeLevel];
        }

        /// <summary>
        /// 面包屑。
        ///
        /// 旧实现只设了 Text.Font 没设 Text.Anchor，于是文字按 UpperLeft 贴着 breadRect 顶边，
        /// 在 24px 高的带子里显得悬空。现在统一 MiddleLeft 垂直居中。
        /// 分隔符从 " > " 换成更轻的 "／"，避免箭头太抢眼。
        /// </summary>
        private void DrawBreadcrumb(Rect rect, BookPage page)
        {
            var breadcrumbs = new List<BookPage>();
            var cur = page;
            while (cur != null)
            {
                breadcrumbs.Insert(0, cur);
                cur = cur.parentId != null ? BookContentDef.GetPage(cur.parentId) : null;
            }

            Color prevColor = GUI.color;
            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;

            float x = rect.x;
            for (int i = 0; i < breadcrumbs.Count; i++)
            {
                var bp = breadcrumbs[i];
                string label = bp.DisplayLabel.Length > 12 ? bp.DisplayLabel.Substring(0, 12) + "…" : bp.DisplayLabel;
                Vector2 size = Text.CalcSize(label);
                Rect crumbRect = new(x, rect.y, size.x + 4f, rect.height);

                // 末级（当前页）用正文色，前面各级用弱化色 —— 层级一眼可辨
                GUI.color = i < breadcrumbs.Count - 1 ? QingBookTheme.TextMuted : QingBookTheme.TextBody;
                Widgets.Label(crumbRect, label);
                x += size.x + 4f;

                if (i < breadcrumbs.Count - 1)
                {
                    string sep = " / ";
                    Vector2 sepSize = Text.CalcSize(sep);
                    GUI.color = QingBookTheme.GildingDim;
                    Widgets.Label(new Rect(x, rect.y, sepSize.x, rect.height), sep);
                    x += sepSize.x;
                }
            }

            GUI.color = prevColor;
            Text.Font = prevFont;
            Text.Anchor = prevAnchor;
        }

        /// <summary>
        /// 底部导航带。
        ///
        /// 旧实现把 GUI.color 直接染在 Widgets.ButtonText 上，连按钮的底图和悬停态一起被染成
        /// 脏金褐色；箭头用的是 "◀" "▶" 字符，在 RimWorld 字体里缺字时会出现方框。
        /// 现在：① 不染色相，只在「不可用」时降 α；② 去掉箭头字符；③ 整条带压成书脚色。
        /// </summary>
        private void DrawNavBar(Rect rect)
        {
            Widgets.DrawBoxSolid(rect, QingBookTheme.RibBg);
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, rect.width, 1f), QingBookTheme.SeparatorIn);

            Color prevColor = GUI.color;
            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;

            float btnHeight = 26f;
            float btnY = rect.y + (rect.height - btnHeight) / 2f;
            var prev = BookContentDef.GetPrevPage(currentPageId);
            var next = BookContentDef.GetNextPage(currentPageId);
            float centerX = rect.x + rect.width / 2f;

            // ── 上一页 / 首页 / 下一页 ──
            Rect prevRect = new(centerX - 178f, btnY, 120f, btnHeight);
            if (prev != null)
            {
                if (Widgets.ButtonText(prevRect, "QING_GlossaryBook_Prev".Translate()))
                    NavigateTo(prev.id);
            }
            else
            {
                GUI.color = new Color(1f, 1f, 1f, 0.35f);
                Widgets.ButtonText(prevRect, "QING_GlossaryBook_Prev".Translate());
                GUI.color = Color.white;
            }

            Rect homeRect = new(centerX - 48f, btnY, 96f, btnHeight);
            if (Widgets.ButtonText(homeRect, "QING_GlossaryBook_Home".Translate()))
                NavigateTo("ch1_author");

            Rect nextRect = new(centerX + 58f, btnY, 120f, btnHeight);
            if (next != null)
            {
                if (Widgets.ButtonText(nextRect, "QING_GlossaryBook_Next".Translate()))
                    NavigateTo(next.id);
            }
            else
            {
                GUI.color = new Color(1f, 1f, 1f, 0.35f);
                Widgets.ButtonText(nextRect, "QING_GlossaryBook_Next".Translate());
                GUI.color = Color.white;
            }

            // ── 字体档位 ──
            float fontSizeY = rect.y + (rect.height - 24f) / 2f;

            Rect fontDownRect = new(rect.xMax - 96f, fontSizeY, 28f, 24f);
            if (fontSizeLevel > 0)
            {
                if (Widgets.ButtonText(fontDownRect, "A-"))
                    fontSizeLevel = Mathf.Max(0, fontSizeLevel - 1);
            }
            else
            {
                GUI.color = new Color(1f, 1f, 1f, 0.3f);
                Widgets.ButtonText(fontDownRect, "A-");
                GUI.color = Color.white;
            }

            GUI.color = QingBookTheme.TextDim;
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            Rect fontLabelRect = new(rect.xMax - 64f, fontSizeY, 34f, 24f);
            string[] fontLabels =
            [
                "QING_Glossary_Font_Small".Translate(),
                "QING_Glossary_Font_Medium".Translate(),
                "QING_Glossary_Font_Large".Translate(),
            ];
            GUI.color = QingBookTheme.TextDim;
            Widgets.Label(fontLabelRect, fontLabels[fontSizeLevel]);

            Rect fontUpRect = new(rect.xMax - 28f, fontSizeY, 28f, 24f);
            GUI.color = Color.white;
            if (fontSizeLevel < FontLevels.Length - 1)
            {
                if (Widgets.ButtonText(fontUpRect, "A+"))
                    fontSizeLevel = Mathf.Min(FontLevels.Length - 1, fontSizeLevel + 1);
            }
            else
            {
                GUI.color = new Color(1f, 1f, 1f, 0.3f);
                Widgets.ButtonText(fontUpRect, "A+");
                GUI.color = Color.white;
            }

            GUI.color = prevColor;
            Text.Font = prevFont;
            Text.Anchor = prevAnchor;
        }

        // ==================== 导航 & 缓存 ====================

        /// <summary>
        /// Markdown 正文里的内链回调。
        ///
        /// 两条路：URL 是本书内的页面 id 就走内部导航，否则交给系统浏览器。
        /// 实例方法而非 lambda —— 见 <see cref="markdownLinkHandler"/> 的注释。
        /// </summary>
        private void HandleMarkdownLink(string url)
        {
            if (url.NullOrEmpty())
            {
                return;
            }

            if (BookContentDef.GetPage(url) != null)
            {
                NavigateTo(url);
                return;
            }

            // 外部链接：沙箱/无浏览器环境下 OpenURL 可能抛异常，吞掉即可，
            // 别让它冒到 Window.InnerWindowOnGUI 的 catch 里去刷红字。
            try
            {
                Application.OpenURL(url);
            }
            catch (Exception)
            {
                // 忽略：链接打不开不是玩家的错，也不该中断渲染
            }
        }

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

        // ==================== 滚动条 ====================

        private void PushCustomScrollbarStyle()
        {
            if (customVerticalScrollbar == null)
            {
                customVerticalScrollbar = new GUIStyle(GUI.skin.verticalScrollbar);
                customVerticalScrollbarThumb = new GUIStyle(GUI.skin.verticalScrollbarThumb);

                Texture2D thumbTex = SolidColorTexture(QingBookTheme.GildingDim);
                customVerticalScrollbarThumb.normal.background = thumbTex;
                customVerticalScrollbarThumb.hover.background = thumbTex;
                customVerticalScrollbarThumb.active.background = thumbTex;
                customVerticalScrollbarThumb.fixedWidth = QingTheme.ScrollbarW;

                Texture2D trackTex = SolidColorTexture(QingBookTheme.PaperBgDeep);
                customVerticalScrollbar.normal.background = trackTex;
                customVerticalScrollbar.hover.background = trackTex;
                customVerticalScrollbar.active.background = trackTex;
                customVerticalScrollbar.fixedWidth = QingTheme.ScrollbarW;
            }

            // 关键在于**先把当前值存下来**：PopCustomScrollbarStyle 要把它们原样放回去。
            // 旧实现 Pop 时直接置 null，等于把全局 skin 的滚动条样式砸掉，
            // 之后同帧内所有原版控件（含本窗口下一处滚动区）都在用 Unity 默认皮肤。
            previousVerticalScrollbar = GUI.skin.verticalScrollbar;
            previousVerticalScrollbarThumb = GUI.skin.verticalScrollbarThumb;

            GUI.skin.verticalScrollbar = customVerticalScrollbar;
            GUI.skin.verticalScrollbarThumb = customVerticalScrollbarThumb;
        }

        private void PopCustomScrollbarStyle()
        {
            GUI.skin.verticalScrollbar = previousVerticalScrollbar;
            GUI.skin.verticalScrollbarThumb = previousVerticalScrollbarThumb;
        }

        /// <summary>
        /// 页脚统计：遍历全部 TraitDef 只做一次。
        /// Def 在运行中不会变，没必要每帧重算 —— 特性数量大的时候这一处是实打实的白烧 CPU。
        /// </summary>
        private void EnsureStatsCached()
        {
            if (statsCacheValid)
            {
                return;
            }

            int total = 0;
            int set = 0;
            foreach (var def in DefDatabase<TraitDef>.AllDefsListForReading)
            {
                total += def.degreeDatas.Count;
                foreach (var dd in def.degreeDatas)
                {
                    if (TraitColorLoader.GetTraitRarityType(def, dd.degree) != RarityType.Unset)
                    {
                        set++;
                    }
                }
            }

            cachedTotalDegreeCount = total;
            cachedSetDegreeCount = set;
            statsCacheValid = true;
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