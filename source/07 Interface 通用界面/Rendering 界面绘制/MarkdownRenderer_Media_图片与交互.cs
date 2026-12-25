using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using Verse;

namespace QING_Traits
{

    /// <summary>排列连续图片，处理富文本链接点击、编号列表、任务列表和代码块。</summary>
    internal static partial class MarkdownRenderer
    {
        /// <summary>
        /// 取图片贴图（原版内容路径，如 "UI/Other/微信支付"；找不到返回 null）
        /// </summary>
        private static Texture2D GetImageTexture(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            return ContentFinder<Texture2D>.Get(path, false);
        }

        /// <summary>
        /// 统计从 start 起连续图片行的数量。相邻的图片行会被视为"同一行并排显示"；
        /// 若想上下堆叠，只需在两张图之间空一行（空行会打断连续）。
        /// </summary>
        private static int CountImageRun(List<MarkdownLine> lines, int start)
        {
            int i = start;
            while (i < lines.Count && lines[i].Type == MarkdownLineType.Image) i++;
            return i - start;
        }

        /// <summary>并排时单列可用宽度（列间留 12px 间隙）</summary>
        private static float GetImageCellWidth(float width, int count)
        {
            const float gap = 12f;
            return (width - gap * (count - 1)) / count;
        }

        /// <summary>
        /// 估算并排图片行的总高度。必须与 RenderImageRun 的绘制高度完全一致，
        /// 否则 ScrollView 的 viewRect 会算错，导致内容被裁切。
        /// </summary>
        private static float EstimateImageRunHeight(List<MarkdownLine> lines, int start, int count, float width)
        {
            float cellW = GetImageCellWidth(width, count);
            float maxH = 0f;

            for (int k = 0; k < count; k++)
            {
                Texture2D tex = GetImageTexture(lines[start + k].Path);
                if (tex == null)
                {
                    maxH = Mathf.Max(maxH, 25f); // 与失败占位高度一致
                    continue;
                }

                float imgW = count == 1 ? Mathf.Min(cellW * 0.9f, 600f) : cellW;
                maxH = Mathf.Max(maxH, imgW * ((float)tex.height / tex.width));
            }

            return maxH + 10f;
        }

        /// <summary>
        /// 渲染一行图片：count 张横向并排；count == 1 时保持旧观感（全宽居中）。
        /// </summary>
        private static void RenderImageRun(List<MarkdownLine> lines, int start, int count, ref float curY, float width)
        {
            const float gap = 12f;
            float cellW = GetImageCellWidth(width, count);
            float maxH = 0f;

            for (int k = 0; k < count; k++)
            {
                string path = lines[start + k].Path;
                Texture2D tex = GetImageTexture(path);
                float x = k * (cellW + gap);

                if (tex == null)
                {
                    // 解析失败：红字占位（保持原有提示）
                    GUI.color = Color.red;
                    Widgets.Label(new Rect(x, curY, cellW, 20f), $"[Image: {path}]");
                    GUI.color = Color.white;
                    maxH = Mathf.Max(maxH, 25f);
                    continue;
                }

                // 单张：限宽 600 并全宽居中；并排：按列宽自适应
                float imgW = count == 1 ? Mathf.Min(cellW * 0.9f, 600f) : cellW;
                float imgH = imgW * ((float)tex.height / tex.width);
                float imgX = x + (cellW - imgW) / 2f; // 列内居中

                GUI.DrawTexture(new Rect(imgX, curY, imgW, imgH), tex, ScaleMode.ScaleToFit);
                maxH = Mathf.Max(maxH, imgH);
            }

            curY += maxH + 10f;
        }

        private static void RenderRichText(string text, ref float curY, float width)
        {
            // 转换为 Unity 富文本，用 Widgets.Label 渲染（原生支持中文/日文等无空格文字换行）
            string richText = ConvertToUnityRichText(text);
            float h = Text.CalcHeight(richText, width);
            Rect r = new(0, curY, width, h);

            Widgets.Label(r, richText);

            // 链接点击检测（在已渲染的文本上叠加不可见按钮）
            DrawRichTextLinks(r, text);

            // 正文行距。原来是 4f，中文长段落在 1.7 的默认字体下挤得像密排；
            // 6f 让每行之间透出一点纸面 —— 注意必须与 EstimateHeight 的 Text 分支同步，
            // 否则 ScrollView 的 viewRect 会算矮，页面底部滚不到。
            curY += h + 6f;
        }

        /// <summary>
        /// 在已渲染的文本上检测链接点击（仅处理 IsLink 的词，不重复渲染文字）
        /// </summary>
        private static void DrawRichTextLinks(Rect textRect, string text)
        {
            var parts = ParseRichTextParts(text);
            float x = textRect.x;
            float y = textRect.y;
            float maxY = y;

            foreach (var part in parts)
            {
                // 无论是否链接都要跟踪文字位置，否则链接按钮位置会错位
                string[] words = part.Text.Split([' '], StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < words.Length; i++)
                {
                    string word = words[i];
                    if (i > 0) word = " " + word;

                    Vector2 size = Text.CalcSize(word);

                    if (x + size.x > textRect.xMax)
                    {
                        if (x > textRect.x)
                        {
                            x = textRect.x;
                            y = maxY + Text.LineHeight;
                            maxY = y;
                        }
                    }

                    // 只有链接才创建可点击区域
                    if (part.IsLink)
                    {
                        Rect wordRect = new(x, y, size.x, size.y);

                        if (Widgets.ButtonInvisible(wordRect))
                        {
                            FireLinkClick(part.LinkUrl);
                        }
                        if (Mouse.IsOver(wordRect))
                            Widgets.DrawHighlight(wordRect);
                    }

                    x += size.x;
                    maxY = Mathf.Max(maxY, y + size.y);
                }
            }
        }

