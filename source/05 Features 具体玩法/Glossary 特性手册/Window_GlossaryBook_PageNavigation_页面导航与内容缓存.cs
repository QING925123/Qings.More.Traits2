using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    using QING_Traits.TraitRaritySystem;

    /// <summary>处理面包屑、翻页、链接和页面内容缓存。</summary>
    public partial class Window_GlossaryBook
    {
        /// <summary>
        /// 面包屑。
        ///
        /// 旧实现只设了 Text.Font 没设 Text.Anchor，于是文字按 UpperLeft 贴着 breadRect 顶边，
        /// 在 24px 高的带子里显得悬空。现在统一 MiddleLeft 垂直居中。
        /// 分隔符从 " > " 换成更轻的 "／"，避免箭头太抢眼。
        /// </summary>
        private void DrawBreadcrumb(Rect rect, BookPage page)
        {
            List<BookPage> breadcrumbs = GetBreadcrumbPath(page);
            if (breadcrumbs == null || breadcrumbs.Count == 0) return;

            Color prevColor = GUI.color;
            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;

            const string sep = " / ";
            Vector2 sepSize = Text.CalcSize(sep);
            float x = rect.x;
            for (int i = 0; i < breadcrumbs.Count; i++)
            {
                BookPage bp = breadcrumbs[i];
                string label = GetBreadcrumbLabel(bp);
                Vector2 size = Text.CalcSize(label);
                if (x >= rect.xMax) break;
                Rect crumbRect = new(x, rect.y, Math.Min(rect.xMax - x, size.x + 4f), rect.height);

                // 末级（当前页）用正文色，前面各级用弱化色 —— 层级一眼可辨
                GUI.color = i < breadcrumbs.Count - 1 ? QingBookTheme.TextMuted : QingBookTheme.TextBody;
                Widgets.Label(crumbRect, label.Truncate(crumbRect.width));
                if (i < breadcrumbs.Count - 1 && Widgets.ButtonInvisible(crumbRect)) NavigateTo(bp.id);
                x += size.x + 4f;

                if (i < breadcrumbs.Count - 1)
                {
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

            if ((history.Count > 0 || query.Length > 0 || selected != null) &&
                Widgets.ButtonText(new Rect(rect.x + 6f, btnY, 84f, btnHeight), Manual("Back")))
                GoBack();

            // ── 上一页 / 首页 / 下一页 ──
            Rect prevRect = new(centerX - 178f, btnY, 120f, btnHeight);
            string prevLabel = Localize("QING_GlossaryBook_Prev");
            if (prev != null)
            {
                if (Widgets.ButtonText(prevRect, prevLabel))
                    NavigateTo(prev.id);
            }
            else
            {
                GUI.color = new Color(1f, 1f, 1f, 0.35f);
                Widgets.ButtonText(prevRect, prevLabel);
                GUI.color = Color.white;
            }

            Rect homeRect = new(centerX - 48f, btnY, 96f, btnHeight);
            if (Widgets.ButtonText(homeRect, Localize("QING_GlossaryBook_Home")))
                NavigateTo("home");

            Rect nextRect = new(centerX + 58f, btnY, 120f, btnHeight);
            string nextLabel = Localize("QING_GlossaryBook_Next");
            if (next != null)
            {
                if (Widgets.ButtonText(nextRect, nextLabel))
                    NavigateTo(next.id);
            }
            else
            {
                GUI.color = new Color(1f, 1f, 1f, 0.35f);
                Widgets.ButtonText(nextRect, nextLabel);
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
            string fontLabel = fontSizeLevel == 0
                ? Localize("QING_Glossary_Font_Small")
                : (fontSizeLevel == 1 ? Localize("QING_Glossary_Font_Medium") : Localize("QING_Glossary_Font_Large"));
            GUI.color = QingBookTheme.TextDim;
            Widgets.Label(fontLabelRect, fontLabel);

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

            if (!Uri.TryCreate(url, UriKind.Absolute, out var link) ||
                (link.Scheme != Uri.UriSchemeHttp && link.Scheme != Uri.UriSchemeHttps)) return;

            // 外部链接：沙箱/无浏览器环境下 OpenURL 可能抛异常，吞掉即可，
            // 别让它冒到 Window.InnerWindowOnGUI 的 catch 里去刷红字。
            try
            {
                Application.OpenURL(url);
            }
            catch (System.Exception ex)
            {
                LogUtil.ErrorOnce(ex);
                // 忽略：链接打不开不是玩家的错，也不该中断渲染
            }
        }

        private void EnsurePageCached(string pageId)
        {
            if (mdCache.ContainsKey(pageId)) return;
            var page = BookContentDef.GetPage(pageId);
            if (page == null) { mdCache[pageId] = null; return; }

            if (page.IsSectionHeader && !page.IsDataPage)
            {
                mdCache[pageId] = GenerateTocContent(page);
                return;
            }
            if (page.IsDataPage)
            {
                mdCache[pageId] = [];
                return;
            }

            string mdText = bookIndex.TryGetValue(pageId, out var indexed) ? indexed : BookContentDef.LoadMdContent(pageId);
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
                md += $"[{child.DisplayLabel}]({child.id})\n\n";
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
                if (TraitAvailability.IsInternal(def)) continue;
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
    }
}
