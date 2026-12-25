using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using Verse;

namespace QING_Traits
{

    /// <summary>解析段落、行内标记和表格，输出供绘制和测量使用的行数据。</summary>
    internal static partial class MarkdownRenderer
    {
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
    }
}
