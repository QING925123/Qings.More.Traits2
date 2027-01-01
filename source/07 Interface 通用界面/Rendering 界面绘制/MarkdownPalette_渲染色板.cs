using UnityEngine;

namespace QING_Traits
{
    /// <summary>
    /// 【Markdown 渲染色板】
    ///
    /// 为什么要有这个类：
    ///   原先 <see cref="MarkdownRenderer"/> 把 20 处色值硬编码在渲染方法里，
    ///   导致同一个渲染器只能有一种外观 —— 而它有两个使用者：
    ///     · Window_GlossaryBook（暖褐纸面书卷窗口）
    ///     · ModSettings_AuthorNote（原版深灰设置面板）
    ///   硬编码的冷蓝色系（H2 的 (0.6,0.8,1)、表头的 (0.1,0.15,0.25)）
    ///   贴在暖褐纸面上就像精装书壳里塞了块液晶屏。
    ///
    /// 做法：
    ///   把色值提成数据对象，渲染时读 <see cref="MarkdownRenderer.Palette"/>。
    ///   默认值是 <see cref="Vanilla"/> —— 与原硬编码色**逐值相同**，
    ///   所以作者说明面板的外观一个像素都不会变；书卷窗口通过
    ///   <see cref="MarkdownRenderer.Scope"/> 临时切到 <see cref="Book"/>。
    ///
    /// 全部为 readonly 静态字段，无运行时分配。
    /// </summary>
    public sealed class MarkdownPalette
    {
        // ── 标题 H1~H6 ──────────────────────────────────────────────
        /// <summary>H1（Medium 字号，全书最大标题）</summary>
        public Color Header1;
        /// <summary>H2（章节标题，原版是冷蓝 —— 书卷版改暖金）</summary>
        public Color Header2;
        public Color Header3;
        public Color Header4;
        public Color Header5;
        public Color Header6;

        // ── 引用块 ──────────────────────────────────────────────────
        /// <summary>引用块左侧竖条</summary>
        public Color BlockquoteBar;

        // ── 列表 ────────────────────────────────────────────────────
        /// <summary>无序列表圆点（一级）</summary>
        public Color BulletDot;
        /// <summary>无序列表圆点（二级及以下）</summary>
        public Color BulletDotAlt;
        /// <summary>有序列表的序号文字</summary>
        public Color OrderedNumber;
        /// <summary>任务列表复选框边框</summary>
        public Color CheckboxBorder;
        /// <summary>任务列表已完成的对勾</summary>
        public Color CheckboxCheck;

        // ── 代码 ────────────────────────────────────────────────────
        /// <summary>代码块底色</summary>
        public Color CodeBlockBg;
        /// <summary>代码块左上角的语言标签</summary>
        public Color CodeBlockLang;
        /// <summary>代码块正文</summary>
        public Color CodeBlockText;
        /// <summary>行内代码（`code`）的文字色</summary>
        public Color InlineCode;

        // ── 表格 ────────────────────────────────────────────────────
        /// <summary>表格正文区底色</summary>
        public Color TableBg;
        /// <summary>表头行底色（应比正文区更深/更重，用于压住表头）</summary>
        public Color TableHeaderBg;
        /// <summary>表格外框与行列分隔线（经由 GUI.color 生效）</summary>
        public Color TableBorder;

        // ── 其他 ────────────────────────────────────────────────────
        /// <summary>--- 水平分隔线</summary>
        public Color HorizontalRule;

        /// <summary>
        /// 原版配色（默认值）。**所有色值与原硬编码值逐字相同**，
        /// 改动前请确认没有第二个使用者在依赖它。
        /// </summary>
        public static readonly MarkdownPalette Vanilla = new()
        {
            Header1 = new Color(1f, 0.9f, 0.5f),
            Header2 = new Color(0.6f, 0.8f, 1f),
            Header3 = new Color(0.8f, 0.8f, 0.8f),
            Header4 = new Color(0.7f, 0.7f, 0.7f),
            Header5 = new Color(0.6f, 0.6f, 0.6f),
            Header6 = new Color(0.5f, 0.5f, 0.5f),
            BlockquoteBar = new Color(0.4f, 0.7f, 1f, 0.8f),
            BulletDot = new Color(0.7f, 0.7f, 0.7f),
            BulletDotAlt = new Color(0.5f, 0.5f, 0.5f),
            OrderedNumber = new Color(0.7f, 0.7f, 0.7f),
            CheckboxBorder = new Color(0.7f, 0.7f, 0.7f),
            CheckboxCheck = new Color(0.4f, 0.8f, 0.4f),
            CodeBlockBg = new Color(0.1f, 0.1f, 0.15f, 0.9f),
            CodeBlockLang = new Color(0.5f, 0.5f, 0.7f),
            CodeBlockText = new Color(0.8f, 0.8f, 0.8f),
            InlineCode = new Color(0.8f, 0.8f, 0.8f),
            TableBg = new Color(0.15f, 0.15f, 0.2f, 0.8f),
            TableHeaderBg = new Color(0.1f, 0.15f, 0.25f, 0.95f),
            TableBorder = new Color(0.4f, 0.4f, 0.4f, 0.8f),
            HorizontalRule = new Color(0.4f, 0.4f, 0.4f, 0.5f),
        };

