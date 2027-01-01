using UnityEngine;

namespace QING_Traits
{
    /// <summary>
    /// 【书卷主题色板 · L0 令牌层（暖色分支）】
    ///
    /// 工程里原本只有一套 QingTheme（冷色科技蓝），词条手册窗口没接入它，
    /// 于是在文件里自己硬编码了一套「铜金 + 冷蓝灰」的混配色 —— 其中
    /// DrawTitleAccent 里还有一段孤立的紫色 (0.7,0.5,0.9)，全工程仅此一处。
    ///
    /// 本文件是 QingTheme 的**暖色兄弟**，不是替代品：
    ///   QingTheme      → 冷色科技蓝，用于设置面板、监视窗口等既有界面
    ///   QingBookTheme  → 暗皮革 + 暖褐纸 + 铜金，只用于「书籍/手册」类界面
    ///
    /// 间距一律复用 QingTheme 的令牌（GapS/GapM/GapL、SectionGap、PanelPadX/Y 等），
    /// 这里**不再重复定义一套**——避免重演「三套并存」的老问题。
    ///
    /// 全部为 readonly 静态字段 / const，无运行时分配。
    /// </summary>
    internal static class QingBookTheme
    {
        // ═══════════════════════════════════════════════════════════
        // 几何令牌
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 皮革外环宽度（像素）。窗口的 Margin 必须与它对齐，
        /// 否则纸面区会和皮革环错位，露出缝。
        /// </summary>
        public const float BookMargin = 26f;
        internal static bool Night;
        public static Color Amber => new(1f, .73f, .06f);

        /// <summary>四角 L 形角标的臂长。原 QingTheme.CornerLen = 10 在这个尺寸的窗口上太碎</summary>
        public const float CornerArm = 22f;

        /// <summary>L 形角标的线宽</summary>
        public const float CornerThickness = 1f;

        /// <summary>角标相对纸面区内侧的缩进</summary>
        public const float CornerInset = 4f;

        /// <summary>书脊铆钉边长</summary>
        public const float SpineStudSize = 6f;

        /// <summary>书脊铆钉数量</summary>
        public const int SpineStudCount = 4;

        // ═══════════════════════════════════════════════════════════
        // 皮革外壳
        // ═══════════════════════════════════════════════════════════

        /// <summary>最外圈：近黑皮革，负责把窗口和游戏世界「压」开</summary>
        public static readonly Color LeatherDark = new(0.10f, 0.075f, 0.055f, 1f);

        /// <summary>皮革本体</summary>
        public static readonly Color Leather = new(0.20f, 0.15f, 0.11f, 1f);

        /// <summary>皮革受光面：仅用于顶部 1px 高光的亮端</summary>
        public static readonly Color LeatherLit = new(0.34f, 0.26f, 0.19f, 1f);

        /// <summary>皮革暗面：底部收边，制造圆润的错觉</summary>
        public static readonly Color LeatherShade = new(0.13f, 0.098f, 0.072f, 1f);

        // ═══════════════════════════════════════════════════════════
        // 纸面（内容底）
        // ═══════════════════════════════════════════════════════════

        /// <summary>纸面主底色。比旧 PanelBg(0.06,0.06,0.08) 暖得多，且抬亮了 0.1 —— 暗部靠明度差分区</summary>
        public static Color PaperBg => Night ? new(0.155f, 0.125f, 0.095f, 1f) : new(.965f,.925f,.86f);

        /// <summary>
        /// 侧栏底色。比纸面高 0.045 明度 ——
        /// 人眼在暗部需要约 0.04 以上的差值才看得出「这是另一个区」，旧代码 0.06/0.07/0.09 全部糊成一片。
        /// </summary>
        public static Color PaperBgAlt => Night ? new(0.20f, 0.165f, 0.125f, 1f) : new(.98f,.95f,.89f,.45f);

        /// <summary>更暗一档的嵌入区（用于行内卡片、搜索框底）</summary>
        public static Color PaperBgDeep => Night ? new(0.115f, 0.09f, 0.068f, 1f) : new(.85f,.80f,.71f,.55f);

        // ═══════════════════════════════════════════════════════════
        // 描边与烫金
        // ═══════════════════════════════════════════════════════════

        /// <summary>纸面压边：纸和皮革之间那道近黑的缝，让纸看起来是「嵌进」封面的</summary>
        public static readonly Color InkEdge = new(0.07f, 0.055f, 0.04f, 0.9f);

        /// <summary>烫金：唯一的强调色，承担「当前项 / 边框 / 标题装饰」全部职责</summary>
        public static Color Gilding => Night ? new(0.62f, 0.47f, 0.25f, 1f) : new(.58f,.32f,.025f);

        /// <summary>烫金（弱）：角标、次级分隔线</summary>
        public static Color GildingDim => Night ? new(0.62f, 0.47f, 0.25f, 0.55f) : new(.25f,.23f,.2f,.45f);

        /// <summary>烫金受光：顶部高光的亮端</summary>
        public static readonly Color GildingBright = new(0.90f, 0.76f, 0.50f, 0.38f);

        // ═══════════════════════════════════════════════════════════
        // 文字
        // ═══════════════════════════════════════════════════════════

        /// <summary>正文：暖白。纯白对深底是 13:1 的过曝对比，看三页就累</summary>
        public static Color TextBody => Night ? new(0.93f, 0.90f, 0.82f, 1f) : new(.14f,.16f,.19f);

        /// <summary>标题：暖金</summary>
        public static Color TextHeading => Night ? new(0.88f, 0.74f, 0.44f, 1f) : new(.09f,.11f,.15f);

        /// <summary>次级文字（章节名、列头）</summary>
        public static Color TextDim => Night ? new(0.70f, 0.66f, 0.58f, 1f) : new(.24f,.26f,.29f);

        /// <summary>弱化文字（页脚统计、占位文案）</summary>
        public static Color TextMuted => Night ? new(0.66f, 0.61f, 0.52f, 1f) : new(.29f,.30f,.33f);

        /// <summary>悬停时的文字提亮色</summary>
        public static Color TextHover => Night ? new(1f, 0.94f, 0.80f, 1f) : new(.06f,.07f,.08f);

        // ═══════════════════════════════════════════════════════════
        // 行与功能区
        // ═══════════════════════════════════════════════════════════

        /// <summary>当前项底色（烫金 22% α）</summary>
        public static Color RowActiveBg => Night ? new(0.62f, 0.47f, 0.25f, 0.22f) : new(1f,.77f,.14f,.48f);

        /// <summary>标题带 / 底部导航带底色：比纸面深一档，形成「书头书脚」</summary>
        public static readonly Color RibBg = new(0.13f, 0.105f, 0.08f, 1f);

        /// <summary>分区内的细线（比旧 SeparatorColor (0.3,0.25,0.2,0.4) 更细更淡）</summary>
        public static readonly Color SeparatorIn = new(0.42f, 0.33f, 0.20f, 0.40f);

        /// <summary>斑马纹（极淡，靠它交替提示行边界，而不是靠框线）</summary>
        public static Color RowStripe => Night ? new(1f, 0.96f, 0.88f, 0.035f) : new(.22f,.21f,.19f,.06f);

        /// <summary>
        /// 悬停底色。比 RowStripe 再亮一档 ——
        /// 旧实现用的 (0.25,0.2,0.15,0.5) α 高达 0.5，压在暗底上会糊成一块不透明色块，
        /// 看起来像「选中」而不是「悬停」。
        /// </summary>
        public static Color RowHoverBg => Night ? new(1f, 0.94f, 0.82f, 0.06f) : new(1f,.82f,.30f,.33f);
    }
}
