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

                Texture2D thumbTex = SolidColorTexture(new Color(.69f,.50f,.22f,.8f));
                customVerticalScrollbarThumb.normal.background = thumbTex;
                customVerticalScrollbarThumb.hover.background = thumbTex;
                customVerticalScrollbarThumb.active.background = thumbTex;
                customVerticalScrollbarThumb.fixedWidth = 9f;

                Texture2D trackTex = SolidColorTexture(new Color(.2f,.19f,.17f,.35f));
                customVerticalScrollbar.normal.background = trackTex;
                customVerticalScrollbar.hover.background = trackTex;
                customVerticalScrollbar.active.background = trackTex;
                customVerticalScrollbar.fixedWidth = 9f;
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
