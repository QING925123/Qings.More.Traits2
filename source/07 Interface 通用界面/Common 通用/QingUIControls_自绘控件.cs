using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace QING_Traits
{
    /// <summary>
    /// 【自绘控件 · P3】
    ///
    /// 替换原版 <c>Widgets.CheckboxLabeled</c> / <c>Widgets.HorizontalSlider</c> / <c>Widgets.ButtonText</c>
    /// 的三件套，解决的是"原版控件在深色科技面板上像贴纸"这个问题：
    ///   · 原版复选框是 24×24 的方框 + 纸面底色，在深底上是亮的，抢视线；
    ///   · 原版滑块轨道是灰白渐变条 + 圆形拇指，圆角是贴图给的，无法染色；
    ///   · 原版按钮是渐变纸片，悬停变化几乎看不出来。
    ///
    /// 现为直角几何形态：细轨道 + 竖条拇指 + 1px 描边。不是"更好看的圆角"，
    /// 而是刻意选直角 —— 圆角在 IMGUI 里只能靠贴图或逐行画，成本高且缩放会糊；
    /// 直角配细描边反而与四角 L 形角标、区块竖色条属于同一套语言。
    ///
    /// 交互上做了两处比原版更跟手的事：
    ///   · 滑块「点击轨道即跳转」—— 原版要先按下再拖出一点才开始响应，
    ///     这里 mouseDown 那一帧就按点击位置设值，改大范围数值不用来回拖；
    ///   · 开关「整行可点」—— 不用瞄准右侧那个小胶囊。
    /// </summary>
    internal static class QingUIControls
    {
        // ── 尺寸令牌（与 QingTheme 的间距体系对齐）─────────────────────

        /// <summary>胶囊开关轨道宽度</summary>
        public const float ToggleW = 44f;

        /// <summary>胶囊开关轨道高度</summary>
        public const float ToggleH = 18f;

        /// <summary>开关拇指边长</summary>
        private const float ToggleThumb = 14f;

        /// <summary>滑块轨道高度</summary>
        private const float SliderRailH = 4f;

        /// <summary>滑块拇指宽</summary>
        private const float SliderThumbW = 8f;

        /// <summary>滑块拇指高</summary>
        private const float SliderThumbH = 16f;

        /// <summary>可拖动数值：多少像素算一档</summary>
        private const float DragNumberPixelsPerStep = 6f;

        // ── 拖拽状态 ─────────────────────────────────────────────────
        //
        // 拖拽必须跨帧保持，所以状态放在静态字段里。
        // 用「显式 id」而不是原版那种「屏幕坐标哈希」：滚动视图里控件的 y 会随滚动变化，
        // 坐标哈希会在拖动途中失效，表现为"滚一下鼠标，正在拖的滑块就脱手了"。
        // 0 表示当前没有控件被拖。

        private static int draggingSliderId;
        private static int draggingNumberId;

        /// <summary>数值拖动的锚点：x = 按下时的鼠标 x，y = 按下时的数值</summary>
        private static readonly System.Collections.Generic.Dictionary<int, Vector2> numberAnchor = new(4);

        // ═══════════════════════════════════════════════════════════
        // 1. 胶囊开关
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 一行开关：左侧标签 + 右侧胶囊轨道，整行可点。
        /// </summary>
        /// <param name="row">整行区域（含悬停底与 tooltip 的命中范围）</param>
        /// <param name="label">已翻译的标签文本</param>
        /// <param name="value">开关值，直接读写原字段</param>
        /// <param name="tipKey">可选的 tooltip 翻译键，空则不挂</param>
        /// <returns>本帧是否发生了切换</returns>
        public static bool Toggle(Rect row, string label, ref bool value, string tipKey = null)
        {
            if (row.width <= 0f || row.height <= 0f) return false;

            QingUI.RowHover(row);

            // 标签占左侧，右侧给胶囊留出固定宽度
            float labelW = Mathf.Max(0f, row.width - ToggleW - QingTheme.GapL);
            if (labelW > 0f && !label.NullOrEmpty())
            {
                QingUI.Label(new Rect(row.x + QingTheme.GapS, row.y, labelW, row.height),
                    label, QingTheme.TextMain);
            }

            Rect track = new(row.xMax - ToggleW - QingTheme.GapS,
                row.center.y - ToggleH * 0.5f, ToggleW, ToggleH);

            // 动画标识用标签文本的哈希：标签在同一次会话内稳定且唯一，
            // 免去调用方维护一张 id 常量表（那种表最容易在复制粘贴新开关时撞号）。
            int animId = label == null ? 0 : label.GetHashCode();
            float progress = QingUIAnim.ToggleProgress(animId, value);

            DrawToggle(track, progress);

            bool clicked = Widgets.ButtonInvisible(row, false);

            if (clicked)
            {
                value = !value;
                // 开/关给两个不同音效，玩家不用看屏幕也知道点到了哪个方向
                if (value) SoundDefOf.Checkbox_TurnedOn.PlayOneShotOnCamera();
                else SoundDefOf.Checkbox_TurnedOff.PlayOneShotOnCamera();
            }

            if (!tipKey.NullOrEmpty())
            {
                string tip = tipKey.Translate();
                if (!tip.NullOrEmpty())
                {
                    TooltipHandler.TipRegion(row, tip);
                }
            }

            return clicked;
        }

        /// <summary>
        /// 无标签胶囊开关：只画 44×18 轨道，命中区就是传入矩形。
        ///
        /// 用于列表行内（任务行 / 事件行）：那里名称与描述已经占满整行宽度，
        /// 塞不下"标签 + 胶囊"的组合，所以这里只替换原来那个 24×24 的原版方框，
        /// 不改行高、不改名称起点之后的内容布局。
        /// </summary>
        /// <param name="rect">命中区域。轨道会在这块区域里居中绘制，所以传大一点更好点</param>
        /// <param name="value">开关值</param>
        /// <param name="animId">动画标识，同一页内必须唯一（建议传 defName.GetHashCode()）；传 0 会退化为无动画</param>
        /// <returns>本帧是否发生了切换</returns>
        public static bool ToggleSwitch(Rect rect, ref bool value, int animId = 0, string tipKey = null)
        {
            if (rect.width <= 0f || rect.height <= 0f) return false;

            // 轨道在命中区里居中：调用方给 44×18 就正好贴合，给更大就能更好点中
            Rect track = new(
                rect.center.x - ToggleW * 0.5f,
                rect.center.y - ToggleH * 0.5f,
                ToggleW, ToggleH);

            float progress = QingUIAnim.ToggleProgress(animId, value);
            DrawToggle(track, progress);

            if (!tipKey.NullOrEmpty())
            {
                TooltipHandler.TipRegion(rect, tipKey.Translate());
            }

            bool clicked = Widgets.ButtonInvisible(rect, false);

            if (clicked)
            {
                value = !value;
                if (value) SoundDefOf.Checkbox_TurnedOn.PlayOneShotOnCamera();
                else SoundDefOf.Checkbox_TurnedOff.PlayOneShotOnCamera();
            }

            return clicked;
        }

        /// <summary>画胶囊本体</summary>
        /// <param name="track">轨道矩形</param>
        /// <param name="progress">0 = 关到位，1 = 开到位，中间值是动画中的过渡</param>
        private static void DrawToggle(Rect track, float progress)
        {
            // 底色按进度混：关是低饱和灰，开是青色
            Color trackColor = Color.Lerp(
                QingUI.Alpha(QingTheme.TextMuted, 0.26f),
                QingUI.Alpha(QingTheme.AccentCyan, 0.82f),
                progress);

            Widgets.DrawBoxSolid(track, trackColor);

            // 1px 描边：开着的时候描边也跟着亮，边界在深底上才咬得住
            using (QingUI.WithColor(Color.Lerp(QingTheme.BorderDim, QingTheme.BorderActive, progress)))
            {
                Widgets.DrawBox(track, 1, null);
            }

            // 拇指：14×14 方块贴边滑行，左右各留 2px 内边距
            float travel = ToggleW - ToggleThumb - 4f;
            float thumbX = track.x + 2f + travel * progress;
            Rect thumb = new(thumbX, track.center.y - ToggleThumb * 0.5f, ToggleThumb, ToggleThumb);

            Widgets.DrawBoxSolid(thumb, Color.Lerp(QingTheme.TextDim, QingTheme.TextMain, progress));

            // 拇指中间留一道深色竖缝：看起来像刻度指针，而不是一块白砖
            Widgets.DrawBoxSolid(
                new Rect(thumb.center.x - 1f, thumb.y + 3f, 2f, ToggleThumb - 6f),
                QingUI.Alpha(QingTheme.PanelBg, 0.9f));
        }

        // ═══════════════════════════════════════════════════════════
        // 2. 轨道滑块
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 水平滑块：4px 细轨道 + 已填充段 + 竖条拇指，点击轨道任意位置即跳转。
        /// </summary>
        /// <param name="rect">控件区域（轨道会在其中垂直居中）</param>
        /// <param name="value">当前值</param>
        /// <param name="min">下限</param>
        /// <param name="max">上限</param>
        /// <param name="dragId">
        /// 拖拽标识，同一页面内必须唯一。
        /// 建议用「区块号 × 100 + 行号」，例如概率区第 3 档传 300 + 3。
        /// </param>
        /// <param name="accent">已填充段与拇指的主色</param>
        /// <param name="tipKey">
        /// 悬停说明的翻译键（可空）。滑块本身没有文字，说明只能靠 tooltip 给，
        /// 所以这个参数不是装饰 —— 空着就是用户永远猜不到这一档在调什么。
        /// </param>
        public static float Slider(Rect rect, float value, float min, float max, int dragId, Color accent,
            string tipKey = null)
        {
            if (rect.width <= 0f || rect.height <= 0f || max <= min) return value;

            if (!tipKey.NullOrEmpty())
            {
                TooltipHandler.TipRegion(rect, tipKey.Translate());
            }

            // 轨道左右各缩拇指半宽，让拇指贴边时不会伸到控件外面去
            float railX = rect.x + SliderThumbW * 0.5f + 1f;
            float railW = Mathf.Max(1f, rect.width - SliderThumbW - 2f);
            float railY = rect.center.y - SliderRailH * 0.5f;

            Event ev = Event.current;
            bool over = Mouse.IsOver(rect);
            bool active = false;

            // ── 交互
            if (ev.type == EventType.MouseUp)
            {
                // 松开鼠标就无条件结束拖拽。判断放在这里而不是只判断自己的 id，
                // 是为了在"按下后拖到窗口外再松手"的情况下也能复位。
                if (draggingSliderId == dragId) draggingSliderId = 0;
            }
            else if (ev.type == EventType.MouseDown && ev.button == 0 && over && draggingSliderId == 0)
            {
                draggingSliderId = dragId;
                active = true;
                SoundDefOf.DragSlider.PlayOneShotOnCamera();

                // 点击即跳转：原版要等下一帧 mouseDrag 才响应，这里立刻就位
                value = ValueFromMouseX(ev.mousePosition.x, railX, railW, min, max);
                ev.Use();
            }
            else if (draggingSliderId == dragId && UnityGUIBugsFixer.MouseDrag())
            {
                active = true;
                value = ValueFromMouseX(ev.mousePosition.x, railX, railW, min, max);
                if (ev.type == EventType.MouseDrag) ev.Use();
            }

            // ── 绘制
            float t = Mathf.Clamp01(Mathf.InverseLerp(min, max, value));

            Widgets.DrawBoxSolid(new Rect(railX, railY, railW, SliderRailH),
                QingUI.Alpha(QingTheme.TextMuted, 0.22f));

            if (t > 0f)
            {
                Color fill = (active || over) ? accent : QingUI.Alpha(accent, 0.8f);
                Widgets.DrawBoxSolid(new Rect(railX, railY, railW * t, SliderRailH), fill);
            }

            // 刻度线：10 等分。纯装饰，但能让"我现在大概拖到几成"一眼看出，
            // 没有刻度的细轨道在深底上很难估位置。
            using (QingUI.WithColor(QingUI.Alpha(QingTheme.TextMuted, over ? 0.3f : 0.15f)))
            {
                for (int i = 1; i < 10; i++)
                {
                    float tickX = railX + railW * (i / 10f);
                    GUI.DrawTexture(new Rect(tickX, rect.center.y - 3f, 1f, 6f), BaseContent.WhiteTex);
                }
            }

            // 拇指
            float thumbX = railX + railW * t;
            Rect thumb = new(thumbX - SliderThumbW * 0.5f, rect.center.y - SliderThumbH * 0.5f,
                SliderThumbW, SliderThumbH);

            Widgets.DrawBoxSolid(thumb, (active || over) ? accent : QingTheme.TextMain);
            Widgets.DrawBoxSolid(new Rect(thumb.center.x - 1f, thumb.y + 4f, 2f, SliderThumbH - 8f),
                QingUI.Alpha(QingTheme.PanelBg, 0.85f));

            return value;
        }

        /// <summary>把鼠标 x 换算成值</summary>
        private static float ValueFromMouseX(float mouseX, float railX, float railW, float min, float max)
        {
            float t = Mathf.Clamp01((mouseX - railX) / railW);
            return Mathf.Lerp(min, max, t);
        }

        // ═══════════════════════════════════════════════════════════
        // 3. 自绘按钮
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 自绘按钮：深底 + 1px 描边，悬停时描边转青并亮起四角角标。
        /// </summary>
        /// <param name="rect">按钮区域</param>
        /// <param name="label">已翻译的按钮文本</param>
        /// <param name="primary">true = 主按钮（未开启时底色更亮一档，用于强调"该点这个"）</param>
        /// <param name="toggled">true = 该按钮代表一个"正在生效"的模式，常驻高亮（与一次性点击的 primary 区分）</param>
        /// <param name="tipKey">可选的 tooltip 翻译键，空则不挂</param>
        public static bool Button(Rect rect, string label, bool primary = false, bool toggled = false, string tipKey = null)
        {
            if (rect.width <= 0f || rect.height <= 0f) return false;

            bool over = Mouse.IsOver(rect);
            bool pressed = over && Event.current.type == EventType.MouseDown;

            // ── 底色
            //
            // toggled 与 primary 是两件事，别混：
            //   · primary = "这是主操作按钮"（比如"归一化"），一次性点击，不表示状态；
            //   · toggled = "这个按钮代表的状态正在生效"（比如"颜色调节模式"），常驻。
            // 之前三个模式按钮借用了 primary，结果开启态与普通按钮只差一档底色，
            // 站在界面前面根本分不出现在生效的是哪个模式 —— 所以拆开。
            Color bg;
            if (toggled)
            {
                // 开启：青色实心填充，一眼可辨
                bg = Color.Lerp(QingTheme.CardBg, QingTheme.AccentCyan, 0.22f);
            }
            else
            {
                bg = primary ? QingTheme.PanelBgAlt : QingTheme.CardBg;
            }

            if (over)
            {
                bg = Color.Lerp(bg, QingTheme.AccentCyan, pressed ? 0.22f : 0.12f);
            }

            Widgets.DrawBoxSolid(rect, bg);

            // ── 描边：开启态常驻亮边，不必悬停也能看出状态
            Color border = (over || toggled) ? QingTheme.BorderActive : QingTheme.BorderDim;
            using (QingUI.WithColor(border))
            {
                Widgets.DrawBox(rect, 1, null);
            }

            // ── 四角角标：悬停时全亮；开启态常驻半亮，作为"已选中"的静态标记
            if (over)
            {
                DrawCornerTicks(rect, QingTheme.AccentCyan, 0.85f);
            }
            else if (toggled)
            {
                DrawCornerTicks(rect, QingTheme.AccentCyan, 0.45f);
            }

            // ── 文字：开启态用主文字色，关闭态压暗
            Color textColor = toggled ? QingTheme.TextMain : (over ? QingTheme.TextMain : QingTheme.TextDim);
            QingUI.Label(rect, label, textColor, GameFont.Small, TextAnchor.MiddleCenter);

            if (!tipKey.NullOrEmpty())
            {
                string tip = tipKey.Translate();
                if (!tip.NullOrEmpty())
                {
                    TooltipHandler.TipRegion(rect, tip);
                }
            }

            return Widgets.ButtonInvisible(rect, false);
        }

        /// <summary>四角 L 形角标，长度 5px。与主面板的角标同款，只是更小</summary>
        /// <param name="alpha">角标透明度：悬停 0.85，开启态常驻 0.45</param>
        private static void DrawCornerTicks(Rect rect, Color color, float alpha = 0.85f)
        {
            const float len = 5f;
            Color c = QingUI.Alpha(color, alpha);

            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, len, 1f), c);
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, 1f, len), c);

            Widgets.DrawBoxSolid(new Rect(rect.xMax - len, rect.y, len, 1f), c);
            Widgets.DrawBoxSolid(new Rect(rect.xMax - 1f, rect.y, 1f, len), c);

            Widgets.DrawBoxSolid(new Rect(rect.x, rect.yMax - 1f, len, 1f), c);
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.yMax - len, 1f, len), c);

            Widgets.DrawBoxSolid(new Rect(rect.xMax - len, rect.yMax - 1f, len, 1f), c);
            Widgets.DrawBoxSolid(new Rect(rect.xMax - 1f, rect.yMax - len, 1f, len), c);
        }

        // ═══════════════════════════════════════════════════════════
        // 4. 可拖动数值
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 可左右拖动改值的数字。
        ///
        /// 为什么不用原版 <c>Widgets.ButtonTextDraggable</c>：它给的是"拖动开始/结束"事件，
        /// 位移换算还得自己写一遍；而且它自带纸面背景，与深底面板冲突。这里自己实现更短。
        ///
        /// 交互：按下记录「鼠标 x + 当时的值」作为锚点，拖动时按 6px/档换算总位移。
        /// 用锚点而不是逐帧累加，是为了让"拖过头再拖回来"能精确回到原值，不会因取整而漂移。
        /// </summary>
        public static int DragNumber(Rect rect, int value, int min, int max, int dragId, Color color,
            string tipKey = null)
        {
            if (rect.width <= 0f || rect.height <= 0f || max <= min) return value;

            if (!tipKey.NullOrEmpty())
            {
                TooltipHandler.TipRegion(rect, tipKey.Translate());
            }

            Event ev = Event.current;
            bool over = Mouse.IsOver(rect);
            bool dragging = draggingNumberId == dragId;

            if (ev.type == EventType.MouseUp && dragging)
            {
                draggingNumberId = 0;
                numberAnchor.Remove(dragId);
                dragging = false;
            }
            else if (ev.type == EventType.MouseDown && ev.button == 0 && over && draggingNumberId == 0)
            {
                draggingNumberId = dragId;
                numberAnchor[dragId] = new Vector2(ev.mousePosition.x, value);
                dragging = true;
                ev.Use();
            }
            else if (dragging && UnityGUIBugsFixer.MouseDrag())
            {
                if (numberAnchor.TryGetValue(dragId, out Vector2 anchor))
                {
                    int steps = Mathf.RoundToInt((ev.mousePosition.x - anchor.x) / DragNumberPixelsPerStep);
                    value = Mathf.Clamp((int)anchor.y + steps, min, max);
                }
                if (ev.type == EventType.MouseDrag) ev.Use();
            }

            // 拖动中或悬停时给一块底，暗示"这玩意儿能拖"
            if (dragging || over)
            {
                Widgets.DrawBoxSolid(rect, QingUI.Alpha(QingTheme.AccentCyan, dragging ? 0.18f : 0.08f));
            }

            QingUI.Label(rect, value.ToString(),
                (dragging || over) ? color : QingUI.Alpha(color, 0.9f),
                GameFont.Small, TextAnchor.MiddleRight);

            return value;
        }

        // ═══════════════════════════════════════════════════════════
        // 5. 状态清理
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 清掉全部拖拽状态。
        /// 切页、关窗时调用：不清的话，在 A 页按下拖动、切到 B 页再松手，
        /// 残留的 id 会让 B 页里 id 凑巧相同的控件"没被按就跟着鼠标走"。
        /// </summary>
        public static void ResetDrag()
        {
            draggingSliderId = 0;
            draggingNumberId = 0;
            numberAnchor.Clear();
        }
    }
}
