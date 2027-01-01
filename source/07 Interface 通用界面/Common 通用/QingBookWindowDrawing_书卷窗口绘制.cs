using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 【书卷风窗口绘制 · 1.7 专属能力】
    ///
    /// RimWorld 1.7 新增了 Verse.IWindowDrawing 接口，把「窗口背景、关闭按钮、
    /// 剪裁组、变灰遮罩」这四件事从 Window 内部抽成了可替换策略。
    /// 把它注入 Window 构造即可整体接管外观，**不需要 Harmony 补丁**，
    /// 也不会波及任何原版窗口。
    ///
    /// 1.7 的绘制时序（Verse.Window.InnerWindowOnGUI）：
    ///   ① DoWindowBackground(rect)      ← 本类画皮革封面 + 纸面
    ///   ② optionalTitle（本项目不用）
    ///   ③ DoClostButtonSmall(rect)      ← 本类自行决定按钮坐标
    ///   ④ BeginGroup(rect.ContractedBy(Margin)) → DoWindowContents → EndGroup
    ///   ⑤ LateWindowOnGUI(rect3)        ← 窗口自己的页脚装饰
    ///
    /// 注意 ① 的 rect 是**整个窗口**（windowRect.AtZero()），且位于 GUI.Window
    /// 内部的剪裁组中 —— 画到 rect 外面会被裁掉。窗口外投影不需要我们操心：
    /// WindowStack.WindowStackOnGUI 会先按 drawShadow 调 Widgets.DrawShadowAround。
    /// </summary>
    public sealed class QingBookWindowDrawing : IWindowDrawing
    {
        /// <summary>
        /// GUI.Window 的样式。返回原版的空样式，让 Unity 不画任何默认窗体贴图，
        /// 背景完全由 DoWindowBackground 负责。
        /// （Widgets.EmptyStyle 在 1.7 里是 public static 字段，可直接取用。）
        /// </summary>
        public GUIStyle EmptyStyle => Widgets.EmptyStyle;

        // During a turn the window must not paint the fully open spread underneath.
        internal System.Func<Rect, bool> DrawBinding;
        private bool turning;

        /// <summary>
        /// 窗口背景：皮革封面（外环 26px）+ 纸面（内区）+ 烫金描边 + 四角角标 + 书脊铆钉。
        /// </summary>
        public void DoWindowBackground(Rect rect)
        {
            if (rect.width <= 4f || rect.height <= 4f)
            {
                return;
            }

            turning = DrawBinding?.Invoke(rect) == true;
            if (turning) return;
            if (BookArt.Spread != null)
            {
                var saved = GUI.color;
                GUI.color = QingBookTheme.Night ? new Color(.22f,.22f,.24f) : Color.white;
                GUI.DrawTexture(rect, BookArt.Spread);
                GUI.color = saved;
                if (rect.width < 892f)
                    Widgets.DrawBoxSolid(rect.ContractedBy(28f), QingBookTheme.PaperBg);
                return;
            }
            DrawLeatherCover(rect);
            DrawPaper(rect);
        }

        // ═══════════════════════════════════════════════════════════
        // 皮革封面
        // ═══════════════════════════════════════════════════════════

        private static void DrawLeatherCover(Rect rect)
        {
            // 1. 最外一圈近黑皮革：先压出边界，避免封面和游戏世界糊在一起
            Widgets.DrawBoxSolid(rect, QingBookTheme.LeatherDark);

            // 2. 皮革本体（内缩 1px，留出深色包边）
            Rect leather = rect.ContractedBy(1f);
            Widgets.DrawBoxSolid(leather, QingBookTheme.Leather);

            // 3. 顶部受光：三段渐隐横线，中间亮、右侧收暗 —— 模拟封面被顶光照到
            QingUI.FadeLine(
                leather.x + 2f,
                leather.y + 1f,
                leather.width - 4f,
                QingBookTheme.LeatherLit);

            // 4. 底部收暗：同样三段，但反向压暗，制造圆润的错觉
            QingUI.FadeLine(
                leather.x + 2f,
                leather.yMax - 2f,
                leather.width - 4f,
                QingBookTheme.LeatherShade);

            // 5. 书脊铆钉：沿左侧皮革环中线竖直排布
            DrawSpineStuds(rect);
        }

        /// <summary>
        /// 书脊铆钉：左侧皮革环上 4 个铜点，是让「皮革外壳」读起来像装订而不是边框的关键。
        /// 每个铆钉画两层 —— 深色底座（大 2px）+ 铜金点，1px 的明暗差就足以产生金属感。
        /// </summary>
        private static void DrawSpineStuds(Rect rect)
        {
            const int count = QingBookTheme.SpineStudCount;
            float size = QingBookTheme.SpineStudSize;

            // 皮革环中心线
            float centerX = rect.x + QingBookTheme.BookMargin * 0.5f;

            // 垂直方向只占中间一半，上下留白，避免铆钉顶到角标
            float span = rect.height * 0.5f;
            if (span <= 0f)
            {
                return;
            }

            float step = count > 1 ? span / (count - 1) : 0f;
            float startY = rect.center.y - span * 0.5f;

            for (int i = 0; i < count; i++)
            {
                float cy = startY + step * i;

                // 底座：深一档的皮革，让铆钉「陷」进去
                Widgets.DrawBoxSolid(
                    new Rect(centerX - size * 0.5f - 1f, cy - size * 0.5f - 1f, size + 2f, size + 2f),
                    QingBookTheme.LeatherShade);

                // 铜点本体
                Widgets.DrawBoxSolid(
                    new Rect(centerX - size * 0.5f, cy - size * 0.5f, size, size),
                    QingBookTheme.Gilding);
            }
        }

        // ═══════════════════════════════════════════════════════════
        // 纸面
        // ═══════════════════════════════════════════════════════════

        private static void DrawPaper(Rect rect)
        {
            Rect paper = rect.ContractedBy(QingBookTheme.BookMargin);
            if (paper.width <= 4f || paper.height <= 4f)
            {
                return;
            }

            // 1. 纸面 + 1px 近黑压边：让纸看起来是「嵌进」封面的，而不是浮在上面
            Widgets.DrawBoxSolidWithOutline(paper, QingBookTheme.PaperBg, QingBookTheme.InkEdge, 1);

            // 2. 压边内侧再一道 1px 烫金线：旧实现只有一道 2px 粗框，粗 = 廉价
            Widgets.DrawBoxSolidWithOutline(paper.ContractedBy(1f), Color.clear, QingBookTheme.GildingDim, 1);

            // 3. 纸面顶部受光
            QingUI.FadeLine(
                paper.x + 2f,
                paper.y + 2f,
                paper.width - 4f,
                QingBookTheme.GildingBright);

            // 4. 四角 L 形角标
            DrawCornerBrackets(paper);
        }

        /// <summary>
        /// 四角 L 形角标：替换旧实现里 4 个「♦」字符。
        /// 字符受字体影响、位置随字号漂移；L 形是纯矩形，任何 DPI 下都稳。
        /// 角标画在纸面**内侧** 4px 处，因此不会和右上角的关闭按钮打架。
        /// </summary>
        private static void DrawCornerBrackets(Rect paper)
        {
            float arm = QingBookTheme.CornerArm;
            float thick = QingBookTheme.CornerThickness;
            float inset = QingBookTheme.CornerInset;
            Color color = QingBookTheme.GildingDim;

            // 纸面太小就跳过，避免线叠成一团
            if (paper.width < arm * 2f + inset * 2f || paper.height < arm * 2f + inset * 2f)
            {
                return;
            }

            Rect inner = paper.ContractedBy(inset);

            DrawL(inner.x, inner.y, arm, thick, color, true, true);                  // 左上
            DrawL(inner.xMax - arm, inner.y, arm, thick, color, false, true);        // 右上
            DrawL(inner.x, inner.yMax - thick, arm, thick, color, true, false);      // 左下
            DrawL(inner.xMax - arm, inner.yMax - thick, arm, thick, color, false, false); // 右下
        }

        /// <summary>
        /// 画一个 L 形角标（横臂 + 竖臂，各 1px 宽）。
        /// </summary>
        /// <param name="x">横臂左端</param>
        /// <param name="y">横臂上端</param>
        /// <param name="arm">臂长</param>
        /// <param name="thick">线宽</param>
        /// <param name="color">颜色</param>
        /// <param name="left">角在左侧（竖臂贴左）</param>
        /// <param name="top">角在上方（横臂贴上）</param>
        private static void DrawL(float x, float y, float arm, float thick, Color color, bool left, bool top)
        {
            // 横臂
            Widgets.DrawBoxSolid(new Rect(x, y, arm, thick), color);

            // 竖臂：贴着同一个角
            float vx = left ? x : x + arm - thick;
            float vy = top ? y : y + thick - arm;
            Widgets.DrawBoxSolid(new Rect(vx, Mathf.Min(vy, y), thick, arm), color);
        }

        // ═══════════════════════════════════════════════════════════
        // 交互构件
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 右上角关闭按钮。
        ///
        /// 注意：原版 DefaultWindowDrawing 走 Widgets.CloseButtonFor(rect)，坐标写死在
        /// (rect.xMax-22, rect.y+4, 18, 18)。本类**无视传入 rect 的原版语义**，
        /// 改为把它摆在皮革环右上方 —— 那里正好在纸面角标的右侧，两者不重叠。
        /// </summary>
        public bool DoClostButtonSmall(Rect rect)
        {
            if (turning) return false;
            Rect btn = new(rect.xMax - 32f, rect.y + 4f, 26f, 26f);
            Widgets.DrawBoxSolid(btn, QingBookTheme.LeatherDark);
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
