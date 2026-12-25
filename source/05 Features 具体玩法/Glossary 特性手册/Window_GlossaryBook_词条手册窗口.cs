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
    public partial class Window_GlossaryBook : Window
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

        #region 本地化与高频绘制缓存（避免每帧重复 Translate / 分配）

        /// <summary>语言切换检测用的语言目录名</summary>
        private string cachedLanguageFolder;

        /// <summary>翻译键 → 当前语言译文（语言切换时整体清空）</summary>
        private readonly Dictionary<string, string> localizedCache = [];

        /// <summary>页面 id → 本地化显示名</summary>
        private readonly Dictionary<string, string> pageLabelCache = [];

        /// <summary>页面 id → 面包屑路径（root → current）</summary>
        private readonly Dictionary<string, List<BookPage>> breadcrumbCache = [];

        /// <summary>页面 id → 面包屑截断后的短标签（>12 字符加省略号）</summary>
        private readonly Dictionary<string, string> breadcrumbLabelCache = [];

        /// <summary>稀有度 → (胶囊标签, 颜色)。只缓存确实找到稀有度 Def 的项，避免初始化早期缓存错误兜底值</summary>
        private readonly Dictionary<RarityType, (string tag, Color color)> rarityInfoCache = [];

        /// <summary>筛选条上的稀有度标签数组（首项走本地化，其余为固定字母）</summary>
        private string[] cachedRarityFilterLabels;

        /// <summary>页脚统计文案缓存</summary>
        private string cachedStatsInfo;
        private int cachedStatsInfoCount = -1;
        private int cachedStatsInfoTotal = -1;
        private int cachedStatsInfoSet = -1;

        /// <summary>来源筛选中显示的截断文本（按 browserModFilter 缓存）</summary>
        private string cachedSourceLabelKey;
        private string cachedSourceLabel;

        /// <summary>章节目录序号「00」到「99」的预生成字符串，避免每帧 ToString 分配</summary>
        private static readonly string[] TwoDigitNumbers = BuildTwoDigitNumbers();

        private static string[] BuildTwoDigitNumbers()
        {
            string[] result = new string[100];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = i.ToString("00");
            }
            return result;
        }

        /// <summary>
        /// 检测语言切换：清掉所有依赖语言的缓存，并让特性浏览器重新构建行数据
        /// </summary>
        private void EnsureLocalizationCache()
        {
            string folder = LanguageDatabase.activeLanguage?.folderName;
            if (folder == cachedLanguageFolder) return;

            cachedLanguageFolder = folder;
            localizedCache.Clear();
            pageLabelCache.Clear();
            breadcrumbCache.Clear();
            breadcrumbLabelCache.Clear();
            rarityInfoCache.Clear();
            cachedRarityFilterLabels = null;
            cachedStatsInfo = null;
            cachedStatsInfoCount = -1;
            cachedStatsInfoTotal = -1;
            cachedStatsInfoSet = -1;
            cachedSourceLabelKey = null;
            cachedSourceLabel = null;
            traitTooltipCache.Clear();
            // 浏览器行里缓存了 LabelCap 显示名，语言切换后需要重建
            browserNeedsRefresh = true;
        }

        /// <summary>取翻译键的当前语言译文（带缓存）</summary>
        private string Localize(string key)
        {
            EnsureLocalizationCache();
            if (!localizedCache.TryGetValue(key, out string value))
            {
                value = key.Translate().ToString();
                localizedCache[key] = value;
            }
            return value;
        }

        /// <summary>取页面的本地化显示名（缓存）</summary>
        private string GetPageDisplayLabel(BookPage page)
        {
            if (page == null) return "";
            if (page.labelKey == null) return page.label;
            EnsureLocalizationCache();
            if (pageLabelCache.TryGetValue(page.id, out string cached)) return cached;

            string value = page.DisplayLabel;
            pageLabelCache[page.id] = value;
            return value;
        }

        /// <summary>取面包屑路径（root → current），按页面 id 缓存</summary>
        private List<BookPage> GetBreadcrumbPath(BookPage page)
        {
            if (page == null) return null;
            EnsureLocalizationCache();
            if (breadcrumbCache.TryGetValue(page.id, out List<BookPage> cached)) return cached;

            List<BookPage> path = [];
            BookPage cur = page;
            while (cur != null)
            {
                path.Add(cur);
                cur = cur.parentId != null ? BookContentDef.GetPage(cur.parentId) : null;
            }
            path.Reverse();
            breadcrumbCache[page.id] = path;
            return path;
        }

        /// <summary>取面包屑短标签（超过 12 字符截断加省略号），缓存</summary>
        private string GetBreadcrumbLabel(BookPage page)
        {
            if (page == null) return "";
            EnsureLocalizationCache();
            if (breadcrumbLabelCache.TryGetValue(page.id, out string cached)) return cached;

            string full = GetPageDisplayLabel(page);
            string shortLabel = full.Length > 12 ? full.Substring(0, 12) + "…" : full;
            breadcrumbLabelCache[page.id] = shortLabel;
            return shortLabel;
        }

        /// <summary>页脚统计文案：条目数 / 统计值不变时复用上一次结果</summary>
        private string GetStatsInfoLabel()
        {
            EnsureLocalizationCache();
            int count = browserFilteredEntries.Count;
            if (cachedStatsInfo != null
                && cachedStatsInfoCount == count
                && cachedStatsInfoTotal == cachedTotalDegreeCount
                && cachedStatsInfoSet == cachedSetDegreeCount)
            {
                return cachedStatsInfo;
            }

            cachedStatsInfo = "QING_Glossary_StatsInfo".Translate(count, cachedTotalDegreeCount, cachedSetDegreeCount).ToString();
            cachedStatsInfoCount = count;
            cachedStatsInfoTotal = cachedTotalDegreeCount;
            cachedStatsInfoSet = cachedSetDegreeCount;
            return cachedStatsInfo;
        }

        #endregion

        #region 特性 tooltip 缓存（避免每帧为每行重建完整 Pawn）

        // 旧实现：每帧、每行都**立即**调用 GetTraitFullTooltip，而老版占位 Pawn 的构造
        // 每次都会 new 一个完整 Pawn（story / ageTracker / health /
        // needs / skills（遍历 DefDatabase<SkillDef>.AllDefs 逐个 new SkillRecord）/ abilities /
        // ideo / genes / psychicEntropy + HediffSet），再跑 trait.TipString(pawn)。
        // 一屏十几行 × 每帧 = 每帧十几次 Pawn 构造，是词条手册卡顿的主因。
        //
        // 现在改为三段式：
        //   ①TooltipHandler 用惰性取词器 —— 只有鼠标悬停在该行时才求值；
        //   ②求值结果按 (Def, 等级, 来源模组) 缓存 —— 反复悬停同一行不再重算；
        //   ③占位 Pawn 统一走 Qing_Mod.CreateTemporaryPawn()（内部缓存，全项目只此一处构造）。

        /// <summary>特性完整 tooltip 缓存（Key = 特性 Def + 等级 + 来源模组名）</summary>
        private readonly Dictionary<(TraitDef def, int degree, string modName), string> traitTooltipCache = [];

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

            string title = Localize("QING_GlossaryBook_Title");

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
            Widgets.Label(headerRect, Localize("QING_GlossaryBook_SidebarTitle"));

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
                    Widgets.Label(new Rect(itemRect.x + 4f, itemRect.y, 20f, itemHeight), TwoDigitNumbers[chapterNo < 100 ? chapterNo : 0]);

                    Text.Font = GameFont.Small;
                    GUI.color = isActive ? QingBookTheme.TextHover : QingBookTheme.TextHeading;
                    Widgets.Label(
                        new Rect(itemRect.x + 26f, itemRect.y, itemRect.width - 30f, itemHeight),
                        GetPageDisplayLabel(page));
                }
                else
                {
                    Text.Font = GameFont.Tiny;
                    GUI.color = isActive
                        ? QingBookTheme.TextHover
                        : (isHover ? QingBookTheme.TextBody : QingBookTheme.TextDim);
                    Widgets.Label(
                        new Rect(itemRect.x + 10f, itemRect.y, itemRect.width - 14f, itemHeight),
                        GetPageDisplayLabel(page));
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
                Widgets.Label(mdRect, Localize("QING_GlossaryBook_Placeholder"));
                GUI.color = prevColor;
                Text.Anchor = prevAnchor;
            }
        }
    }
}
