using System;
using System.Collections.Generic;
using System.Text;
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
