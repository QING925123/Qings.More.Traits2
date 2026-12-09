using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 【信封主题色板 · 传统奖励信封分支】
    ///
    /// 工程里已有两套色板，本类是第三套，三者并列、互不替代：
    ///   QingTheme      → 冷色科技蓝，设置面板 / 监视窗口等既有界面
    ///   QingBookTheme  → 暗皮革 + 暖褐纸 + 铜金，书籍 / 手册类窗口
    ///   QingMailTheme  → 象牙米黄纸 + 酒红绶带 + 烫金 + 火漆，奖励信封类窗口
    ///
    /// 间距令牌一律复用 QingTheme（GapXS/S/M/L/XL、SectionGap、PanelPadX/Y），
    /// 这里**不再重复定义一套** —— 避免重演「三套间距并存」的老问题。
    ///
    /// 全部为 const / readonly 静态字段，无运行时分配。
    /// </summary>
    internal static class QingMailTheme
    {
        // ═══════════════════════════════════════════════════════════
        // 几何令牌
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 信封外框宽度（像素）。窗口的 Margin 必须与它对齐，
        /// 否则内容区会和信封纸错位、露出压边缝隙。
        /// </summary>
        public const float MailMargin = 22f;

        /// <summary>顶部绶带横幅的高度</summary>
        public const float RibbonHeight = 34f;

        /// <summary>绶带左右两侧「斜切燕尾」的翼长（翼越短越像书签，越长越像奖带）</summary>
        public const float RibbonWing = 24f;

        /// <summary>火漆圆印章的贴图边长（正方形，内部画圆）</summary>
        public const float SealTexPx = 32f;

        /// <summary>信封折翼（V 形折痕）的垂直深度</summary>
        public const float FlapDepth = 52f;

        /// <summary>四角压印的臂长</summary>
        public const float CornerArm = 20f;

        /// <summary>四角压印的线宽</summary>
        public const float CornerThickness = 1f;

        /// <summary>四角压印相对信封纸边缘的缩进</summary>
        public const float CornerInset = 6f;

        /// <summary>信纸区手写横线的行距</summary>
        public const float PaperLineGap = 26f;

        // ═══════════════════════════════════════════════════════════
        // 外框：把窗口从游戏世界里「压」出来
        // ═══════════════════════════════════════════════════════════

        /// <summary>最外一圈深褐压边（老式硬纸板信封的背面）</summary>
        public static readonly Color EdgeDark = new(0.21f, 0.16f, 0.11f, 1f);

        // ═══════════════════════════════════════════════════════════
        // 纸面：米黄主轴
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 信纸主底色。米黄是主人点的方向 —— 传统信封的味道全在这一块纸上，
        /// 所以明度压得比真纸暗一档（0.86 而非 0.95），避免在暗场景里刺眼。
        /// </summary>
        public static readonly Color PaperBg = new(0.70f, 0.63f, 0.47f, 1f);

        /// <summary>次级纸面：未选中的候选卡、次按钮底色</summary>
        public static readonly Color PaperAlt = new(0.60f, 0.53f, 0.38f, 1f);

        /// <summary>高光纸面：选中卡、悬停态。比主纸亮 0.07，人眼才看得出「被点亮」</summary>
        public static readonly Color PaperHi = new(0.87f, 0.81f, 0.67f, 1f);

        /// <summary>纸面暗部：底部收边，制造纸张微微卷起的错觉</summary>
        public static readonly Color PaperShade = new(0.45f, 0.39f, 0.27f, 1f);

        // ═══════════════════════════════════════════════════════════
        // 墨色：正文与线条
        // ═══════════════════════════════════════════════════════════

        /// <summary>正文墨色（近黑棕，比纯黑温和）</summary>
        public static readonly Color Ink = new(0.02f, 0.015f, 0.01f, 1f);

        /// <summary>次级墨色：收件人行、未选中候选名</summary>
        public static readonly Color InkSoft = new(0.09f, 0.07f, 0.045f, 1f);

        /// <summary>淡墨线：纸张描边、折痕、手写横线</summary>
        public static readonly Color InkLine = new(0.38f, 0.32f, 0.21f, 1f);

        // ═══════════════════════════════════════════════════════════
        // 绶带：酒红绸带
        // ═══════════════════════════════════════════════════════════

        /// <summary>绶带本体</summary>
        public static readonly Color Ribbon = new(0.56f, 0.11f, 0.15f, 1f);

        /// <summary>绶带受光面：顶部 2px 高光 + 悬停态</summary>
        public static readonly Color RibbonHi = new(0.76f, 0.24f, 0.28f, 1f);

        /// <summary>绶带暗面：底部 2px 收边，让绸带「圆」起来</summary>
        public static readonly Color RibbonShade = new(0.35f, 0.05f, 0.08f, 1f);

        // ═══════════════════════════════════════════════════════════
        // 烫金：印刷金墨
        // ═══════════════════════════════════════════════════════════

        /// <summary>金墨中间调</summary>
        public static readonly Color Gilding = new(0.58f, 0.42f, 0.12f, 1f);

        /// <summary>金墨高光（绶带上的标题文字用它）</summary>
        public static readonly Color GildingBright = new(0.96f, 0.85f, 0.52f, 1f);

        /// <summary>暗金：内框描线、次要标记</summary>
        public static readonly Color GildingDim = new(0.41f, 0.29f, 0.09f, 1f);

        // ═══════════════════════════════════════════════════════════
        // 火漆：封蜡印章
        // ═══════════════════════════════════════════════════════════

        /// <summary>火漆主体（深酒红，比绶带更沉）</summary>
        public static readonly Color Seal = new(0.46f, 0.09f, 0.11f, 1f);

        /// <summary>火漆中心受光</summary>
        public static readonly Color SealHi = new(0.75f, 0.25f, 0.27f, 1f);

        /// <summary>火漆外沿压暗（圆形的立体感全靠这圈 1.6px）</summary>
        public static readonly Color SealDark = new(0.26f, 0.03f, 0.05f, 1f);

        // ═══════════════════════════════════════════════════════════
        // 彩印副色：点缀用，一两笔就够，多了变成花纸
        // ═══════════════════════════════════════════════════════════

        /// <summary>墨绿（传统印刷三原色之一）</summary>
        public static readonly Color PrintGreen = new(0.07f, 0.22f, 0.16f, 1f);

        /// <summary>藏蓝（用于副标题的装饰短条）</summary>
        public static readonly Color PrintBlue = new(0.07f, 0.13f, 0.29f, 1f);
        // ── 深色卡底（候选行 / 抬头条）──────────────────────────────
        // 理由：特性名带各自颜色标签（白、灰、紫、绿都有），米黄纸底压不住浅色字。
        // 换成深牛皮色后，任何色标签都能读出对比，且仍与信封同色系。

        /// <summary>候选行底：深牛皮（常色）</summary>
        public static readonly Color RowBg = new(0.24f, 0.19f, 0.13f, 0.96f);
        /// <summary>候选行底：悬停提亮一档</summary>
        public static readonly Color RowBgHover = new(0.30f, 0.24f, 0.16f, 0.97f);
        /// <summary>候选行底：选中（最亮一档，配酒红描边）</summary>
        public static readonly Color RowBgSel = new(0.36f, 0.27f, 0.15f, 0.98f);
        /// <summary>候选行文字：浅米白（无色标签的特性名靠它才看得见）</summary>
        public static readonly Color RowText = new(0.94f, 0.91f, 0.84f, 1f);
        /// <summary>抬头条底：深褐压印，与信纸材质明确分离</summary>
        public static readonly Color HeraldBand = new(0.20f, 0.15f, 0.10f, 0.93f);
    }

    /// <summary>
    /// 【信封形状资源层】
    ///
    /// 本工程没有信封/火漆的美术素材（Textures/UI 下只有 PanelTech.png 一张面板图），
    /// 而 `Widgets.DrawBoxSolid` 只能画矩形、画不出圆 —— 所以火漆印章必须
    /// **在运行时自己生成一张圆形纹理**，生成一次、静态缓存、永不销毁。
    ///
    /// 与 QingUITextures 同一套容错策略：失败静默返回 null，
    /// 调用方回退成方形蜡块，界面不报错、日志不刷屏。
    /// </summary>
    /// <remarks>
    /// 同理 QingUITextures：<c>seal</c> / <c>paperTex</c> 均为惰性生成（首次访问才 new Texture2D），
    /// 标 <see cref="StaticConstructorOnStartup"/> 只为消除原版启发式误报。
    /// 副作用可控：原版在 Def 加载完成后主线程 RunClassConstructor，本类静态字段初值全为 null / false，
    /// 不会提前触发任何纹理生成。
    /// </remarks>
    [StaticConstructorOnStartup]
    internal static class QingMailTextures
    {
        private static Texture2D seal;
        private static bool sealResolved;

        /// <summary>
        /// 火漆圆形印章（32×32，圆心带径向受光、外沿压暗、1px 抗锯齿边）。
        /// 第一次访问时生成，之后走缓存；生成失败返回 null 且不重复尝试。
        /// </summary>
        public static Texture2D Seal
        {
            get
            {
                if (sealResolved)
                {
                    return seal;
                }

                sealResolved = true;
                try
                {
                    seal = BuildCircle((int)QingMailTheme.SealTexPx);
                }
                catch (System.Exception ex)
                {
                    LogUtil.ErrorOnce(ex);
                    // 图形栈异常（极端情况下 Vulkan 后端拒绝新建纹理）不该阻断界面
                    seal = null;
                }

                return seal;
            }
        }

        /// <summary>火漆贴图是否可用（不可用时调用方回退方章）</summary>
        public static bool HasSeal => Seal != null;

        // ── 纸面纹理 ────────────────────────────────────────────────
        // 128 是折中值：32 太小（平铺后能明显看出同一组花纹重复），
        // 512 则生成耗时与显存都不划算。配合「一格 128 逻辑像素」刚刚好。
        private const int PaperTexSize = 128;

        /// <summary>纸纹每多少个逻辑像素重复一次（与窗口大小无关，保证密度恒定）</summary>
        public const float PaperTileSpan = 128f;

        private static Texture2D paperTex;
        private static bool paperResolved;

        /// <summary>
        /// 纸面纹理（128×128，可无缝平铺）。
        /// 内容是「三层周期性值噪声 + 每两行一组的细微纤维」，只调明暗不改色相。
        /// 第一次访问时生成，之后走缓存；生成失败返回 null 且不重复尝试。
        /// </summary>
        public static Texture2D PaperTexture
        {
            get
            {
                if (paperResolved)
                {
                    return paperTex;
                }

                paperResolved = true;
                try
                {
                    paperTex = BuildPaperTexture();
                }
                catch (System.Exception ex)
                {
                    LogUtil.ErrorOnce(ex);
                    // 图形栈异常（Vulkan 后端拒绝新建纹理）不该阻断界面
                    paperTex = null;
                }

                return paperTex;
            }
        }

        /// <summary>纸纹是否可用</summary>
        public static bool HasPaperTexture => PaperTexture != null;

        /// <summary>
        /// 把纸纹平铺到矩形上。
        /// 靠 TextureWrapMode.Repeat 让 GPU 在 UV 超出 0~1 时自己重复采样，
        /// 所以只需传「这块矩形有多少格」的 UV 范围，不必手工循环拼图。
        /// 纹理不可用时静默跳过（纸色底仍由调用方铺过）。
        /// </summary>
        public static void DrawPaperTexture(Rect rect)
        {
            Texture2D tex = PaperTexture;
            if (tex == null || rect.width <= 1f || rect.height <= 1f)
            {
                return;
            }

            GUI.DrawTextureWithTexCoords(
                rect, tex, new Rect(0f, 0f, rect.width / PaperTileSpan, rect.height / PaperTileSpan), true);
        }

        /// <summary>
        /// 生成纸纹：以 PaperBg 为基色，逐像素乘一个「明暗系数」。
        /// 系数均值约等于 1，所以整体亮度与色板一致，只是多了不均匀的纹理。
        /// </summary>
        private static Texture2D BuildPaperTexture()
        {
            const int S = PaperTexSize;
            var tex = new Texture2D(S, S);
            // 必须 Repeat：平铺靠采样重复，Clamp 会在接缝处拖出一道拉丝
            tex.wrapMode = TextureWrapMode.Repeat;

            Color bg = QingMailTheme.PaperBg;
            var px = new Color[S * S];
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    // 三层噪声：低频决定大块云斑，中频给纸浆的不均匀，高频补细节
                    float cloud = ValueNoise(x, y, 4) * 0.55f
                                + ValueNoise(x, y, 8) * 0.28f
                                + ValueNoise(x, y, 16) * 0.17f;

                    // 纤维：每两行一组的细微亮暗，靠整数散列造「不规则」而不是规则条纹
                    float fiber = Hash01(x, y >> 1, 23) - 0.5f;

                    // 云斑 ±11%，纤维最多 ±2.6%，相加不会过曝或发灰
                    float k = 1f + (cloud - 0.5f) * 0.22f + fiber * 0.052f;
                    if (k < 0.84f)
                    {
                        k = 0.84f;
                    }
                    else if (k > 1.12f)
                    {
                        k = 1.12f;
                    }

                    px[y * S + x] = new Color(bg.r * k, bg.g * k, bg.b * k, 1f);
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        /// <summary>
        /// 周期性双线性值噪声，返回 [0,1)。
        /// cells 必须整除 PaperTexSize（4/8/16 都可以），否则平铺接缝会露馅。
        /// </summary>
        private static float ValueNoise(int x, int y, int cells)
        {
            float fx = x * (float)cells / PaperTexSize;
            float fy = y * (float)cells / PaperTexSize;
            int ix = (int)fx;
            int iy = (int)fy;
            float tx = fx - ix;
            float ty = fy - iy;

            // 平滑插值（3t²-2t³），否则格点处会出现菱形硬边
            tx = tx * tx * (3f - 2f * tx);
            ty = ty * ty * (3f - 2f * ty);

            int x0 = ix % cells;
            int x1 = (ix + 1) % cells;
            int y0 = iy % cells;
            int y1 = (iy + 1) % cells;

            float a = Hash01(x0, y0, cells);
            float b = Hash01(x1, y0, cells);
            float c = Hash01(x0, y1, cells);
            float d = Hash01(x1, y1, cells);

            float top = a + (b - a) * tx;
            float bottom = c + (d - c) * tx;
            return top + (bottom - top) * ty;
        }

        /// <summary>整数散列 → [0,1)，同参数恒定（不碰 UnityEngine.Random，避免污染全局随机序列）</summary>
        private static float Hash01(int x, int y, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + seed * 1442695041;
                h = (h ^ (h >> 13)) * 1274126177;
                h ^= h >> 16;
                return (h & 0x7FFFFFFF) / 2147483647f;
            }
        }

        /// <summary>
        /// 画一个正方形、内切圆形的贴图。
        ///
        /// 像素取值规则（圆心到像素中心的距离 dist）：
        ///   dist &gt; r - 1.6  → 外沿压暗色（SealDark），形成一圈硬边
        ///   dist ≤ r - 1.6  → 由 SealHi 向 Seal 线性过渡（中心亮的「蜡泪」感）
        ///   边缘 alpha     → 用 dist 对 r 做 1px 线性收敛，避免锯齿
        ///
        /// 不使用 Mathf.Lerp / Color.Lerp，是为了把依赖压到最低（只用四则与 Sqrt）。
        /// </summary>
        private static Texture2D BuildCircle(int size)
        {
            if (size < 4)
            {
                return null;
            }

            var tex = new Texture2D(size, size);
            var px = new Color[size * size];

            float c = (size - 1) * 0.5f;
            float r = c - 0.5f;
            float inner = Mathf.Max(r - 1.6f, 0.001f);

            Color hi = QingMailTheme.SealHi;
            Color body = QingMailTheme.Seal;
            Color edge = QingMailTheme.SealDark;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - c;
                    float dy = y - c;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);

                    // 1px 收敛的柔和边（dist 从 r-0.5 到 r+0.5 之间 alpha 由 1 降到 0）
                    float alpha = r + 0.5f - dist;
                    if (alpha < 0f) alpha = 0f;
                    if (alpha > 1f) alpha = 1f;

                    Color col;
                    if (dist > inner)
                    {
                        col = edge;
                    }
                    else
                    {
                        // t: 0 = 圆心（亮），1 = 内圈边缘（暗）
                        float t = dist / inner;
                        if (t < 0f) t = 0f;
                        if (t > 1f) t = 1f;
                        col.r = hi.r + (body.r - hi.r) * t;
                        col.g = hi.g + (body.g - hi.g) * t;
                        col.b = hi.b + (body.b - hi.b) * t;
                    }

                    col.a = alpha;
                    px[y * size + x] = col;
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }
    }
}