        /// <summary>
        /// 书卷配色：暖褐纸面 + 烫金，与 <see cref="QingBookTheme"/> 同一套语言。
        /// 只由 Window_GlossaryBook 通过 Scope 激活，不影响作者说明面板。
        ///
        /// 明度阶梯刻意做成「H1 最亮 → H6 最暗」的连续坡度，
        /// 而不是原版那种冷暖混排（H1 暖黄、H2 冷蓝、H3~H6 中性灰）。
        /// </summary>
        public static readonly MarkdownPalette Paper = new()
        {
            Header1 = new(.22f,.16f,.11f),
            Header2 = new(.48f,.27f,.09f),
            Header3 = new(.22f,.19f,.14f),
            Header4 = new(.26f,.22f,.18f),
            Header5 = new(.28f,.24f,.20f),
            Header6 = new(.30f,.26f,.22f),
            BlockquoteBar = new(.68f,.42f,.08f),
            BulletDot = new(.45f,.28f,.08f),
            BulletDotAlt = new(.36f,.33f,.29f),
            OrderedNumber = new(.38f,.24f,.07f),
            CheckboxBorder = new(.33f,.28f,.22f),
            CheckboxCheck = new(.09f,.33f,.18f),
            CodeBlockBg = new(.83f,.77f,.66f,.44f),
            CodeBlockLang = new(.36f,.24f,.13f),
            CodeBlockText = new(.18f,.19f,.21f),
            InlineCode = new(.38f,.21f,.10f),
            TableBg = new(.98f,.95f,.88f,.46f),
            TableHeaderBg = new(.84f,.76f,.62f,.66f),
            TableBorder = new(.41f,.34f,.24f,.64f),
            HorizontalRule = new(.41f,.34f,.24f,.46f)
        };

        public static readonly MarkdownPalette Book = new()
        {
            Header1 = new Color(0.95f, 0.83f, 0.57f),
            Header2 = new Color(0.88f, 0.74f, 0.44f),
            Header3 = new Color(0.93f, 0.90f, 0.82f),
            Header4 = new Color(0.84f, 0.80f, 0.72f),
            Header5 = new Color(0.76f, 0.72f, 0.63f),
            Header6 = new Color(0.68f, 0.64f, 0.56f),
            BlockquoteBar = new Color(0.62f, 0.47f, 0.25f, 0.80f),
            BulletDot = new Color(0.62f, 0.47f, 0.25f),
            BulletDotAlt = new Color(0.62f, 0.47f, 0.25f, 0.55f),
            OrderedNumber = new Color(0.70f, 0.66f, 0.58f),
            CheckboxBorder = new Color(0.70f, 0.66f, 0.58f),
            CheckboxCheck = new Color(0.62f, 0.78f, 0.45f),
            CodeBlockBg = new Color(0.10f, 0.082f, 0.062f, 0.92f),
            CodeBlockLang = new Color(0.62f, 0.47f, 0.25f, 0.85f),
            CodeBlockText = new Color(0.82f, 0.78f, 0.70f),
            InlineCode = new Color(0.85f, 0.79f, 0.65f),
            TableBg = new Color(0.115f, 0.09f, 0.068f, 0.90f),
            TableHeaderBg = new Color(0.24f, 0.19f, 0.135f, 0.95f),
            TableBorder = new Color(0.42f, 0.33f, 0.20f, 0.80f),
            HorizontalRule = new Color(0.42f, 0.33f, 0.20f, 0.60f),
        };

        /// <summary>
        /// 科技配色：冷青主调，与 <see cref="QingTheme"/> 的 AccentCyan 系逐值对齐。
        /// 只由公告板（<see cref="Window_NoticeBoard"/>）通过 Scope 激活。
        ///
        /// 与 Vanilla 的差别不只是「换个色」：
        ///   · 标题坡度从 H1 到 H6 是单调变暗的连续色阶，而不是冷暖混排；
        ///   · 表格底色带一点青，与面板底色同源，贴上去不会有「补丁块」感；
        ///   · 代码块底色比面板更深，靠明度差分层，不靠边框。
        /// </summary>
        public static readonly MarkdownPalette Tech = new()
        {
            Header1 = new Color(0.55f, 0.88f, 1.00f),
            Header2 = new Color(0.46f, 0.80f, 0.96f),
            Header3 = new Color(0.80f, 0.90f, 0.96f),
            Header4 = new Color(0.72f, 0.82f, 0.90f),
            Header5 = new Color(0.64f, 0.73f, 0.82f),
            Header6 = new Color(0.56f, 0.64f, 0.72f),
            BlockquoteBar = new Color(0.40f, 0.80f, 1.00f, 0.75f),
            BulletDot = new Color(0.40f, 0.80f, 1.00f, 0.90f),
            BulletDotAlt = new Color(0.40f, 0.80f, 1.00f, 0.50f),
            OrderedNumber = new Color(0.62f, 0.72f, 0.82f),
            CheckboxBorder = new Color(0.45f, 0.62f, 0.72f),
            CheckboxCheck = new Color(0.55f, 0.88f, 0.55f),
            CodeBlockBg = new Color(0.035f, 0.048f, 0.062f, 0.95f),
            CodeBlockLang = new Color(0.40f, 0.80f, 1.00f, 0.80f),
            CodeBlockText = new Color(0.78f, 0.85f, 0.90f),
            InlineCode = new Color(0.72f, 0.88f, 0.98f),
            TableBg = new Color(0.060f, 0.078f, 0.098f, 0.90f),
            TableHeaderBg = new Color(0.10f, 0.16f, 0.21f, 0.95f),
            TableBorder = new Color(0.25f, 0.55f, 0.65f, 0.55f),
            HorizontalRule = new Color(0.25f, 0.55f, 0.65f, 0.45f),
        };
    }
}
