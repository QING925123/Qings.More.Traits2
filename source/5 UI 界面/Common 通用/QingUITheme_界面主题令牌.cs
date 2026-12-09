using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 【设计令牌层 · L0】
    ///
    /// 本工程的界面配色/间距过去散落在各文件里硬编码：
    ///   GUI.color 273 处、Text.Font 127 处、Text.Anchor 126 处，
    ///   且存在三套并存的「科技蓝」——(0.4,0.8,1)、(0.2,0.8,1.0)、(0.8,0.95,1)。
    ///
    /// QingTheme 把这些值收敛成唯一定义点：
    ///   改一处即可全局换肤，且新代码不再需要记颜色数值。
    ///
    /// 全部为 readonly 静态字段/常量，无运行时分配。
    /// </summary>
    internal static class QingTheme
    {
        // ═══════════════════════════════════════════════════════════
        // 颜色令牌（沿用主人指定的青色科技蓝为主色，金色仅作强调）
        // ═══════════════════════════════════════════════════════════

        /// <summary>面板底色：近黑蓝，半透明，让底下的原版窗口透一点点出来</summary>
        public static readonly Color PanelBg = new(0.075f, 0.085f, 0.105f, 0.94f);

        /// <summary>次级面板底色：比主面板略亮，用于嵌套区块</summary>
        public static readonly Color PanelBgAlt = new(0.11f, 0.125f, 0.15f, 0.88f);

        /// <summary>卡片底色：最深的一档，用于行内小卡片</summary>
        public static readonly Color CardBg = new(0.055f, 0.065f, 0.082f, 0.9f);

        /// <summary>边框（静默态）：低对比，只负责勾出边界</summary>
        public static readonly Color BorderDim = new(0.25f, 0.55f, 0.65f, 0.32f);

        /// <summary>边框（激活态）：悬停/选中时使用</summary>
        public static readonly Color BorderActive = new(0.35f, 0.78f, 0.95f, 0.85f);

        /// <summary>主色：青色科技蓝（统一过去那三套蓝）</summary>
        public static readonly Color AccentCyan = new(0.4f, 0.8f, 1f, 1f);

        /// <summary>主色（弱）：用于行悬停竖条、辅助装饰</summary>
        public static readonly Color AccentCyanDim = new(0.4f, 0.8f, 1f, 0.45f);

        /// <summary>强调色：金色，仅用于等级/稀有度这类需要「贵重感」的场合</summary>
        public static readonly Color AccentAmber = new(0.7f, 0.55f, 0.3f, 1f);

        /// <summary>主文本：略偏冷的白，避免纯白在深底上刺眼</summary>
        public static readonly Color TextMain = new(0.88f, 0.92f, 0.96f, 1f);

        /// <summary>次级文本</summary>
        public static readonly Color TextDim = new(0.62f, 0.66f, 0.72f, 1f);

        /// <summary>弱化文本：提示语、禁用态说明</summary>
        public static readonly Color TextMuted = new(0.48f, 0.52f, 0.58f, 1f);

        /// <summary>行悬停底色：极淡的白，靠它自己叠在面板上产生"浮起"错觉</summary>
        public static readonly Color RowHoverBg = new(1f, 1f, 1f, 0.055f);

        /// <summary>面板顶部内高光线：模拟金属边缘受光</summary>
        public static readonly Color PanelTopHighlight = new(0.55f, 0.85f, 1f, 0.1f);

        /// <summary>危险/超限（复用过去 (1,0.8,0) 与红色的语义）</summary>
        public static readonly Color Danger = new(0.95f, 0.42f, 0.38f, 1f);

        /// <summary>警告</summary>
        public static readonly Color Warning = new(0.98f, 0.76f, 0.28f, 1f);

        /// <summary>正常/达标</summary>
        public static readonly Color Success = new(0.55f, 0.88f, 0.55f, 1f);

        // ═══════════════════════════════════════════════════════════
        // 间距令牌（4 的倍数体系，避免过去 5/8/10/12/15/16/20 混用）
        // ═══════════════════════════════════════════════════════════

        public const float GapXS = 2f;
        public const float GapS = 4f;
        public const float GapM = 8f;
        public const float GapL = 12f;
        public const float GapXL = 20f;

        /// <summary>区块之间的间隔</summary>
        public const float SectionGap = 22f;

        /// <summary>标准行高（复选框、按钮行）</summary>
        public const float RowH = 34f;

        /// <summary>标签行高（单行文字）</summary>
        public const float LabelH = 22f;

        /// <summary>滑块行高</summary>
        public const float SliderH = 26f;

        /// <summary>区块标题高度</summary>
        public const float TitleH = 26f;

        /// <summary>面板内左右内边距</summary>
        public const float PanelPadX = 12f;

        /// <summary>面板内上下内边距</summary>
        public const float PanelPadY = 10f;

        /// <summary>四角 L 形角标的臂长</summary>
        public const float CornerLen = 10f;

        /// <summary>标题左侧竖色条宽度</summary>
        public const float AccentBarW = 3f;

        /// <summary>滚动视图留出的滚动条宽度</summary>
        public const float ScrollbarW = 16f;
    }

    /// <summary>
    /// 【GUI 状态作用域 · L0】
    ///
    /// 过去整个工程都是手写 save/restore：
    ///     GUI.color = xxx; ...; GUI.color = Color.white;
    /// 一旦中途 return / throw，颜色就永久串掉（本工程这类写法有 526 处）。
    ///
    /// 用 using 包起来，Dispose 一定执行，天生抗提前返回与异常：
    ///     using (QingUI.WithColor(QingTheme.AccentCyan))
    ///         Widgets.Label(rect, text);
    ///
    /// 是 readonly struct（不装箱、不分配），只记录本次真正改动过的那几项。
    /// </summary>
    public readonly struct QingUIScope : System.IDisposable
    {
        private readonly Color _prevColor;
        private readonly GameFont _prevFont;
        private readonly TextAnchor _prevAnchor;
        private readonly bool _hasColor;
        private readonly bool _hasFont;
        private readonly bool _hasAnchor;

        private QingUIScope(Color? color, GameFont? font, TextAnchor? anchor)
        {
            // 先把旧值抓下来，再立刻套用新值；Dispose 时原样还原
            _prevColor = GUI.color;
            _prevFont = Text.Font;
            _prevAnchor = Text.Anchor;
            _hasColor = color.HasValue;
            _hasFont = font.HasValue;
            _hasAnchor = anchor.HasValue;

            if (_hasColor) GUI.color = color!.Value;
            if (_hasFont) Text.Font = font!.Value;
            if (_hasAnchor) Text.Anchor = anchor!.Value;
        }

        internal static QingUIScope Create(Color? color, GameFont? font, TextAnchor? anchor)
            => new(color, font, anchor);

        public void Dispose()
        {
            if (_hasColor) GUI.color = _prevColor;
            if (_hasFont) Text.Font = _prevFont;
            if (_hasAnchor) Text.Anchor = _prevAnchor;
        }
    }

    /// <summary>
    /// 【自绘控件语言 · L0/L1】
    ///
    /// 只使用 Verse.Widgets / UnityEngine.GUI 的原生绘制原语，
    /// 不修改任何原版类方法 —— 因此本文件不需要 Harmony 补丁，
    /// 也不存在"改动波及原版其它窗口"的风险。
    ///
    /// 所有方法都遵守两条硬规则：
    ///   1. 不留下未还原的 GUI 状态（一律走 QingUIScope）；
    ///   2. 不做每帧堆分配（不用 List/LINQ/字符串拼接）。
    /// </summary>
    internal static class QingUI
    {
        // ═══════════════════════════════════════════════════════════
        // 状态作用域工厂
        // ═══════════════════════════════════════════════════════════

        public static QingUIScope WithColor(Color color)
            => QingUIScope.Create(color, null, null);

        public static QingUIScope WithFont(GameFont font)
            => QingUIScope.Create(null, font, null);

        public static QingUIScope WithAnchor(TextAnchor anchor)
            => QingUIScope.Create(null, null, anchor);

        public static QingUIScope With(Color color, GameFont font)
            => QingUIScope.Create(color, font, null);

        public static QingUIScope With(Color color, GameFont font, TextAnchor anchor)
            => QingUIScope.Create(color, font, anchor);

        // ═══════════════════════════════════════════════════════════
        // 颜色工具
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 只改 alpha，保留 rgb。
        /// 注意不能用 Unity 的 color * f —— 那会连 rgb 一起乘，颜色会走样。
        /// </summary>
        public static Color Alpha(Color color, float alpha)
            => new(color.r, color.g, color.b, alpha);

        // ═══════════════════════════════════════════════════════════
        // 面板
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 科技感面板：九宫格贴图打底（深底 + 45° 切角 + 内侧受光高光），
        /// 贴图缺失时回退为「深底 + 1px 描边 + 四角 L 形角标」。
        /// 用来替换过去的 Widgets.DrawMenuSection（原版那张灰纸）。
        /// </summary>
        /// <param name="rect">面板区域</param>
        /// <param name="corners">仅回退路径生效：是否绘制四角角标（小面板建议关掉，省 8 次 DrawTexture）</param>
        /// <param name="active">是否使用激活态（贴图路径下叠一层极淡青色提亮）</param>
        public static void Panel(Rect rect, bool corners = true, bool active = false)
        {
            if (rect.width <= 0f || rect.height <= 0f) return;

            Texture2D tech = QingUITextures.PanelTech;
            if (tech != null)
            {
                // 贴图自带描边与切角，就不再另画直角描边和角标，否则线条会打架
                QingUITextures.DrawNineSlice(rect, tech, QingUITextures.PanelTechBorder);

                if (active && rect.width > 2f && rect.height > 2f)
                {
                    Widgets.DrawBoxSolid(rect, Alpha(QingTheme.AccentCyan, 0.05f));
                }
                return;
            }

            Panel(rect, QingTheme.PanelBg, active ? QingTheme.BorderActive : QingTheme.BorderDim, corners);
        }

        /// <summary>
        /// 科技感面板（自定义底色与描边）。走纯色路径，不使用九宫格贴图——
        /// 因为贴图里的底色与描边是烘焙好的，换色只能靠代码画。
        /// </summary>
        public static void Panel(Rect rect, Color bg, Color border, bool corners = true)
        {
            if (rect.width <= 0f || rect.height <= 0f) return;

            // 1. 底色
            Widgets.DrawBoxSolid(rect, bg);

            // 2. 1px 描边（Widgets.DrawBox 在 lineTexture 为 null 时用 BaseContent.WhiteTex，纯色）
            using (WithColor(border))
                Widgets.DrawBox(rect, 1);

            // 3. 顶部内高光线：只画在描边内侧 1px，模拟受光边
            if (rect.width > 4f && rect.height > 4f)
            {
                Widgets.DrawBoxSolid(
                    new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, 1f),
                    QingTheme.PanelTopHighlight);
            }

            // 4. 四角 L 形角标
            if (corners && rect.width > QingTheme.CornerLen * 2f + 4f && rect.height > QingTheme.CornerLen * 2f + 4f)
            {
                DrawCorners(rect, Alpha(QingTheme.AccentCyan, 0.55f), QingTheme.CornerLen);
            }
        }

        /// <summary>
        /// 面板 + 内容内缩一步到位，避免每处都写 ContractedBy。
        /// </summary>
        public static void Card(Rect rect, out Rect inner, bool corners = true, bool active = false)
        {
            Panel(rect, corners, active);
            inner = rect.ContractedBy(QingTheme.PanelPadX, QingTheme.PanelPadY);
        }

        /// <summary>
        /// 计算面板包住 n 行内容所需的总高度（与 Panel/Card 的内边距保持一致）。
        /// 有了它，滚动区域高度就不必再写 5000f 这种魔法值。
        /// </summary>
        public static float CardHeight(int rowCount, float rowH, float gap = QingTheme.GapS)
        {
            if (rowCount <= 0) return QingTheme.PanelPadY * 2f;
            return QingTheme.PanelPadY * 2f + rowCount * rowH + (rowCount - 1) * gap;
        }

        /// <summary>
        /// 四角 L 形角标：4 个角 × 2 条 = 8 次 DrawTexture。
        /// 直接用 GUI.DrawTexture 是为了只设一次 GUI.color。
        /// </summary>
        private static void DrawCorners(Rect r, Color color, float len)
        {
            Color prev = GUI.color;
            GUI.color = color;

            float w = r.width;
            float h = r.height;

            // 左上
            GUI.DrawTexture(new Rect(r.x + 1f, r.y + 1f, len, 1f), BaseContent.WhiteTex);
            GUI.DrawTexture(new Rect(r.x + 1f, r.y + 1f, 1f, len), BaseContent.WhiteTex);
            // 右上
            GUI.DrawTexture(new Rect(r.xMax - 1f - len, r.y + 1f, len, 1f), BaseContent.WhiteTex);
            GUI.DrawTexture(new Rect(r.xMax - 2f, r.y + 1f, 1f, len), BaseContent.WhiteTex);
            // 左下
            GUI.DrawTexture(new Rect(r.x + 1f, r.yMax - 2f, len, 1f), BaseContent.WhiteTex);
            GUI.DrawTexture(new Rect(r.x + 1f, r.yMax - 1f - len, 1f, len), BaseContent.WhiteTex);
            // 右下
            GUI.DrawTexture(new Rect(r.xMax - 1f - len, r.yMax - 2f, len, 1f), BaseContent.WhiteTex);
            GUI.DrawTexture(new Rect(r.xMax - 2f, r.yMax - 1f - len, 1f, len), BaseContent.WhiteTex);

            GUI.color = prev;
        }

        // ═══════════════════════════════════════════════════════════
        // 标题
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 区块标题：左侧 3px 竖色条 + 标题文字 + 底部三段渐隐横线。
        /// 替换过去的 DrawSectionHeader（Medium 字 + 整条实线）。
        /// 占用高度 = QingTheme.TitleH。
        /// </summary>
        public static void SectionHeader(Rect rect, string label)
        {
            if (label == null) label = string.Empty;

            float barH = rect.height - 6f;
            if (barH > 0f)
            {
                Widgets.DrawBoxSolid(
                    new Rect(rect.x, rect.y + 3f, QingTheme.AccentBarW, barH),
                    QingTheme.AccentCyan);
            }

            Rect textRect = new(
                rect.x + QingTheme.AccentBarW + QingTheme.GapM,
                rect.y,
                Mathf.Max(0f, rect.width - QingTheme.AccentBarW - QingTheme.GapM),
                rect.height - 3f);

            using (WithColor(QingTheme.AccentCyan))
            using (WithFont(GameFont.Medium))
            using (WithAnchor(TextAnchor.MiddleLeft))
            {
                Widgets.Label(textRect, label);
            }

            // 标题下方渐隐线：三段不同 alpha，绕开 shader 也能做出"光刃"感
            FadeLine(rect.x, rect.yMax - 3f, rect.width, Alpha(QingTheme.AccentCyan, 0.5f));
        }

        /// <summary>
        /// 无竖条的纯文字小节标题（用于面板内部的小标题）。
        /// </summary>
        public static void SubHeader(Rect rect, string label)
        {
            using (WithColor(QingTheme.TextDim))
            using (WithFont(GameFont.Small))
            using (WithAnchor(TextAnchor.MiddleLeft))
            {
                Widgets.Label(rect, label);
            }
        }

        // ═══════════════════════════════════════════════════════════
        // 装饰线
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 三段渐隐横线（左实右虚）。
        /// 分段是刻意的：1.7 没有可直接用的渐变贴图，分段比拉一张纯色更接近"数据流"观感。
        /// </summary>
        public static void FadeLine(float x, float y, float width, Color color)
        {
            if (width <= 0f) return;

            float w1 = width * 0.5f;
            float w2 = width * 0.3f;
            float w3 = width - w1 - w2;

            Widgets.DrawBoxSolid(new Rect(x, y, w1, 1f), color);
            Widgets.DrawBoxSolid(new Rect(x + w1, y, w2, 1f), Alpha(color, color.a * 0.45f));
            if (w3 > 0f)
            {
                Widgets.DrawBoxSolid(new Rect(x + w1 + w2, y, w3, 1f), Alpha(color, color.a * 0.18f));
            }
        }

        /// <summary>普通分隔线（整条低对比）</summary>
        public static void Divider(float x, float y, float width)
            => Widgets.DrawBoxSolid(new Rect(x, y, width, 1f), Alpha(QingTheme.AccentCyan, 0.14f));

        // ═══════════════════════════════════════════════════════════
        // 行
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 行悬停背景：淡白底 + 左侧 2px 青条。
        /// 替换 Widgets.DrawHighlightIfMouseover（原版是整块纯白高亮，太跳）。
        /// </summary>
        /// <returns>鼠标是否在该行上</returns>
        public static bool RowHover(Rect rect, bool withBar = true)
        {
            if (!Mouse.IsOver(rect)) return false;

            Widgets.DrawBoxSolid(rect, QingTheme.RowHoverBg);
            if (withBar && rect.height > 6f)
            {
                Widgets.DrawBoxSolid(
                    new Rect(rect.x, rect.y + 3f, 2f, rect.height - 6f),
                    QingTheme.AccentCyanDim);
            }
            return true;
        }

        /// <summary>
        /// 带面板底色的行（用于嵌在深面板里的次级行，悬停时更明显）。
        /// </summary>
        public static bool RowCard(Rect rect)
        {
            bool hover = Mouse.IsOver(rect);
            Widgets.DrawBoxSolid(rect, hover ? Alpha(QingTheme.AccentCyan, 0.1f) : QingTheme.CardBg);
            if (hover && rect.height > 6f)
            {
                Widgets.DrawBoxSolid(
                    new Rect(rect.x, rect.y + 3f, 2f, rect.height - 6f),
                    QingTheme.AccentCyan);
            }
            return hover;
        }

        // ═══════════════════════════════════════════════════════════
        // 文本
        // ═══════════════════════════════════════════════════════════

        /// <summary>按指定颜色/字号/对齐画一行文字，离开时自动还原 GUI 状态。</summary>
        public static void Label(Rect rect, string text, Color color, GameFont font = GameFont.Small,
            TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            using (With(color, font, anchor))
            {
                Widgets.Label(rect, text);
            }
        }

        /// <summary>弱化提示文字（Tiny 字号，用于区块脚注）</summary>
        public static void Note(Rect rect, string text)
        {
            using (With(QingTheme.TextMuted, GameFont.Tiny, TextAnchor.UpperLeft))
            {
                Widgets.Label(rect, text);
            }
        }

        /// <summary>
        /// 计算提示文字需要的高度（Tiny 字号）。
        /// 用于让滚动区域高度真实贴合内容，替代固定 40f。
        /// </summary>
        public static float NoteHeight(string text, float width)
        {
            if (text.NullOrEmpty() || width <= 0f) return 0f;
            float h;
            using (WithFont(GameFont.Tiny))
            {
                h = Text.CalcHeight(text, width);
            }
            return h <= 0f ? 0f : h + QingTheme.GapS;
        }
    }

    /// <summary>
    /// 【主题贴图层 · L6】
    ///
    /// 放九宫格面板底图这类「形状资源」。贴图全部惰性加载、失败即静默回退，
    /// 所以缺图不会让界面报错，只会退回到 QingUI.Panel 的纯色 + 描边方案。
    ///
    /// 资源位置：MoreTraits\Textures\UI\Panel\PanelTech.png
    ///   32×32、四角各切 8px 斜边、九宫格 border = 8。
    ///   自带内容：外沿 1px 暗边 / 内侧 1px 高光（顶左亮、底右暗）/ 深蓝黑底 / 顶部竖向渐变。
    /// </summary>
    /// <remarks>
    /// 本类的 <c>panelTech</c> 是**惰性加载**（首次访问 getter 时才走 ContentFinder，且只在 OnGUI 主线程），
    /// 不存在静态构造期间加载贴图的风险。这里标 <see cref="StaticConstructorOnStartup"/> 的唯一目的，
    /// 是消除原版 <c>Verse.StaticConstructorOnStartupUtility.ReportProbablyMissingAttributes</c> 的启发式误报：
    /// 该检测只看「静态字段的类型是否 Texture/Material/Shader/Graphic/GameObject」，
    /// 不看字段的实际加载时机，因此会点名本类和 QingMailTextures（全工程只有这两处漏标）。
    /// 标上之后原版会在所有 Def 加载完成后主线程 RunClassConstructor 跑一遍静态初始化——
    /// 本类静态字段初值全为 null / false，不产生任何贴图申请，安全。
    /// </remarks>
    [StaticConstructorOnStartup]
    internal static class QingUITextures
    {
        /// <summary>九宫格边框尺寸（贴图四角斜切的像素数，两者必须一致）</summary>
        public const float PanelTechBorder = 8f;

        private const string PanelTechPath = "UI/Panel/PanelTech";

        private static Texture2D panelTech;
        private static bool panelTechResolved;

        /// <summary>
        /// 科技感面板底图。第一次访问时尝试加载，之后走缓存。
        /// 加载失败返回 null（调用方需自行回退），且不会重复尝试、不会刷日志。
        /// </summary>
        public static Texture2D PanelTech
        {
            get
            {
                if (panelTechResolved) return panelTech;
                panelTechResolved = true;
                try
                {
                    // reportFailure: false —— 外部玩家可能删了贴图，不该每次进设置都报错
                    panelTech = ContentFinder<Texture2D>.Get(PanelTechPath, false);
                }
                catch (System.Exception ex)
                {
                    LogUtil.ErrorOnce(ex);
                    panelTech = null;
                }
                return panelTech;
            }
        }

        /// <summary>贴图是否可用（外部工具/玩家删图后会变 false）</summary>
        public static bool HasPanelTech => PanelTech != null;

        /// <summary>
        /// 九宫格拉伸：四角不缩放、四边单轴拉伸、中心双向拉伸。
        /// 这样切角在任意尺寸下面板都保持 45° 锐利，不会被拉成椭圆。
        ///
        /// 实现用 Verse.Widgets.DrawTexturePart —— 它内部会把 UV 的 y 轴翻成
        /// GUI 的「原点在左下」，所以这里可以按「图像空间、原点在左上」写 UV。
        /// </summary>
        /// <param name="rect">目标矩形</param>
        /// <param name="tex">源贴图</param>
        /// <param name="border">源贴图上的边框像素数（= UV 切分长度）</param>
        public static void DrawNineSlice(Rect rect, Texture2D tex, float border)
        {
            if (tex == null) return;
            if (rect.width <= 0f || rect.height <= 0f) return;

            float texW = tex.width;
            float texH = tex.height;
            if (texW <= 0f || texH <= 0f) return;

            border = Mathf.Min(border, Mathf.Min(texW, texH) * 0.5f);

            // 目标矩形比两边框之和还小：退化为整体拉伸，总比画歪强
            if (rect.width < border * 2f || rect.height < border * 2f)
            {
                GUI.DrawTexture(rect, tex);
                return;
            }

            // 源 UV 边界（图像空间：v=0 是顶部）
            float u0 = 0f;
            float u1 = border / texW;
            float u2 = 1f - u1;
            float u3 = 1f;
            float v0 = 0f;
            float v1 = border / texH;
            float v2 = 1f - v1;
            float v3 = 1f;

            // 目标边界
            float x0 = rect.x;
            float x1 = rect.x + border;
            float x2 = rect.xMax - border;
            float x3 = rect.xMax;
            float y0 = rect.y;
            float y1 = rect.y + border;
            float y2 = rect.yMax - border;
            float y3 = rect.yMax;

            // 九块：角 4 + 边 4 + 心 1
            Widgets.DrawTexturePart(new Rect(x0, y0, x1 - x0, y1 - y0), new Rect(u0, v0, u1 - u0, v1 - v0), tex);
            Widgets.DrawTexturePart(new Rect(x1, y0, x2 - x1, y1 - y0), new Rect(u1, v0, u2 - u1, v1 - v0), tex);
            Widgets.DrawTexturePart(new Rect(x2, y0, x3 - x2, y1 - y0), new Rect(u2, v0, u3 - u2, v1 - v0), tex);

            Widgets.DrawTexturePart(new Rect(x0, y1, x1 - x0, y2 - y1), new Rect(u0, v1, u1 - u0, v2 - v1), tex);
            Widgets.DrawTexturePart(new Rect(x1, y1, x2 - x1, y2 - y1), new Rect(u1, v1, u2 - u1, v2 - v1), tex);
            Widgets.DrawTexturePart(new Rect(x2, y1, x3 - x2, y2 - y1), new Rect(u2, v1, u3 - u2, v2 - v1), tex);

            Widgets.DrawTexturePart(new Rect(x0, y2, x1 - x0, y3 - y2), new Rect(u0, v2, u1 - u0, v3 - v2), tex);
            Widgets.DrawTexturePart(new Rect(x1, y2, x2 - x1, y3 - y2), new Rect(u1, v2, u2 - u1, v3 - v2), tex);
            Widgets.DrawTexturePart(new Rect(x2, y2, x3 - x2, y3 - y2), new Rect(u2, v2, u3 - u2, v3 - v2), tex);
        }
    }
}

