using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits
{

    /// <summary>按行分派绘制，处理标题、引用、列表和表格布局。</summary>
    internal static partial class MarkdownRenderer
    {
        // ============ 渲染 ============

        public static float Render(Rect rect, List<MarkdownLine> lines, ref Vector2 scrollPos)
            => Render(rect, lines, ref scrollPos, -1);

        internal static float Render(Rect rect, List<MarkdownLine> lines, ref Vector2 scrollPos, int jumpLine)
        {
            GameFont previous = Text.Font;
            Text.Font = BodyFont;
            try
            {
                float width = rect.width - 25f;
                PageLayout page = layouts.GetValue(lines, static _ => new PageLayout());
                page.Ensure(lines, width);
                if ((uint)jumpLine < (uint)lines.Count)
                    scrollPos.y = page.Blocks[jumpLine].Top;

                Widgets.BeginScrollView(rect, ref scrollPos, new Rect(0, 0, width, page.Height + 100f));
                try
                {
                    // 输入与重绘使用相同的可见区，链接命中仍由原版滚动容器裁剪。
                    float bottom = scrollPos.y + rect.height;
                    for (int i = page.FirstVisible(scrollPos.y); i < lines.Count; i += page.Blocks[i].Run)
                    {
                        Block block = page.Blocks[i];
                        float curY = block.Top;
                        if (curY >= bottom) break;
                        var line = lines[i];
                        if (line.Type == MarkdownLineType.Image)
                        {
                            RenderImageRun(lines, i, block.Run, curY, width);
                            continue;
                        }

                        switch (line.Type)
                        {
                            case MarkdownLineType.Header1:
                                RenderHeader(line.Text, block, curY, width, GameFont.Medium, Palette.Header1);
                                break;
                            case MarkdownLineType.Header2:
                                RenderHeader(line.Text, block, curY, width, GameFont.Small, Palette.Header2);
                                break;
                            case MarkdownLineType.Header3:
                                RenderHeader(line.Text, block, curY, width, GameFont.Small, Palette.Header3);
                                break;
                            case MarkdownLineType.Header4:
                                RenderHeader(line.Text, block, curY, width, GameFont.Small, Palette.Header4);
                                break;
                            case MarkdownLineType.Header5:
                                RenderHeader(line.Text, block, curY, width, GameFont.Small, Palette.Header5);
                                break;
                            case MarkdownLineType.Header6:
                                RenderHeader(line.Text, block, curY, width, GameFont.Small, Palette.Header6);
                                break;
                            case MarkdownLineType.Blockquote:
                                RenderBlockquote(line.Text, block, curY, width);
                                break;
                            case MarkdownLineType.BulletList:
                                RenderBulletList(line.Text, block, curY, width, line.ListLevel);
                                break;
                            case MarkdownLineType.OrderedList:
                                RenderOrderedList(line, block, curY, width, line.ListLevel);
                                break;
                            case MarkdownLineType.TaskList:
                                RenderTaskList(line.Text, block, curY, width, line.ListLevel, line.IsTaskCompleted);
                                break;
                            case MarkdownLineType.CodeBlock:
                                RenderCodeBlock(line, block, curY, width);
                                break;
                            case MarkdownLineType.Table:
                                RenderTable(line, block, curY, width, scrollPos.y, bottom);
                                break;
                            case MarkdownLineType.HorizontalRule:
                                RenderHorizontalRule(curY, width);
                                break;
                            case MarkdownLineType.Text:
                                RenderRichText(line.Text, block, curY, width);
                                break;
                            case MarkdownLineType.Empty:
                                break;
                        }
                    }
                }
                finally
                {
                    Widgets.EndScrollView();
                }
                return page.Height;
            }
            finally
            {
                Text.Font = previous;
            }
        }

        private static float BookSpacing => Palette == MarkdownPalette.Book || Palette == MarkdownPalette.Paper ? 4f : 0f;

        private static void RenderHeader(string text, Block block, float curY, float width, GameFont font, Color color)
        {
            Text.Font = font;
            GUI.color = color;

            string richText = block.RichText;
            float h = block.TextHeight;
            Rect r = new(0, curY, width, h);

            Widgets.Label(r, richText);
            DrawRichTextLinks(r, text);

            Text.Font = BodyFont;
            GUI.color = Color.white;
        }

        private static void RenderBlockquote(string text, Block block, float curY, float width)
        {
            float padLeft = 15f;
            float barWidth = 4f;
            float contentWidth = width - padLeft - barWidth - 10f;

            string richText = block.RichText;
            float h = block.TextHeight;

            // 左边框
            Rect barRect = new(padLeft, curY, barWidth, h + 10f);
            GUI.color = Palette.BlockquoteBar;
            GUI.DrawTexture(barRect, BaseContent.WhiteTex);
            GUI.color = Color.white;

            // 文本
            Rect textRect = new(padLeft + barWidth + 8f, curY + 5f, contentWidth, h);
            DrawBodyText(textRect, richText);
            DrawRichTextLinks(textRect, text);
        }

        private static void RenderBulletList(string text, Block block, float curY, float width, int level)
        {
            float indent = 10f + level * 20f;
            float bulletSize = 6f;
            float contentWidth = width - indent - bulletSize - 10f;

            string richText = block.RichText;
            float h = block.TextHeight;

            // 圆点
            Rect bulletRect = new(indent, curY + 6f, bulletSize, bulletSize);
            GUI.color = level == 0 ? Palette.BulletDot : Palette.BulletDotAlt;
            GUI.DrawTexture(bulletRect, BaseContent.WhiteTex);
            GUI.color = Color.white;

            // 文本
            Rect textRect = new(indent + bulletSize + 8f, curY, contentWidth, h);
            DrawBodyText(textRect, richText);
            DrawRichTextLinks(textRect, text);
        }

        private static void RenderTable(MarkdownLine line, Block block, float curY, float width, float top, float bottom)
        {
            if (line.TableCells == null || line.TableCells.Count == 0) return;

            float[] offsets = block.RowOffsets;
            int rows = offsets.Length - 1;
            int cols = System.Math.Max(1, line.TableCells.Count / rows);
            const float cellPadding = 8f;
            float tableX = 0f, tableY = curY, tableW = width;
            float cellWidth = tableW / cols;
            float tableHeight = offsets[rows];

            GUI.color = Palette.TableBg;
            GUI.DrawTexture(new Rect(tableX, tableY, tableW, tableHeight), BaseContent.WhiteTex);
            GUI.color = Color.white;

            // 大表格可能跨越多屏。偏移数组含末端边界，恰好落在行首时从该行开始。
            int first = System.Array.BinarySearch(offsets, top - tableY);
            if (first < 0) first = System.Math.Max(0, ~first - 1);
            int end = System.Array.BinarySearch(offsets, bottom - tableY);
            if (end < 0) end = System.Math.Min(rows, ~end);
            for (int i = first * cols; i < end * cols; i++)
            {
                var cell = line.TableCells[i];
                int row = i / cols;
                int col = i % cols;

                // 计算单元格位置
                float cellX = tableX + col * cellWidth;
                float cellY = tableY + offsets[row];
                float rowHeight = offsets[row + 1] - offsets[row];
                float cellW = cellWidth;

                // 对于最后一列，确保不超出表格
                if (col == cols - 1)
                {
                    cellW = tableW - cellX;
                }

                // 单元格内容区域
                float contentX = cellX + cellPadding;
                float contentY = cellY + 5f;
                float contentW = cellW - cellPadding * 2f;
                float contentH = rowHeight - 10f;

                if (contentW < 0) contentW = 0;

                Rect cellRect = new(contentX, contentY, contentW, contentH);

                if (row == 0)
                {
                    GUI.color = Palette.TableHeaderBg;
                    GUI.DrawTexture(new Rect(cellX, cellY, cellW, rowHeight), BaseContent.WhiteTex);
                    GUI.color = Color.white;
                }
                else if (Palette == MarkdownPalette.Paper && row % 2 == 0)
                    Widgets.DrawBoxSolid(new Rect(cellX, cellY, cellW, rowHeight), QingBookTheme.RowStripe);

                Text.Anchor = cell.Alignment;
                Text.Font = row == 0 ? GameFont.Small : BodyFont;
                DrawBodyText(cellRect, block.Cells[i]);
                if (row != 0 && ContainsLinkMarkup(cell.Text))
                    DrawRichTextLinks(cellRect, cell.Text);

                // 恢复默认设置
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
            }

            // 绘制边框（DrawBox / DrawLine* 都吃 GUI.color，所以这里染色即可）
            GUI.color = Palette.TableBorder;
            Widgets.DrawBox(new Rect(tableX, tableY, tableW, tableHeight));

            // 绘制列分隔线
            float tableRight = tableX + tableW;
            for (int col = 1; col < cols; col++)
            {
                float x = tableX + col * cellWidth;
                // 旧代码写的是 `x < tableW` —— x 是绝对坐标而 tableW 是宽度，
                // 只是因为 tableX 恰好为 0 才没暴露。改成与右边界比较，语义才正确。
                if (x < tableRight)
                {
                    Widgets.DrawLineVertical(x, tableY, tableHeight);
                }
            }

            // 绘制行分隔线（基于动态行高计算Y位置）
            for (int row = System.Math.Max(first, 1); row < rows && row <= end; row++)
            {
                float lineY = tableY + offsets[row];
                // 旧代码：Widgets.DrawLineHorizontal(tableX, lineY, tableX + tableW)
                // 第三个参数是**线宽**，却被传成了 x+width，于是每条行线都向右多画一整个表格的宽度，
                // 溢出到纸面区外面。改成正确的 tableW。
                Widgets.DrawLineHorizontal(tableX, lineY, tableW);
            }

            GUI.color = Color.white;

            // 恢复基准字体
            Text.Font = BodyFont;
        }

        private static void RenderHorizontalRule(float curY, float width)
        {
            Rect r = new(20f, curY + 7f, width - 40f, 2f);
            GUI.color = Palette.HorizontalRule;
            GUI.DrawTexture(r, BaseContent.WhiteTex);
            GUI.color = Color.white;
        }
    }
}