        /// <summary>
        /// 统一处理链接点击。
        ///
        /// 约定：<see cref="OnLinkClicked"/> 一旦有订阅者，就由它**全权分流**——
        /// 书卷窗口的处理器会把本书内的页面 id 转成翻页，其余 URL 才交给系统浏览器。
        /// 渲染器不再插手；否则内链（如 <c>ch2_rarity</c>）会被当成网址丢给 shell，
        /// 日志里刷「Application.OpenURL failed to open 'ch2_rarity'：系统找不到指定的文件」。
        ///
        /// 没有订阅者时（作者说明这类纯展示场景）才回退到 <see cref="Application.OpenURL"/>。
        /// </summary>
        private static void FireLinkClick(string url)
        {
            if (OnLinkClicked != null)
            {
                OnLinkClicked.Invoke(url);
                return;
            }

            if (string.IsNullOrEmpty(url))
            {
                return;
            }

            // 沙箱 / 无浏览器环境下 OpenURL 可能抛异常，吞掉即可，别让它冒到渲染循环里
            try
            {
                Application.OpenURL(url);
            }
            catch (System.Exception ex)
            {
                LogUtil.ErrorOnce(ex);
            }
        }

        private static void RenderOrderedList(MarkdownLine line, ref float curY, float width, int level)
        {
            float indent = 10f + level * 20f;
            float numberSize = 20f;
            float contentWidth = width - indent - numberSize - 10f;

            string richText = ConvertToUnityRichText(line.Text);
            float h = Text.CalcHeight(richText, contentWidth);

            // 数字
            Rect numberRect = new(indent, curY, numberSize, h);
            GUI.color = Palette.OrderedNumber;
            Text.Anchor = TextAnchor.UpperRight;
            Widgets.Label(numberRect, $"{line.ListNumber}.");
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;

            // 文本
            Rect textRect = new(indent + numberSize + 8f, curY, contentWidth, h);
            Widgets.Label(textRect, richText);
            DrawRichTextLinks(textRect, line.Text);

            curY += Mathf.Max(h, 24f);
        }

        private static void RenderTaskList(string text, ref float curY, float width, int level, bool isCompleted)
        {
            float indent = 10f + level * 20f;
            float checkboxSize = 16f;
            float contentWidth = width - indent - checkboxSize - 10f;

            string richText = ConvertToUnityRichText(text);
            float h = Text.CalcHeight(richText, contentWidth);

            // 复选框
            Rect checkboxRect = new(indent, curY + 2f, checkboxSize, checkboxSize);
            GUI.color = Palette.CheckboxBorder;
            Widgets.DrawBox(checkboxRect);
            if (isCompleted)
            {
                GUI.color = Palette.CheckboxCheck;
                Widgets.Label(checkboxRect, "✓");
            }
            GUI.color = Color.white;

            // 文本
            Rect textRect = new(indent + checkboxSize + 8f, curY, contentWidth, h);
            Widgets.Label(textRect, richText);
            DrawRichTextLinks(textRect, text);

            curY += Mathf.Max(h, 24f);
        }

        private static void RenderCodeBlock(MarkdownLine line, ref float curY, float width)
        {
            float padding = 10f;
            float contentWidth = width - padding * 2f;

            // 计算代码块高度
            string[] lines = line.Text.Split(["\r\n", "\r", "\n"], StringSplitOptions.None);
            float lineHeight = Text.LineHeight;
            float codeHeight = lines.Length * lineHeight + 10f;

            // 代码块背景
            Rect codeRect = new(padding, curY, contentWidth, codeHeight);
            GUI.color = Palette.CodeBlockBg;
            GUI.DrawTexture(codeRect, BaseContent.WhiteTex);

            // 语言标签
            if (!string.IsNullOrEmpty(line.CodeLanguage))
            {
                Rect langRect = new(padding + 5f, curY + 2f, contentWidth - 10f, 20f);
                GUI.color = Palette.CodeBlockLang;
                Text.Font = GameFont.Tiny;
                Widgets.Label(langRect, line.CodeLanguage);
                Text.Font = GameFont.Small;
            }

            // 代码内容
            GUI.color = Palette.CodeBlockText;
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.UpperLeft;

            float lineY = curY + 25f;
            foreach (string codeLine in lines)
            {
                Widgets.Label(new Rect(padding + 10f, lineY, contentWidth - 20f, lineHeight), codeLine);
                lineY += lineHeight;
            }

            // 恢复默认设置
            Text.Font = BodyFont;
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;

            curY += codeHeight + 15f;
        }
    }
}
