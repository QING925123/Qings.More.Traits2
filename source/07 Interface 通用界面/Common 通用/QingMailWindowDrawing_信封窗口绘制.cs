using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 【信封风窗口绘制 · 1.7 IWindowDrawing 实现】
    ///
    /// 1.7 把「窗口背景、关闭按钮、剪裁组、变灰遮罩」从 Window 内部抽成了可替换策略
    /// （Verse.IWindowDrawing）。把本类注入窗口构造函数即可整体接管外观：
    ///   public Dialog_XXX() : base(new QingMailWindowDrawing()) { }
    /// **不需要 Harmony 补丁**，也不会波及任何原版窗口。
    ///
    /// 绘制时序（Verse.Window.InnerWindowOnGUI）：
    ///   ① DoWindowBackground(rect)   ← 本类画深褐压边 + 米黄信封纸 + 折翼 + 烫金内框
    ///   ② optionalTitle（本项目不用）
    ///   ③ DoClostButtonSmall(rect)   ← 本类把它改成右上角火漆封印钮
    ///   ④ BeginGroup(rect.ContractedBy(Margin)) → DoWindowContents → EndGroup
    ///   ⑤ LateWindowOnGUI(rect)      ← 窗口自己的页脚装饰
    ///
    /// 注意 ① 的 rect 是**整个窗口**（windowRect.AtZero()），且位于 GUI.Window 内部的
    /// 剪裁组中 —— 画到 rect 外面会被裁掉。窗口外投影不需要我们操心：
    /// WindowStack.WindowStackOnGUI 会先按 drawShadow 调 Widgets.DrawShadowAround。
    ///
    /// 除窗口背景外，本类还对外提供四个 static 绘制助手（绶带 / 信纸 / 蜡封按钮 / 火漆印），
    /// 供窗口内容区复用 —— 这样「信封语言」只在一个文件里定义，窗口只需布局。
    /// </summary>
    public sealed class QingMailWindowDrawing : IWindowDrawing
    {
        /// <summary>
        /// GUI.Window 的样式。返回原版的空样式，让 Unity 不画任何默认窗体贴图，
        /// 背景完全由 DoWindowBackground 负责。
        /// </summary>
        public GUIStyle EmptyStyle => Widgets.EmptyStyle;

        // ═══════════════════════════════════════════════════════════
        // 窗口背景
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 窗口背景：深褐压边（外环）→ 米黄信封纸（内区）→ 折翼 + 烫金内框 + 四角压印。
        /// </summary>
        public void DoWindowBackground(Rect rect)
        {
            if (EventSystem.QingTraitCardDrawing.Ready && rect.width >= 400f && rect.height >= 360f)
            {
                EventSystem.QingTraitCardDrawing.Background(rect);
                return;
            }

            if (rect.width <= 8f || rect.height <= 8f)
            {
                return;
            }

            // 1. 最外一圈深褐压边：先压出边界，避免信封和游戏世界糊在一起
            Widgets.DrawBoxSolid(rect, QingMailTheme.EdgeDark);

            // 2. 信封纸本体（内缩 MailMargin，留出压边）
            Rect paper = rect.ContractedBy(QingMailTheme.MailMargin);
            if (paper.width <= 8f || paper.height <= 8f)
            {
                return;
            }

            Widgets.DrawBoxSolidWithOutline(paper, QingMailTheme.PaperBg, QingMailTheme.Ink, 1);

            // 2.5 纸纹：铺在描边内侧（ContractedBy(1) 是为了不盖掉那 1px 墨线）
            QingMailTextures.DrawPaperTexture(paper.ContractedBy(1f));

            // 3. 顶部受光 / 底部收暗：各一条三段渐隐线，制造纸张的厚度感
            QingUI.FadeLine(paper.x + 2f, paper.y + 1f, paper.width - 4f, QingMailTheme.PaperHi);
            QingUI.FadeLine(paper.x + 2f, paper.yMax - 2f, paper.width - 4f, QingMailTheme.PaperShade);

            // 4. 折翼（V 形折痕）—— 这一笔是「看起来像信封」的关键
            DrawFlap(paper);

            // 5. 烫金内框：离纸边 2px，1px 细线；粗框显廉价，1px 才有印刷味
            Widgets.DrawBoxSolidWithOutline(
                paper.ContractedBy(2f), Color.clear, QingUI.Alpha(QingMailTheme.GildingDim, 0.75f), 1);

            // 6. 四角压印
            DrawCorners(paper);

            // 7. 底部封边：一道 3px 酒红压条，暗示信封的舌口折边
            Widgets.DrawBoxSolid(
                new Rect(paper.x + 1f, paper.yMax - 4f, paper.width - 2f, 3f), QingMailTheme.Ribbon);
        }

        /// <summary>
        /// 信封折翼：左上、右上两道 45° 折痕向中心下方汇聚，形成经典的信封背面 V 形。
        /// 折痕用「淡墨线 × 0.75 透明度」—— 它是纸张压痕，不是印上去的线。
        /// </summary>
        private static void DrawFlap(Rect paper)
        {
            float cx = paper.center.x;
            float topY = paper.y + 2f;
            float depth = Mathf.Min(QingMailTheme.FlapDepth, paper.height * 0.45f);
            if (depth <= 4f)
            {
                return;
            }

            float tipY = topY + depth;
            Color crease = QingUI.Alpha(QingMailTheme.InkLine, 0.75f);

            DrawDiagonal(paper.x + 3f, topY, cx, tipY, crease);
            DrawDiagonal(paper.xMax - 3f, topY, cx, tipY, crease);

            // 交汇点向下的一小段竖折：让 V 形「收口」，否则两条斜线悬空
            float tail = depth * 0.35f;
            Widgets.DrawBoxSolid(
                new Rect(cx - 0.5f, tipY, 1f, tail), QingUI.Alpha(QingMailTheme.PaperShade, 0.9f));
        }

        /// <summary>
        /// 画任意斜线（1.7 没有 DrawLine，只能逐像素画矩形）。
        ///
        /// 这里刻意按 **2px 步长画 2×2 方块**，而不是逐像素画 1×1：
        /// 调用次数减半，且在信封这种 500px 级的窗口上肉眼无差（台阶感反而像丝网印刷）。
        /// </summary>
        private static void DrawDiagonal(float x0, float y0, float x1, float y1, Color color)
        {
            float dx = x1 - x0;
            int steps = Mathf.RoundToInt(Mathf.Abs(dx) * 0.5f);
            if (steps <= 0)
            {
                return;
            }

            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                float x = x0 + dx * t;
                float y = y0 + (y1 - y0) * t;
                Widgets.DrawBoxSolid(new Rect(x, y, 2f, 2f), color);
            }
        }

        /// <summary>四角 L 形压印（不用字符「♦」，字符位置随字号漂移，纯矩形在任何 DPI 下都稳）</summary>
        private static void DrawCorners(Rect paper)
        {
            float arm = QingMailTheme.CornerArm;
            float thick = QingMailTheme.CornerThickness;
            float inset = QingMailTheme.CornerInset;

            if (paper.width < arm * 2f + inset * 2f || paper.height < arm * 2f + inset * 2f)
            {
                return;
            }

            Rect inner = paper.ContractedBy(inset);
            Color color = QingUI.Alpha(QingMailTheme.InkLine, 0.85f);

            DrawL(inner.x, inner.y, arm, thick, color, true, true);                        // 左上
            DrawL(inner.xMax - arm, inner.y, arm, thick, color, false, true);              // 右上
            DrawL(inner.x, inner.yMax - thick, arm, thick, color, true, false);            // 左下
            DrawL(inner.xMax - arm, inner.yMax - thick, arm, thick, color, false, false);  // 右下
        }

        /// <summary>画一个 L 形角标（横臂 + 竖臂）</summary>
        private static void DrawL(float x, float y, float arm, float thick, Color color, bool left, bool top)
        {
            Widgets.DrawBoxSolid(new Rect(x, y, arm, thick), color);

            float vx = left ? x : x + arm - thick;
            float vy = top ? y : y + thick - arm;
            Widgets.DrawBoxSolid(new Rect(vx, Mathf.Min(vy, y), thick, arm), color);
        }

        // ═══════════════════════════════════════════════════════════
        // 内容区助手（供窗口调用）
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 顶部绶带横幅：酒红绸带 + 左右斜切燕尾 + 烫金标题。
        ///
        /// 燕尾做法：不用贴图，把两侧各 RibbonWing 像素宽的区域**逐列**画成竖条，
        /// 高度由外向内线性增大 —— 于是外端成 1px 尖、内端满高，形成斜切尖角。
        /// </summary>
        public static void DrawRibbonBanner(Rect area, string title)
        {
            if (area.width <= 4f || area.height <= 4f)
            {
                return;
            }

            float wing = Mathf.Min(QingMailTheme.RibbonWing, area.width * 0.25f);
            Rect body = new(area.x + wing, area.y, area.width - wing * 2f, area.height);
            if (body.width <= 0f)
            {
                body = new Rect(area.x, area.y, area.width, area.height);
            }

            // 1. 带体
            Widgets.DrawBoxSolid(body, QingMailTheme.Ribbon);

            // 2. 顶亮底暗：绸带的圆柱感
            Widgets.DrawBoxSolid(new Rect(body.x, body.y, body.width, 2f), QingMailTheme.RibbonHi);
            Widgets.DrawBoxSolid(new Rect(body.x, body.yMax - 2f, body.width, 2f), QingMailTheme.RibbonShade);

            // 3. 左右燕尾（外端窄、内端满高的斜切尖角）
            int steps = Mathf.RoundToInt(wing);
            for (int i = 0; i < steps; i++)
            {
                float h = area.height * (i + 1f) / steps;
                if (h <= 0f)
                {
                    break;
                }

                float y = area.y + (area.height - h) * 0.5f;
                Widgets.DrawBoxSolid(new Rect(area.x + i, y, 1f, h), QingMailTheme.Ribbon);
                Widgets.DrawBoxSolid(new Rect(area.xMax - 1f - i, y, 1f, h), QingMailTheme.Ribbon);
            }

            // 4. 下投影：让绶带「浮」在纸面上
            Widgets.DrawBoxSolid(
                new Rect(body.x, body.yMax, body.width, 1f), QingUI.Alpha(QingMailTheme.Ink, 0.35f));

            // 5. 烫金标题（组内裁剪，长标题不会溢到纸外）
            if (title.NullOrEmpty())
            {
                return;
            }

            Widgets.BeginGroup(body);
            QingUI.Label(
                new Rect(0f, 0f, body.width, body.height),
                title, QingMailTheme.GildingBright, GameFont.Medium, TextAnchor.MiddleCenter);
            Widgets.EndGroup();
        }

        /// <summary>
        /// 一张「信纸」：米黄纸底 + 墨线描边 + 顶部受光 + 手写横线 + 左侧页边竖线。
        /// 正文文字由调用方自己画（这样字号/颜色/剪裁都归窗口掌控）。
        /// </summary>
        /// <param name="rect">信纸矩形</param>
        /// <param name="withSeal">右下角是否盖一枚半透明火漆（装饰性「已付邮资」章）</param>
        public static void DrawLetterPaper(Rect rect, bool withSeal)
        {
            if (rect.width <= 8f || rect.height <= 8f)
            {
                return;
            }

            // 底色留空：信封背景已经是一整张铺了纸纹的纸，信纸只描边框 + 受光/收暗，
            // 让背景纹理在这块区域连续透出来，避免两层纹理相位错开叠出摩尔纹。
            Widgets.DrawBoxSolidWithOutline(rect, Color.clear, QingMailTheme.InkLine, 1);

            // 这里刻意不铺纸纹：信纸总是盖在信封背景之上，而背景已经铺过一层纸纹。
            // 两层纹理会因 UV 起点不同而相位错开，叠出摩尔纹；留白反而衬出「信纸更平」的层次。
            // 原先的手写横线与页边竖线也一并取消 —— 横竖格线太像笔记本，纸纹才是信封内页的质感。

            QingUI.FadeLine(rect.x + 2f, rect.y + 1f, rect.width - 4f, QingMailTheme.PaperHi);
            QingUI.FadeLine(rect.x + 2f, rect.yMax - 2f, rect.width - 4f, QingMailTheme.PaperShade);

            if (withSeal)
            {
                DrawSealStamp(new Rect(rect.xMax - 44f, rect.yMax - 44f, 34f, 34f), 0.8f);
            }
        }

        /// <summary>
        /// 火漆封印按钮：主按钮＝酒红带身 + 烫金字；次按钮＝纸色带身 + 墨字。
        /// 两级内框（外层亮、内层暗）是「蜡封 + 金线压边」的廉价近似。
        /// </summary>
        /// <returns>是否被点击</returns>
        public static bool DrawWaxButton(Rect rect, string label, bool primary)
        {
            if (rect.width <= 4f || rect.height <= 4f)
            {
                return false;
            }

            bool hover = Mouse.IsOver(rect);

            Color bg = primary
                ? (hover ? QingMailTheme.RibbonHi : QingMailTheme.Ribbon)
                : (hover ? QingMailTheme.PaperHi : QingMailTheme.PaperAlt);

            Widgets.DrawBoxSolidWithOutline(
                rect, bg, primary ? QingMailTheme.Gilding : QingMailTheme.InkSoft, 1);
            Widgets.DrawBoxSolidWithOutline(
                rect.ContractedBy(2f), Color.clear,
                primary ? QingUI.Alpha(QingMailTheme.GildingDim, 0.9f) : QingUI.Alpha(QingMailTheme.InkLine, 0.9f), 1);

            QingUI.Label(
                rect, label,
                primary ? QingMailTheme.GildingBright : QingMailTheme.Ink,
                GameFont.Small, TextAnchor.MiddleCenter);

            return Widgets.ButtonInvisible(rect);
        }

        /// <summary>
        /// 盖一枚火漆印。贴图不可用时回退成半透明方形蜡块（不报错、不刷日志）。
        /// </summary>
        /// <param name="rect">印章矩形（正方形）</param>
        /// <param name="alpha">整体透明度，装饰性印章取 0.5~0.6</param>
        public static void DrawSealStamp(Rect rect, float alpha)
        {
            if (rect.width <= 2f || rect.height <= 2f)
            {
                return;
            }

            Texture2D tex = QingMailTextures.Seal;
            if (tex == null)
            {
                Widgets.DrawBoxSolid(rect, QingUI.Alpha(QingMailTheme.Seal, alpha));
                return;
            }

            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTexture(rect, tex);
            GUI.color = old;
        }

        // ═══════════════════════════════════════════════════════════
        // 交互构件
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 右上角关闭按钮：底层是火漆封印，上层是原版 X 图标。
        ///
        /// 注意：原版 DefaultWindowDrawing 走 Widgets.CloseButtonFor(rect)，坐标写死在
        /// (rect.xMax-22, rect.y+4, 18, 18)。本类**无视传入 rect 的原版语义**，
        /// 把封印钮摆在压边环内（4px 内缩），正好落在信封纸右上角外侧，不压纸面内容。
        /// </summary>
        public bool DoClostButtonSmall(Rect rect)
        {
            Rect btn = new(rect.xMax - 26f, rect.y + 4f, 20f, 20f);

            Texture2D tex = QingMailTextures.Seal;
            if (tex != null)
            {
                GUI.DrawTexture(btn, tex);
            }
            else
            {
                Widgets.DrawBoxSolid(btn, QingMailTheme.Seal);
            }

            return Widgets.ButtonImage(btn, TexButton.CloseXSmall);
        }

        /// <summary>底部大关闭按钮（本项目 doCloseButton = false，保留实现以符合接口）</summary>
        public bool DoCloseButton(Rect rect, string text) => Widgets.ButtonText(rect, text);

        /// <summary>内容区剪裁组。1.7 由 Window 负责调用，我们只需转发。</summary>
        public void BeginGroup(Rect rect) => Widgets.BeginGroup(rect);

        /// <summary>关闭剪裁组</summary>
        public void EndGroup() => Widgets.EndGroup();

        /// <summary>窗口后方的变灰遮罩（grayOutIfOtherDialogOpen 时由原版调用）</summary>
        public void DoGrayOut(Rect rect)
        {
            Widgets.DrawRectFast(rect, new Color(0f, 0f, 0f, 0.6f));
        }
    }
}
