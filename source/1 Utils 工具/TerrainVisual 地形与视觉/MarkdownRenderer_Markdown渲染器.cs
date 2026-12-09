using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    // ============ 数据结构 ============

    public enum MarkdownLineType
    {
        Header1, Header2, Header3, Header4, Header5, Header6, // 标题
        Text, // 普通文本
        Image, // 图片
        Blockquote, // 引用块 >
        BulletList, // 无序列表项（带层级）
        OrderedList, // 有序列表项
        TaskList, // 任务列表项
        CodeBlock, // 代码块
        Table, // 表格
        HorizontalRule, // 分隔线 ---
        Empty
    }

    public enum InlineStyle { Normal, Bold, Italic, BoldItalic }

    public struct MarkdownLine
    {
        public MarkdownLineType Type;
        public string Text; // 主要文本
        public string Path; // 图片路径或链接URL
        public List<TableCell> TableCells; // 表格用
        public int ListLevel; // 列表层级
        public int ListNumber; // 有序列表编号
        public string CodeLanguage; // 代码块语言
        public bool IsTaskCompleted; // 任务列表项是否完成
    }

    public struct TableCell
    {
        public string Text;
        public TextAnchor Alignment;
    }

    public struct RichTextPart
    {
        public string Text;
        public InlineStyle Style;
        public Color Color;
        public bool HasCustomColor;
        public bool IsLink;
        public string LinkUrl;
    }

    // ============ 主渲染器 ============

    internal static class MarkdownRenderer
    {
        // 颜色缓存
        private static readonly Dictionary<string, Color> colorCache = [];

        // 点击链接回调
        public static Action<string> OnLinkClicked;

        /// <summary>
        /// 正文基准字体等级（由 Window_GlossaryBook 的字体缩放按钮控制）
        /// </summary>
        public static GameFont BodyFont { get; set; } = GameFont.Small;

        /// <summary>
        /// 当前渲染色板。默认 <see cref="MarkdownPalette.Vanilla"/>（与原硬编码色逐值相同）。
        ///
        /// 想换成书卷暖色**不要直接赋值** —— 那正是老代码的毛病（BodyFont / OnLinkClicked
        /// 都是裸静态字段，窗口关闭后仍污染作者说明面板）。请用 <see cref="Scope"/>：
        /// <code>
        /// using (new MarkdownRenderer.Scope(GameFont.Small, null, MarkdownPalette.Book))
        /// {
        ///     MarkdownRenderer.Render(rect, lines, ref scroll);
        /// }
        /// </code>
        /// 作用域结束时自动还原为进入前的值。
        /// </summary>
        public static MarkdownPalette Palette { get; private set; } = MarkdownPalette.Vanilla;

        /// <summary>
        /// 渲染上下文作用域：临时替换 <see cref="BodyFont"/>、<see cref="OnLinkClicked"/>、
        /// <see cref="Palette"/>，Dispose 时**原样还原**。
        ///
        /// 这是 MarkdownRenderer 全局状态问题的解法。渲染器本体仍是静态类
        /// （改造它要穿透 20 多个私有方法的签名，风险远大于收益），
        /// 但状态不再泄漏到别的界面：RimWorld 的 UI 是单线程帧内顺序执行，
        /// 作用域一出一进即还原，天然可重入。
        ///
        /// 注意：必须 Dispose —— 用 `using` 语句或 using 声明，别手写漏掉。
        /// </summary>
        public readonly struct Scope : IDisposable
        {
            private readonly GameFont _prevFont;
            private readonly Action<string> _prevLinkClicked;
            private readonly MarkdownPalette _prevPalette;

            /// <param name="font">正文基准字体；null 表示不改</param>
            /// <param name="onLinkClicked">链接回调；null 表示不改（保持外部已设的）</param>
            /// <param name="palette">渲染色板；null 表示不改</param>
            public Scope(GameFont? font = null, Action<string> onLinkClicked = null, MarkdownPalette palette = null)
            {
                _prevFont = BodyFont;
                _prevLinkClicked = OnLinkClicked;
                _prevPalette = Palette;

                if (font.HasValue)
                {
                    BodyFont = font.Value;
                }

                // 显式传 null 也当作「不改」：绝大多数调用方只关心色板，
                // 若把回调顺手清空，书卷窗口里的链接会一起失效。
                if (onLinkClicked != null)
                {
                    OnLinkClicked = onLinkClicked;
                }

                if (palette != null)
                {
                    Palette = palette;
                }
            }

            public void Dispose()
            {
                BodyFont = _prevFont;
                OnLinkClicked = _prevLinkClicked;
                Palette = _prevPalette;
            }
        }

        // ============ 解析入口 ============

        public static List<MarkdownLine> Parse(string text)
        {
            var parsedLines = new List<MarkdownLine>();
            string[] lines = text.Split(["\r\n", "\r", "\n"], StringSplitOptions.None);

            List<string> tableBuffer = null;
            List<string> codeBlockBuffer = null;
            string codeLanguage = null;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                string trimmed = line.TrimStart();

                // 代码块处理
                if (trimmed.StartsWith("```"))
                {
                    if (codeBlockBuffer != null)
                    {
                        // 代码块结束
                        string codeContent = string.Join("\n", codeBlockBuffer);
                        parsedLines.Add(new MarkdownLine
                        {
                            Type = MarkdownLineType.CodeBlock,
                            Text = codeContent,
                            CodeLanguage = codeLanguage
                        });
                        codeBlockBuffer = null;
                        codeLanguage = null;
                    }
                    else
                    {
                        // 代码块开始
                        codeBlockBuffer = [];
                        // 提取语言
                        codeLanguage = trimmed.Substring(3).Trim();
                    }
                    continue;
                }

                // 如果在代码块内，添加到缓冲区
                if (codeBlockBuffer != null)
                {
                    codeBlockBuffer.Add(line);
                    continue;
                }

                // 空行
                if (string.IsNullOrWhiteSpace(line))
                {
                    if (tableBuffer != null)
                    {
                        parsedLines.Add(ParseTable(tableBuffer));
                        tableBuffer = null;
                    }
                    parsedLines.Add(new MarkdownLine { Type = MarkdownLineType.Empty });
                    continue;
                }

                // 分隔线 --- *** ___
                if (Regex.IsMatch(trimmed, @"^(---+|\*\*\*+|___+)\s*$"))
                {
                    if (tableBuffer != null)
                    {
                        parsedLines.Add(ParseTable(tableBuffer));
                        tableBuffer = null;
                    }
                    parsedLines.Add(new MarkdownLine { Type = MarkdownLineType.HorizontalRule });
                    continue;
                }

                // 表格检测
                if (trimmed.StartsWith("|") && trimmed.EndsWith("|"))
                {
                    tableBuffer ??= [];
                    tableBuffer.Add(trimmed);
                    continue;
                }
                else if (tableBuffer != null)
                {
                    parsedLines.Add(ParseTable(tableBuffer));
                    tableBuffer = null;
                }

                // 引用块 >
                if (trimmed.StartsWith(">"))
                {
                    string content = trimmed.Substring(1).TrimStart();
                    parsedLines.Add(new MarkdownLine
                    {
                        Type = MarkdownLineType.Blockquote,
                        Text = ProcessInlineStyles(content)
                    });
                    continue;
                }

                // 列表项处理
                int indentLevel = GetIndentLevel(line);
                
                // 任务列表项 - [ ] 或 - [x]
                if (trimmed.StartsWith("- [ ") || trimmed.StartsWith("- [x]") || trimmed.StartsWith("- [X]"))
                {
                    bool isCompleted = trimmed.StartsWith("- [x]") || trimmed.StartsWith("- [X]");
                    string content = trimmed.Substring(isCompleted ? 5 : 4).TrimStart();
                    parsedLines.Add(new MarkdownLine
                    {
                        Type = MarkdownLineType.TaskList,
                        Text = ProcessInlineStyles(content),
                        ListLevel = Mathf.Min(indentLevel / 2, 3),
                        IsTaskCompleted = isCompleted
                    });
                    continue;
                }
                
                // 无序列表项 -
                else if (trimmed.StartsWith("- "))
                {
                    string content = trimmed.Substring(2);
                    parsedLines.Add(new MarkdownLine
                    {
                        Type = MarkdownLineType.BulletList,
                        Text = ProcessInlineStyles(content),
                        ListLevel = Mathf.Min(indentLevel / 2, 3) // 限制最大层级
                    });
                    continue;
                }

                // 无序列表项 ·（U+00B7 中点）与 ・（U+30FB 片假名中点）
                //
                // 为什么必须支持：标准 markdown 只认 "- "，但本项目
                // MoreTraits\BookContents 下 20 个 md 文件里共 325 处列表**全部**用「· 」起行。
                // 旧解析器把它们一律当普通 Text 渲染 —— 于是整页没有圆点、没有缩进、
                // 行距也走的是正文的 4px，读者看到的是一大坨没有层次的文字。
                else if (TryStripBulletMarker(trimmed, out string bulletContent))
                {
                    parsedLines.Add(new MarkdownLine
                    {
                        Type = MarkdownLineType.BulletList,
                        Text = ProcessInlineStyles(bulletContent),
                        ListLevel = Mathf.Min(indentLevel / 2, 3)
                    });
                    continue;
                }

                // 有序列表项 1. 2. 3.
                var orderedListMatch = Regex.Match(trimmed, @"^(\d+)\.\s+");
                if (orderedListMatch.Success)
                {
                    int listNumber = int.Parse(orderedListMatch.Groups[1].Value);
                    string content = trimmed.Substring(orderedListMatch.Length);
                    parsedLines.Add(new MarkdownLine
                    {
                        Type = MarkdownLineType.OrderedList,
                        Text = ProcessInlineStyles(content),
                        ListLevel = Mathf.Min(indentLevel / 2, 3),
                        ListNumber = listNumber
                    });
                    continue;
                }

                // 标题
                if (trimmed.StartsWith("# "))
                {
                    parsedLines.Add(new MarkdownLine
                    {
                        Type = MarkdownLineType.Header1,
                        Text = ProcessInlineStyles(trimmed.Substring(2).Trim())
                    });
                    continue;
                }
                if (trimmed.StartsWith("## "))
                {
                    parsedLines.Add(new MarkdownLine
                    {
                        Type = MarkdownLineType.Header2,
                        Text = ProcessInlineStyles(trimmed.Substring(3).Trim())
                    });
                    continue;
                }
                if (trimmed.StartsWith("### "))
                {
                    parsedLines.Add(new MarkdownLine
                    {
                        Type = MarkdownLineType.Header3,
                        Text = ProcessInlineStyles(trimmed.Substring(4).Trim())
                    });
                    continue;
                }
                if (trimmed.StartsWith("#### "))
                {
                    parsedLines.Add(new MarkdownLine
                    {
                        Type = MarkdownLineType.Header4,
                        Text = ProcessInlineStyles(trimmed.Substring(5).Trim())
                    });
                    continue;
                }
                if (trimmed.StartsWith("##### "))
                {
                    parsedLines.Add(new MarkdownLine
                    {
                        Type = MarkdownLineType.Header5,
                        Text = ProcessInlineStyles(trimmed.Substring(6).Trim())
                    });
                    continue;
                }
                if (trimmed.StartsWith("###### "))
                {
                    parsedLines.Add(new MarkdownLine
                    {
                        Type = MarkdownLineType.Header6,
                        Text = ProcessInlineStyles(trimmed.Substring(7).Trim())
                    });
                    continue;
                }

                // 图片 ![alt](path)
                var imgMatch = Regex.Match(trimmed, @"^!\[([^\]]*)\]\(([^)]+)\)");
                if (imgMatch.Success)
                {
                    parsedLines.Add(new MarkdownLine
                    {
                        Type = MarkdownLineType.Image,
                        Text = imgMatch.Groups[1].Value,
                        Path = imgMatch.Groups[2].Value
                    });
                    continue;
                }

                // 普通文本（包含内联链接和样式）
                parsedLines.Add(new MarkdownLine
                {
                    Type = MarkdownLineType.Text,
                    Text = ProcessInlineStyles(trimmed)
                });
            }

            // 处理未完成的代码块
            if (codeBlockBuffer != null)
            {
                string codeContent = string.Join("\n", codeBlockBuffer);
                parsedLines.Add(new MarkdownLine
                {
                    Type = MarkdownLineType.CodeBlock,
                    Text = codeContent,
                    CodeLanguage = codeLanguage
                });
            }

            // 处理未完成的表格
            if (tableBuffer != null)
            {
                parsedLines.Add(ParseTable(tableBuffer));
            }

            return parsedLines;
        }

        // ============ 内联样式处理 ============

        private static string ProcessInlineStyles(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;

            // 使用栈来处理嵌套样式
            return ProcessNestedStyles(text);
        }

        private static string ProcessNestedStyles(string text)
        {
            // 先处理span标签（包含颜色、加粗、斜体）
            text = ProcessSpanTags(text);

            // 处理加粗斜体组合
            text = ProcessBoldItalicCombined(text);

            // 处理单独的加粗
            text = ProcessBold(text);

            // 处理单独的斜体
            text = ProcessItalic(text);

            // 处理行内代码
            text = ProcessInlineCode(text);

            // 处理链接
            text = ProcessLinks(text);

            return text;
        }

        private static string ProcessSpanTags(string text)
        {
            return Regex.Replace(text, @"<span\s+style=""([^""]+)"">(.*?)</span>", match =>
            {
                string style = match.Groups[1].Value;
                string content = match.Groups[2].Value;

                // 递归处理内容内部的样式
                content = ProcessNestedStyles(content);

                Color color = Color.white;
                bool bold = false;
                bool italic = false;

                // 解析颜色
                var colorMatch = Regex.Match(style, @"color:\s*#([0-9A-Fa-f]{6})");
                if (colorMatch.Success)
                {
                    color = HexToColor(colorMatch.Groups[1].Value);
                }

                // 解析加粗和斜体
                if (style.Contains("font-weight:bold") || style.Contains("font-weight: bold"))
                {
                    bold = true;
                }
                if (style.Contains("font-style:italic") || style.Contains("font-style: italic"))
                {
                    italic = true;
                }

                // 构建样式标记
                string styleFlags = "";
                if (bold) styleFlags += "B";
                if (italic) styleFlags += "I";

                return $"\uE002{ColorToHex(color)}\uE003{styleFlags}\uE004{content}\uE005";
            }, RegexOptions.Singleline);
        }

        private static string ProcessBoldItalicCombined(string text)
        {
            // 处理 ***bold italic***（使用非贪婪匹配）
            return Regex.Replace(text, @"\*\*\*(.+?)\*\*\*", match =>
            {
                string content = ProcessNestedStyles(match.Groups[1].Value);
                return $"\uE006{content}\uE007";
            });
        }

        private static string ProcessBold(string text)
        {
            // 处理 **bold**，确保不是 *** 的一部分
            return Regex.Replace(text, @"(?<!\*)\*\*(?!\*)(.+?)(?<!\*)\*\*(?!\*)", match =>
            {
                string content = ProcessNestedStyles(match.Groups[1].Value);
                return $"\uE008{content}\uE009";
            });
        }

        private static string ProcessItalic(string text)
        {
            // 处理 *italic*，确保不是 ** 或 *** 的一部分
            return Regex.Replace(text, @"(?<!\*)\*(?!\*)(.+?)(?<!\*)\*(?!\*)", match =>
            {
                string content = ProcessNestedStyles(match.Groups[1].Value);
                return $"\uE00A{content}\uE00B";
            });
        }

        private static string ProcessLinks(string text)
        {
            // 匹配 [text](url)，使用非贪婪匹配
            return Regex.Replace(text, @"\[([^\]]+)\]\(([^)]+)\)", match =>
            {
                string linkText = ProcessNestedStyles(match.Groups[1].Value);
                string url = match.Groups[2].Value;
                return $"\uE100{linkText}\uE101{url}\uE102";
            });
        }

        private static string ProcessInlineCode(string text)
        {
            // 匹配 `code`，使用非贪婪匹配
            return Regex.Replace(text, @"`([^`]+)`", match =>
            {
                string code = match.Groups[1].Value;
                return $"\uE200{code}\uE201";
            });
        }

        // ============ 表格解析 ============

        private static MarkdownLine ParseTable(List<string> lines)
        {
            var cells = new List<TableCell>();
            var alignments = new List<TextAnchor>();

            // 第一行：表头
            string[] headers = ParseTableRow(lines[0]);
            foreach (var h in headers)
            {
                cells.Add(new TableCell { Text = ProcessInlineStyles(h.Trim()), Alignment = TextAnchor.MiddleCenter });
                alignments.Add(TextAnchor.MiddleCenter);
            }

            // 第二行：对齐格式
            int dataStart = 1;
            if (lines.Count > 1 && Regex.IsMatch(lines[1], @"^\|?[\s\-:|]+\|?$"))
            {
                string[] aligns = ParseTableRow(lines[1]);
                for (int i = 0; i < aligns.Length && i < alignments.Count; i++)
                {
                    string a = aligns[i].Trim();
                    if (a.StartsWith(":") && a.EndsWith(":")) alignments[i] = TextAnchor.MiddleCenter;
                    else if (a.EndsWith(":")) alignments[i] = TextAnchor.MiddleRight;
                    else alignments[i] = TextAnchor.MiddleLeft;
                }
                dataStart = 2;
            }

            // 数据行
            for (int i = dataStart; i < lines.Count; i++)
            {
                string[] data = ParseTableRow(lines[i]);
                for (int j = 0; j < data.Length && j < alignments.Count; j++)
                {
                    cells.Add(new TableCell
                    {
                        Text = ProcessInlineStyles(data[j].Trim()),
                        Alignment = alignments[j]
                    });
                }
            }

            return new MarkdownLine
            {
                Type = MarkdownLineType.Table,
                TableCells = cells,
                Text = (lines.Count - dataStart).ToString()
            };
        }

        private static string[] ParseTableRow(string line)
        {
            line = line.Trim('|');
            return line.Split(['|'], StringSplitOptions.None);
        }

        // ============ 渲染 ============

        public static float Render(Rect rect, List<MarkdownLine> lines, ref Vector2 scrollPos)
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

            curY += h + spacing;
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

            curY += h + 15f;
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

            curY += tableHeight + 15f;
        }

        private static void RenderHorizontalRule(ref float curY, float width)
        {
            Rect r = new(20f, curY + 7f, width - 40f, 2f);
            GUI.color = Palette.HorizontalRule;
            GUI.DrawTexture(r, BaseContent.WhiteTex);
            GUI.color = Color.white;
            curY += 16f;
        }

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

        // ============ 核心：富文本绘制 ============

        private static void DrawRichText(Rect rect, string text)
        {
            if (string.IsNullOrEmpty(text)) return;

            var parts = ParseRichTextParts(text);
            float x = rect.x;
            float y = rect.y;
            float maxY = y;

            var oldColor = GUI.color;
            var oldFont = Text.Font;

            foreach (var part in parts)
            {
                // 将部分文本按空格拆分成单词
                string[] words = part.Text.Split([' '], StringSplitOptions.RemoveEmptyEntries);
                for (int wordIndex = 0; wordIndex < words.Length; wordIndex++)
                {
                    string word = words[wordIndex];
                    // 如果不是第一个单词，在单词前添加空格
                    if (wordIndex > 0)
                    {
                        word = " " + word;
                    }

                    StringBuilder richText = new();

                    // 添加颜色（如果有）
                    if (part.HasCustomColor)
                    {
                        string hex = ColorToHex(part.Color);
                        richText.Append($"<color=#{hex}>");
                    }
                    else if (part.IsLink)
                    {
                        // 链接使用固定颜色
                        richText.Append("<color=#4D9AFF>");
                    }

                    // 添加样式
                    if (part.Style == InlineStyle.Bold || part.Style == InlineStyle.BoldItalic)
                    {
                        richText.Append("<b>");
                    }
                    if (part.Style == InlineStyle.Italic || part.Style == InlineStyle.BoldItalic)
                    {
                        richText.Append("<i>");
                    }

                    // 添加单词文本
                    richText.Append(word);

                    // 关闭标签（逆序）
                    if (part.Style == InlineStyle.Italic || part.Style == InlineStyle.BoldItalic)
                    {
                        richText.Append("</i>");
                    }
                    if (part.Style == InlineStyle.Bold || part.Style == InlineStyle.BoldItalic)
                    {
                        richText.Append("</b>");
                    }

                    if (part.HasCustomColor || part.IsLink)
                    {
                        richText.Append("</color>");
                    }

                    // 计算单词尺寸
                    Vector2 size = Text.CalcSize(richText.ToString());

                    // 换行处理
                    if (x + size.x > rect.xMax)
                    {
                        // 如果当前不是行首，则换行
                        if (x > rect.x)
                        {
                            x = rect.x;
                            y = maxY + Text.LineHeight;
                            maxY = y;
                        }
                        // 如果当前是行首但单词仍然超宽，则允许超出（无法换行）
                    }

                    Rect wordRect = new(x, y, size.x, size.y);

                    // 绘制单词
                    Widgets.Label(wordRect, richText.ToString());

                    // 链接点击检测（整个部分共享同一个链接URL）
                    if (part.IsLink)
                    {
                        if (Widgets.ButtonInvisible(wordRect))
                        {
                            FireLinkClick(part.LinkUrl);
                        }

                        // 悬停效果
                        if (Mouse.IsOver(wordRect))
                        {
                            Widgets.DrawHighlight(wordRect);
                        }
                    }

                    x += size.x;
                    maxY = Mathf.Max(maxY, y + size.y);
                }
            }

            Text.Font = oldFont;
            GUI.color = oldColor;
        }

        private static List<RichTextPart> ParseRichTextParts(string text)
        {
            var parts = new List<RichTextPart>();
            int i = 0;

            while (i < text.Length)
            {
                // 链接开始 \uE100text\uE101url\uE102
                if (text[i] == '\uE100')
                {
                    int textEnd = text.IndexOf('\uE101', i + 1);
                    int urlEnd = text.IndexOf('\uE102', textEnd + 1);

                    if (textEnd > 0 && urlEnd > 0)
                    {
                        string linkText = text.Substring(i + 1, textEnd - i - 1);
                        string url = text.Substring(textEnd + 1, urlEnd - textEnd - 1);

                        parts.Add(new RichTextPart
                        {
                            Text = linkText,
                            Style = InlineStyle.Normal,
                            IsLink = true,
                            LinkUrl = url
                        });

                        i = urlEnd + 1;
                        continue;
                    }
                }

                // 颜色区域 \uE002RRGGBB\uE003[BI]\uE004text\uE005
                if (text[i] == '\uE002' && i + 8 < text.Length)
                {
                    string hex = text.Substring(i + 1, 6);
                    i += 7;

                    if (text[i] == '\uE003')
                    {
                        i++;
                        string styleFlags = "";
                        while (i < text.Length && text[i] != '\uE004')
                        {
                            styleFlags += text[i];
                            i++;
                        }

                        if (i < text.Length && text[i] == '\uE004')
                        {
                            i++;
                            int contentEnd = text.IndexOf('\uE005', i);
                            if (contentEnd > i)
                            {
                                string content = text.Substring(i, contentEnd - i);

                                // 解析样式
                                InlineStyle style = InlineStyle.Normal;
                                if (styleFlags.Contains("B") && styleFlags.Contains("I"))
                                    style = InlineStyle.BoldItalic;
                                else if (styleFlags.Contains("B"))
                                    style = InlineStyle.Bold;
                                else if (styleFlags.Contains("I"))
                                    style = InlineStyle.Italic;

                                parts.Add(new RichTextPart
                                {
                                    Text = content,
                                    Style = style,
                                    Color = HexToColor(hex),
                                    HasCustomColor = true
                                });

                                i = contentEnd + 1;
                                continue;
                            }
                        }
                    }
                }

                // 粗体+斜体 \uE006...\uE007
                if (text[i] == '\uE006')
                {
                    int end = text.IndexOf('\uE007', i + 1);
                    if (end > i)
                    {
                        string content = text.Substring(i + 1, end - i - 1);
                        parts.Add(new RichTextPart
                        {
                            Text = content,
                            Style = InlineStyle.BoldItalic
                        });
                        i = end + 1;
                        continue;
                    }
                }

                // 粗体 \uE008...\uE009
                if (text[i] == '\uE008')
                {
                    int end = text.IndexOf('\uE009', i + 1);
                    if (end > i)
                    {
                        string content = text.Substring(i + 1, end - i - 1);
                        parts.Add(new RichTextPart
                        {
                            Text = content,
                            Style = InlineStyle.Bold
                        });
                        i = end + 1;
                        continue;
                    }
                }

                // 斜体 \uE00A...\uE00B
                if (text[i] == '\uE00A')
                {
                    int end = text.IndexOf('\uE00B', i + 1);
                    if (end > i)
                    {
                        string content = text.Substring(i + 1, end - i - 1);
                        parts.Add(new RichTextPart
                        {
                            Text = content,
                            Style = InlineStyle.Italic
                        });
                        i = end + 1;
                        continue;
                    }
                }

                // 行内代码 \uE200...\uE201
                if (text[i] == '\uE200')
                {
                    int end = text.IndexOf('\uE201', i + 1);
                    if (end > i)
                    {
                        string content = text.Substring(i + 1, end - i - 1);
                        parts.Add(new RichTextPart
                        {
                            Text = content,
                            Style = InlineStyle.Normal,
                            Color = Palette.InlineCode,
                            HasCustomColor = true
                        });
                        i = end + 1;
                        continue;
                    }
                }

                // 普通字符
                int start = i;
                while (i < text.Length && !IsSpecialChar(text[i]))
                {
                    i++;
                }

                if (i > start)
                {
                    string normalText = text.Substring(start, i - start);
                    parts.Add(new RichTextPart
                    {
                        Text = normalText,
                        Style = InlineStyle.Normal
                    });
                }
            }

            return parts;
        }

        // ============ 工具方法 ============

        private static bool IsSpecialChar(char c)
        {
            return c == '\uE100' || c == '\uE101' || c == '\uE102' ||
                   c == '\uE002' || c == '\uE003' || c == '\uE004' || c == '\uE005' ||
                   c == '\uE006' || c == '\uE007' || c == '\uE008' || c == '\uE009' ||
                   c == '\uE00A' || c == '\uE00B' ||
                   c == '\uE200' || c == '\uE201';
        }

        private static bool ContainsLinkMarkup(string text)
        {
            return text.Contains("\uE100");
        }

        private static string ConvertToUnityRichText(string text)
        {
            var parts = ParseRichTextParts(text);
            var sb = new StringBuilder();
            foreach (var part in parts)
            {
                // 添加颜色（如果有）
                if (part.HasCustomColor)
                {
                    string hex = ColorToHex(part.Color);
                    sb.Append($"<color=#{hex}>");
                }
                else if (part.IsLink)
                {
                    // 链接使用固定颜色
                    sb.Append("<color=#4D9AFF>");
                }

                // 添加样式
                if (part.Style == InlineStyle.Bold || part.Style == InlineStyle.BoldItalic)
                {
                    sb.Append("<b>");
                }
                if (part.Style == InlineStyle.Italic || part.Style == InlineStyle.BoldItalic)
                {
                    sb.Append("<i>");
                }

                // 添加文本
                sb.Append(part.Text);

                // 关闭标签（逆序）
                if (part.Style == InlineStyle.Italic || part.Style == InlineStyle.BoldItalic)
                {
                    sb.Append("</i>");
                }
                if (part.Style == InlineStyle.Bold || part.Style == InlineStyle.BoldItalic)
                {
                    sb.Append("</b>");
                }

                if (part.HasCustomColor || part.IsLink)
                {
                    sb.Append("</color>");
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// 统计行首缩进宽度（以「半角空格」为 1 个单位）。
        ///
        /// 制表符按 4、**全角空格 U+3000 按 2** 计 —— 中日文输入法敲出来的缩进
        /// 基本都是全角空格，若只认半角，`　· 子项` 这种想表达二级列表的行
        /// 会被算成 level 0，和父项并排站，层级全塌。
        /// （等宽中文字体里一个全角空格正好占两个半角位。）
        /// </summary>
        private static int GetIndentLevel(string line)
        {
            int spaces = 0;
            foreach (char c in line)
            {
                if (c == ' ')
                {
                    spaces++;
                }
                else if (c == '\t')
                {
                    spaces += 4;
                }
                else if (c == '\u3000')
                {
                    // IDEOGRAPHIC SPACE：一个汉字宽
                    spaces += 2;
                }
                else
                {
                    break;
                }
            }
            return spaces;
        }

        /// <summary>
        /// 识别「中点起行」的无序列表项并剥掉标记。
        ///
        /// 支持两种中点：U+00B7 '·'（项目实际在用的）与 U+30FB '・'（日文输入法容易打出来的）。
        /// 中点后面必须跟空白（半角空格 / 全角空格 / 制表符）才算列表，
        /// 否则像「共鸣·击杀」这种行内用词会被误判成列表。
        /// </summary>
        /// <param name="trimmed">已 TrimStart 的行</param>
        /// <param name="content">剥掉标记后的正文</param>
        private static bool TryStripBulletMarker(string trimmed, out string content)
        {
            content = null;

            if (string.IsNullOrEmpty(trimmed) || trimmed.Length < 2)
            {
                return false;
            }

            char head = trimmed[0];
            if (head != '\u00B7' && head != '\u30FB')
            {
                return false;
            }

            // 第二个字符必须是空白，避免把行内中点当列表标记
            if (!char.IsWhiteSpace(trimmed[1]))
            {
                return false;
            }

            content = trimmed.Substring(2).TrimStart();
            return true;
        }

        private static Color HexToColor(string hex)
        {
            if (colorCache.TryGetValue(hex, out Color cached))
                return cached;

            try
            {
                int r = Convert.ToInt32(hex.Substring(0, 2), 16);
                int g = Convert.ToInt32(hex.Substring(2, 2), 16);
                int b = Convert.ToInt32(hex.Substring(4, 2), 16);
                Color color = new(r / 255f, g / 255f, b / 255f);
                colorCache[hex] = color;
                return color;
            }
            catch (System.Exception ex)
            {
                LogUtil.ErrorOnce(ex);
                return Color.white;
            }
        }

        private static string ColorToHex(Color color)
        {
            int r = Mathf.RoundToInt(color.r * 255);
            int g = Mathf.RoundToInt(color.g * 255);
            int b = Mathf.RoundToInt(color.b * 255);
            return $"{r:X2}{g:X2}{b:X2}";
        }

        private static string StripMarkup(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;

            // 1. 移除所有特殊标记
            text = Regex.Replace(text, @"[\uE100-\uE10F]", "");
            text = Regex.Replace(text, @"[\uE000-\uE0FF]", "");

            // 2. 移除Unity富文本标签（但保留实际文本）
            text = Regex.Replace(text, @"<b>|</b>|<i>|</i>|<u>|</u>|<color[^>]*>|</color>", "");

            // 3. 移除span标签但保留内容
            text = Regex.Replace(text, @"<span[^>]*>|</span>", "");

            // 4. 移除markdown样式标记
            text = Regex.Replace(text, @"\*\*\*|\*\*|\*", "");

            return text;
        }

        /// <summary>
        /// 估算一行渲染后占用的高度。
        ///
        /// ⚠️ 这里的每条公式都**必须**与对应 Render* 方法的 curY 增量逐项一致，
        /// 否则 Widgets.BeginScrollView(viewRect) 的高度算错，表现为「页面底部滚不到」
        /// 或「滚到底还有一大片空白」。改动渲染侧行距/缩进时，回来把这边的数字一起改。
        /// </summary>
        private static float EstimateHeight(MarkdownLine line, float width)
        {
            switch (line.Type)
            {
                case MarkdownLineType.Header1:
                    return Text.CalcHeight(ConvertToUnityRichText(line.Text), width) + 12f;
                case MarkdownLineType.Header2:
                    return Text.CalcHeight(ConvertToUnityRichText(line.Text), width) + 8f;
                case MarkdownLineType.Header3:
                    return Text.CalcHeight(ConvertToUnityRichText(line.Text), width) + 6f;
                case MarkdownLineType.Header4:
                    return Text.CalcHeight(ConvertToUnityRichText(line.Text), width) + 5f;
                case MarkdownLineType.Header5:
                    return Text.CalcHeight(ConvertToUnityRichText(line.Text), width) + 4f;
                case MarkdownLineType.Header6:
                    return Text.CalcHeight(ConvertToUnityRichText(line.Text), width) + 3f;
                case MarkdownLineType.Blockquote:
                    // 与 RenderBlockquote 一致：padLeft 15 + barWidth 4 + 尾巴 10 = 29
                    return Text.CalcHeight(ConvertToUnityRichText(line.Text), width - 29f) + 15f;
                case MarkdownLineType.BulletList:
                    // 与 RenderBulletList 一致：indent(10+level*20) + bulletSize 6 + 10
                    return Mathf.Max(
                        Text.CalcHeight(ConvertToUnityRichText(line.Text), width - 26f - line.ListLevel * 20f),
                        24f);
                case MarkdownLineType.OrderedList:
                    // 与 RenderOrderedList 一致：indent(10+level*20) + numberSize 20 + 10
                    return Mathf.Max(
                        Text.CalcHeight(ConvertToUnityRichText(line.Text), width - 40f - line.ListLevel * 20f),
                        24f);
                case MarkdownLineType.TaskList:
                    // 与 RenderTaskList 一致：indent(10+level*20) + checkboxSize 16 + 10
                    return Mathf.Max(
                        Text.CalcHeight(ConvertToUnityRichText(line.Text), width - 36f - line.ListLevel * 20f),
                        24f);
                case MarkdownLineType.CodeBlock:
                    string[] lines = line.Text.Split(["\r\n", "\r", "\n"], StringSplitOptions.None);
                    return lines.Length * Text.LineHeight + 35f; // 25f for header + 10f padding
                case MarkdownLineType.Table:
                    int tRows = int.Parse(line.Text) + 1;
                    int tCols = line.TableCells.Count / tRows;
                    if (tCols == 0) tCols = 1;
                    float tCellW = width / tCols;
                    float minRowH = 32f;
                    float[] tRowHs = new float[tRows];
                    for (int i = 0; i < line.TableCells.Count; i++)
                    {
                        int row = i / tCols;
                        int col = i % tCols;
                        float cw = tCellW;
                        if (col == tCols - 1)
                            cw = width - col * tCellW;
                        float cwContent = cw - 16f;
                        if (cwContent < 0) cwContent = 0;
                        float textH = Text.CalcHeight(StripMarkup(line.TableCells[i].Text), cwContent);
                        tRowHs[row] = Mathf.Max(tRowHs[row], textH + 10f);
                    }
                    float tTotal = 0f;
                    for (int i = 0; i < tRows; i++)
                        tTotal += Mathf.Max(tRowHs[i], minRowH);
                    return tTotal + 15f;
                case MarkdownLineType.HorizontalRule:
                    return 16f;
                case MarkdownLineType.Text:
                    // 与 RenderRichText 的 curY 增量一致（h + 6f）
                    return Text.CalcHeight(ConvertToUnityRichText(line.Text), width) + 6f;
                case MarkdownLineType.Empty:
                    return 10f;
                default:
                    return 20f;
            }
        }
    }
}