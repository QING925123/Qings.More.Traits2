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
            // 使用 BodyFont 作为正文基准字体（由外部字体缩放按钮控制）。
            // 存旧值、出口还原：Text.Font 是全局状态，渲染完不还原会让同帧后续控件
            // 全部沿用这里设的字号（书卷窗口的大号字会漏到别处去）。
            GameFont prevFont = Text.Font;
            Text.Font = BodyFont;

            float contentWidth = rect.width - 25f;

            // 高度累加：连续的图片行会被合并成"一行并排"，必须按同样规则估算。
            // 若此处与渲染不一致（旧版对图片硬编码 200f），viewRect 高度会偏小，
            // 导致页面底部被 ScrollView 裁掉、滚不到底。
            float totalHeight = 0f;
            for (int i = 0; i < lines.Count; i++)
            {
                if (i == jumpLine) scrollPos.y = totalHeight;
                if (lines[i].Type == MarkdownLineType.Image)
                {
                    int run = CountImageRun(lines, i);
                    totalHeight += EstimateImageRunHeight(lines, i, run, contentWidth);
                    i += run - 1;
                }
                else
                {
                    totalHeight += EstimateHeight(lines[i], contentWidth);
                }
            }

            // 增加额外的底部空间，确保内容完全显示
            float extraSpace = 100f;
            Rect viewRect = new(0, 0, contentWidth, totalHeight + extraSpace);
            Widgets.BeginScrollView(rect, ref scrollPos, viewRect);

            float curY = 0f;
            float width = viewRect.width;

            for (int i = 0; i < lines.Count; i++)
            {
                var line = lines[i];

                // 连续图片行 → 横向并排渲染（单张时行为与旧版一致：全宽居中）
                if (line.Type == MarkdownLineType.Image)
                {
                    int run = CountImageRun(lines, i);
                    RenderImageRun(lines, i, run, ref curY, width);
                    i += run - 1;
                    continue;
                }

                switch (line.Type)
                {
                    case MarkdownLineType.Header1:
                        RenderHeader(line.Text, ref curY, width, GameFont.Medium, Palette.Header1, 12f);
                        break;
                    case MarkdownLineType.Header2:
                        RenderHeader(line.Text, ref curY, width, GameFont.Small, Palette.Header2, 8f);
                        break;
                    case MarkdownLineType.Header3:
                        RenderHeader(line.Text, ref curY, width, GameFont.Small, Palette.Header3, 6f);
                        break;
                    case MarkdownLineType.Header4:
                        RenderHeader(line.Text, ref curY, width, GameFont.Small, Palette.Header4, 5f);
                        break;
                    case MarkdownLineType.Header5:
                        RenderHeader(line.Text, ref curY, width, GameFont.Small, Palette.Header5, 4f);
                        break;
                    case MarkdownLineType.Header6:
                        RenderHeader(line.Text, ref curY, width, GameFont.Small, Palette.Header6, 3f);
                        break;
                    case MarkdownLineType.Blockquote:
                        RenderBlockquote(line.Text, ref curY, width);
                        break;
                    case MarkdownLineType.BulletList:
                        RenderBulletList(line.Text, ref curY, width, line.ListLevel);
                        break;
                    case MarkdownLineType.OrderedList:
                        RenderOrderedList(line, ref curY, width, line.ListLevel);
                        break;
                    case MarkdownLineType.TaskList:
                        RenderTaskList(line.Text, ref curY, width, line.ListLevel, line.IsTaskCompleted);
                        break;
                    case MarkdownLineType.CodeBlock:
                        RenderCodeBlock(line, ref curY, width);
                        break;
                    case MarkdownLineType.Table:
                        RenderTable(line, ref curY, width);
                        break;
                    case MarkdownLineType.HorizontalRule:
                        RenderHorizontalRule(ref curY, width);
                        break;
                    case MarkdownLineType.Text:
                        RenderRichText(line.Text, ref curY, width);
                        break;
                    case MarkdownLineType.Empty:
                        curY += 10f;
                        break;
                }
            }

            Widgets.EndScrollView();
            Text.Font = prevFont;
            return curY;
        }

        // ============ 具体渲染方法 ============

        private static float BookSpacing => Palette == MarkdownPalette.Book ? 4f : 0f;

        private static float HeaderHeight(MarkdownLine line, float width, float spacing)
        {
            var previous = Text.Font;
            Text.Font = line.Type == MarkdownLineType.Header1 ? GameFont.Medium : GameFont.Small;
            float height = Text.CalcHeight(ConvertToUnityRichText(line.Text), width);
            Text.Font = previous;
            return height + spacing + BookSpacing;
        }

        private static void RenderHeader(string text, ref float curY, float width,
            GameFont font, Color color, float spacing)
        {
            Text.Font = font;
            GUI.color = color;

            string richText = ConvertToUnityRichText(text);
            float h = Text.CalcHeight(richText, width);
            Rect r = new(0, curY, width, h);

            Widgets.Label(r, richText);
            DrawRichTextLinks(r, text);

            curY += h + spacing + BookSpacing;
            Text.Font = BodyFont;
            GUI.color = Color.white;
        }

        private static void RenderBlockquote(string text, ref float curY, float width)
        {
            float padLeft = 15f;
            float barWidth = 4f;
            float contentWidth = width - padLeft - barWidth - 10f;

            string richText = ConvertToUnityRichText(text);
            float h = Text.CalcHeight(richText, contentWidth);

            // 左边框
            Rect barRect = new(padLeft, curY, barWidth, h + 10f);
            GUI.color = Palette.BlockquoteBar;
            GUI.DrawTexture(barRect, BaseContent.WhiteTex);
            GUI.color = Color.white;

            // 文本
            Rect textRect = new(padLeft + barWidth + 8f, curY + 5f, contentWidth, h);
            Widgets.Label(textRect, richText);
            DrawRichTextLinks(textRect, text);

            curY += h + 15f + BookSpacing;
        }

        private static void RenderBulletList(string text, ref float curY, float width, int level)
        {
            float indent = 10f + level * 20f;
            float bulletSize = 6f;
            float contentWidth = width - indent - bulletSize - 10f;

            string richText = ConvertToUnityRichText(text);
            float h = Text.CalcHeight(richText, contentWidth);

            // 圆点
            Rect bulletRect = new(indent, curY + 6f, bulletSize, bulletSize);
            GUI.color = level == 0 ? Palette.BulletDot : Palette.BulletDotAlt;
            GUI.DrawTexture(bulletRect, BaseContent.WhiteTex);
            GUI.color = Color.white;

            // 文本
            Rect textRect = new(indent + bulletSize + 8f, curY, contentWidth, h);
            Widgets.Label(textRect, richText);
            DrawRichTextLinks(textRect, text);

            curY += Mathf.Max(h, 24f);
        }

        private static void RenderTable(MarkdownLine line, ref float curY, float width)
        {
            if (line.TableCells == null || line.TableCells.Count == 0) return;

            int rows = int.Parse(line.Text) + 1;
            int cols = line.TableCells.Count / rows;
            if (cols == 0) cols = 1;

            float cellPadding = 8f;
            float minRowHeight = 32f;

            // 表格边界
            float tableX = 0f;
            float tableY = curY;
            float tableW = width;

            // 计算列宽
            float cellWidth = tableW / cols;

            // === 第一遍：计算每行所需高度 ===
            float[] rowHeights = new float[rows];
            for (int i = 0; i < line.TableCells.Count; i++)
            {
                var cell = line.TableCells[i];
                int row = i / cols;
                int col = i % cols;

                // 计算当前单元格可用宽度
                float cellW = cellWidth;
                if (col == cols - 1)
                {
                    cellW = tableW - col * cellWidth;
                }

                float contentW = cellW - cellPadding * 2f;
                if (contentW < 0) contentW = 0;

                // 根据文本内容计算实际所需高度（支持自动换行）
                float textH = Text.CalcHeight(StripMarkup(cell.Text), contentW);
                float cellH = textH + 10f; // 上下各5px padding

                rowHeights[row] = Mathf.Max(rowHeights[row], cellH);
            }

            // 确保最小行高
            for (int i = 0; i < rows; i++)
            {
                rowHeights[i] = Mathf.Max(rowHeights[i], minRowHeight);
            }

            // 计算表格总高度
            float tableHeight = 0f;
            for (int i = 0; i < rows; i++)
            {
                tableHeight += rowHeights[i];
            }

            // 绘制表格背景
            GUI.color = Palette.TableBg;
            GUI.DrawTexture(new Rect(tableX, tableY, tableW, tableHeight), BaseContent.WhiteTex);
            GUI.color = Color.white;

            // === 第二遍：绘制单元格 ===
            // 计算每行的起始Y坐标
            float[] rowStartY = new float[rows];
            float currentY = tableY;
            for (int i = 0; i < rows; i++)
            {
                rowStartY[i] = currentY;
                currentY += rowHeights[i];
            }

            for (int i = 0; i < line.TableCells.Count; i++)
            {
                var cell = line.TableCells[i];
                int row = i / cols;
                int col = i % cols;

                // 计算单元格位置
                float cellX = tableX + col * cellWidth;
                float cellY = rowStartY[row];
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
                float contentH = rowHeights[row] - 10f;

                if (contentW < 0) contentW = 0;

                Rect cellRect = new(contentX, contentY, contentW, contentH);

                // 表头
                if (row == 0)
                {
                    // 表头背景 - 更深的颜色
                    GUI.color = Palette.TableHeaderBg;
                    GUI.DrawTexture(new Rect(cellX, cellY, cellW, rowHeights[row]), BaseContent.WhiteTex);
                    GUI.color = Color.white;

                    // 表头文字
                    Text.Anchor = cell.Alignment;
                    Text.Font = GameFont.Small;
                    string cleanText = StripMarkup(cell.Text);
                    string richText = $"<b>{cleanText}</b>";
                    Widgets.Label(cellRect, richText);
                }
                else
                {
                    // 普通单元格（支持富文本和自动换行）
                    Text.Anchor = cell.Alignment;
                    Text.Font = BodyFont;
                    string cellRichText = ConvertToUnityRichText(cell.Text);
                    Widgets.Label(cellRect, cellRichText);
                    if (ContainsLinkMarkup(cell.Text))
                    {
                        DrawRichTextLinks(cellRect, cell.Text);
                    }
                }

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
            float lineY = tableY;
            for (int row = 1; row < rows; row++)
            {
                lineY += rowHeights[row - 1];
                // 旧代码：Widgets.DrawLineHorizontal(tableX, lineY, tableX + tableW)
                // 第三个参数是**线宽**，却被传成了 x+width，于是每条行线都向右多画一整个表格的宽度，
                // 溢出到纸面区外面。改成正确的 tableW。
                Widgets.DrawLineHorizontal(tableX, lineY, tableW);
            }

            GUI.color = Color.white;

            // 恢复基准字体
            Text.Font = BodyFont;

            curY += tableHeight + 15f + BookSpacing;
        }

        private static void RenderHorizontalRule(ref float curY, float width)
        {
            Rect r = new(20f, curY + 7f, width - 40f, 2f);
            GUI.color = Palette.HorizontalRule;
            GUI.DrawTexture(r, BaseContent.WhiteTex);
            GUI.color = Color.white;
            curY += 16f;
        }
    }
}
