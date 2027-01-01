using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using UnityEngine;
using Verse;

namespace QING_Traits
{

    /// <summary>识别缩进和列表标记，转换颜色并估算排版高度。</summary>
    internal static partial class MarkdownRenderer
    {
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

        // 三个调用方均按页保留解析列表，换内容时替换列表。弱键让旧页面随窗口一起释放。
        private static readonly ConditionalWeakTable<List<MarkdownLine>, PageLayout> layouts = new();

        private readonly record struct LayoutKey(int Count, float Width, float Scale, GameFont Font,
            MarkdownPalette Theme, string Language, float LineHeight);

        private sealed class PageLayout
        {
            internal LayoutKey Key;
            internal Block[] Blocks = [];
            internal float Height;

            internal void Ensure(List<MarkdownLine> lines, float width)
            {
                LayoutKey key = new(lines.Count, width, Prefs.UIScale, BodyFont, Palette,
                    LanguageDatabase.activeLanguage?.folderName, Text.LineHeight);
                if (Key == key) return;

                var blocks = new Block[lines.Count];
                float y = 0f;
                for (int i = 0; i < lines.Count;)
                {
                    var block = new Block { Top = y };
                    if (lines[i].Type == MarkdownLineType.Image)
                    {
                        block.Run = CountImageRun(lines, i);
                        y += EstimateImageRunHeight(lines, i, block.Run, width);
                    }
                    else
                    {
                        y += MeasureBlock(lines[i], width, block);
                    }
                    // 并排图片共享起点，目录跳到其中任意一张都落在整组顶部。
                    block.End = y;
                    Array.Fill(blocks, block, i, block.Run);
                    i += block.Run;
                }
                Blocks = blocks;
                Height = y;
                Key = key;
            }

            internal int FirstVisible(float top)
            {
                int lo = 0, hi = Blocks.Length;
                while (lo < hi)
                {
                    int mid = lo + (hi - lo) / 2;
                    if (Blocks[mid].End <= top) lo = mid + 1;
                    else hi = mid;
                }
                return lo;
            }
        }

        private sealed class Block
        {
            internal float Top, End, TextHeight;
            internal int Run = 1;
            internal string RichText;
            internal string[] CodeLines;
            internal float[] RowOffsets;
            internal string[] Cells;
        }

        private static float MeasureBlock(MarkdownLine line, float width, Block block)
        {
            float spacing = 0f;
            float minimum = 0f;
            switch (line.Type)
            {
                case >= MarkdownLineType.Header1 and <= MarkdownLineType.Header6:
                    Text.Font = line.Type == MarkdownLineType.Header1 ? GameFont.Medium : GameFont.Small;
                    spacing = BookSpacing + (line.Type switch
                    {
                        MarkdownLineType.Header1 => 12f,
                        MarkdownLineType.Header2 => 8f,
                        MarkdownLineType.Header3 => 6f,
                        MarkdownLineType.Header4 => 5f,
                        MarkdownLineType.Header5 => 4f,
                        _ => 3f
                    });
                    break;
                case MarkdownLineType.Blockquote:
                    width -= 29f;
                    spacing = 15f + BookSpacing;
                    break;
                case MarkdownLineType.BulletList:
                case MarkdownLineType.OrderedList:
                case MarkdownLineType.TaskList:
                    width -= 10f + line.ListLevel * 20f;
                    width -= line.Type switch
                    {
                        MarkdownLineType.BulletList => 16f,
                        MarkdownLineType.OrderedList => 30f,
                        _ => 26f
                    };
                    minimum = 24f;
                    break;
                case MarkdownLineType.CodeBlock:
                    block.CodeLines = line.Text.Split(["\r\n", "\r", "\n"], StringSplitOptions.None);
                    return block.CodeLines.Length * Text.LineHeight + 35f;
                case MarkdownLineType.Table:
                    return MeasureTable(line, width, block);
                case MarkdownLineType.HorizontalRule:
                    return 16f;
                case MarkdownLineType.Empty:
                    return 10f;
                default:
                    spacing = 6f;
                    break;
            }
            block.RichText = ConvertToUnityRichText(line.Text);
            block.TextHeight = Text.CalcHeight(block.RichText, width);
            Text.Font = BodyFont;
            return Mathf.Max(block.TextHeight, minimum) + spacing;
        }

        private static float MeasureTable(MarkdownLine line, float width, Block block)
        {
            if (line.TableCells == null || line.TableCells.Count == 0) return 0f;
            int rows = int.Parse(line.Text) + 1;
            int cols = Math.Max(1, line.TableCells.Count / rows);
            float cellWidth = width / cols;
            var offsets = block.RowOffsets = new float[rows + 1];
            block.Cells = new string[line.TableCells.Count];
            for (int i = 0; i < line.TableCells.Count; i++)
            {
                int row = i / cols, col = i % cols;
                float w = col == cols - 1 ? width - col * cellWidth : cellWidth;
                string raw = line.TableCells[i].Text;
                string label = row == 0 ? $"<b>{StripMarkup(raw)}</b>" : ConvertToUnityRichText(raw);
                block.Cells[i] = label;
                Text.Font = row == 0 ? GameFont.Small : BodyFont;
                float h = Text.CalcHeight(label, Mathf.Max(0f, w - 16f));
                offsets[row + 1] = Mathf.Max(offsets[row + 1], h + 10f);
            }
            Text.Font = BodyFont;
            for (int i = 1; i <= rows; i++)
                offsets[i] = offsets[i - 1] + Mathf.Max(32f, offsets[i]);
            return offsets[rows] + 15f + BookSpacing;
        }
    }
}
