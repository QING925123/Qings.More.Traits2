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

    internal static partial class MarkdownRenderer
    {
        // 颜色缓存
        private static readonly Dictionary<string, Color> colorCache = [];

        // 点击链接回调
        private static Action<string> OnLinkClicked;

        /// <summary>
        /// 正文基准字体等级（由 Window_GlossaryBook 的字体缩放按钮控制）
        /// </summary>
        public static GameFont BodyFont { get; private set; } = GameFont.Small;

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
    }
}
