using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using Verse;

namespace QING_Traits
{

    /// <summary>分解富文本片段并绘制，处理内联颜色、样式与链接。</summary>
    internal static partial class MarkdownRenderer
    {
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
                        richText.Append(Palette == MarkdownPalette.Paper ? "<color=#255A79>" : "<color=#4D9AFF>");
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
                    sb.Append(Palette == MarkdownPalette.Paper ? "<color=#255A79>" : "<color=#4D9AFF>");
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
    }
}
