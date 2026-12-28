using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace QING_Traits
{
    /// <summary>
    /// 【自绘标签栏 · P2】
    ///
    /// 替换原版 TabDrawer.DrawTabs 的三点理由：
    ///   1. 原版 Tab 是「斜面纸片」，在深色科技面板上像贴错地方的贴纸；
    ///   2. 原版 Tab 只支持整栏重绘，拿不到单个 Tab 的精确 Rect，做不了位置动画；
    ///   3. 原版悬停音效由 TabDrawer 内部固定播放，无法区分「换页」和「只是划过」。
    ///
    /// 现为「分段控制器」形态：等宽分段 + 选中态底部青条 + 顶部内高光，
    /// 与主面板的四角角标、区块标题的竖色条形成同一套视觉语言。
    ///
    /// 代价：放弃原版 TabDrawer 自带的键盘/手柄导航。
    /// 这块在 P3 用显式快捷键（Ctrl+Tab / 左右方向键）补回来，届时统一处理。
    /// </summary>
    internal static class QingUITabs
    {
        /// <summary>标签栏高度（原版 TabDrawer.TabHeight 是 32，这里略高一点，留出底部条纹厚度）</summary>
        public const float Height = 38f;

        /// <summary>分段之间的缝隙，2px 让分隔线看得清又不会碎</summary>
        private const float SegGap = 2f;

        /// <summary>
        /// 每个标签栏上一次悬停的分段索引 + 1（0 表示当前没有悬停）。
        /// 用 +1 编码是为了让"未初始化"和"悬停第 0 段"能区分开，
        /// 否则首次移入第 0 段时不会响。
        /// </summary>
        private static readonly Dictionary<int, int> lastHoverSegment = new(4);

        /// <summary>
        /// 绘制标签栏。
        /// </summary>
        /// <param name="rect">整条标签栏的区域</param>
        /// <param name="labels">各段文本（已翻译）</param>
        /// <param name="selected">当前选中索引</param>
        /// <param name="barId">标签栏标识，用于区分不同栏的悬停音效状态</param>
        /// <returns>本次被点击的分段索引；无点击返回 -1</returns>
        public static int Draw(Rect rect, IList<string> labels, int selected, int barId)
        {
            if (labels == null || labels.Count == 0 || rect.width <= 0f || rect.height <= 0f)
            {
                return -1;
            }

            int count = labels.Count;
            float segW = (rect.width - SegGap * (count - 1)) / count;
            if (segW <= 0f) return -1;

            // ── 整条底衬：比面板深一档，让分段"浮"在上面
            Widgets.DrawBoxSolid(rect, QingTheme.PanelBgAlt);

            // ── 底部通栏细线：把标签栏和内容区在视觉上切开
            QingUI.FadeLine(rect.x, rect.yMax - 1f, rect.width, QingUI.Alpha(QingTheme.AccentCyan, 0.3f));

            int clicked = -1;
            int hovered = -1;

            for (int i = 0; i < count; i++)
            {
                Rect seg = new(rect.x + i * (segW + SegGap), rect.y, segW, rect.height - 1f);

                bool isSelected = i == selected;
                bool isOver = Mouse.IsOver(seg);

                if (isOver) hovered = i;

                // 底色：选中 > 悬停 > 未选中（不画，露底衬）
                if (isSelected)
                {
                    Widgets.DrawBoxSolid(seg, QingUI.Alpha(QingTheme.AccentCyan, 0.16f));
                }
                else if (isOver)
                {
                    Widgets.DrawBoxSolid(seg, QingTheme.RowHoverBg);
                }

                // 文字
                Color textColor = isSelected
                    ? QingTheme.AccentCyan
                    : (isOver ? QingTheme.TextMain : QingTheme.TextDim);

                QingUI.Label(seg, labels[i], textColor, GameFont.Small, TextAnchor.MiddleCenter);

                if (isSelected)
                {
                    // 选中态：顶部内高光线（受光）+ 底部 3px 青条（发光导轨）
                    Widgets.DrawBoxSolid(new Rect(seg.x, seg.y, seg.width, 1f), QingTheme.PanelTopHighlight);

                    // 底部青条带呼吸：动画开着时在 alpha 0.55~1.0 之间来回，像指示灯在工作；
                    // 关掉时 Breath 直接返回上限 1，等价于原来的 AccentCyan 实色，视觉不降级。
                    Color barColor = QingUI.Alpha(QingTheme.AccentCyan, QingUIAnim.Breath(2.4f, 0.55f, 1f));
                    Widgets.DrawBoxSolid(new Rect(seg.x, seg.yMax - 3f, seg.width, 3f), barColor);
                }
                else
                {
                    // 未选中态也留一丝底纹，让整条底线连续
                    Widgets.DrawBoxSolid(new Rect(seg.x, seg.yMax - 3f, seg.width, 3f),
                        QingUI.Alpha(QingTheme.AccentCyan, 0.07f));
                }

                // 点击判定：doMouseoverSound 传 false —— 音效自己管，避免与 TabDrawer 的默认音叠在一起
                if (Widgets.ButtonInvisible(seg, false))
                {
                    clicked = i;
                }
            }

            // ── 悬停音效：只在「换到另一段」时响一次，同一段上停留不重复播
            if (hovered >= 0)
            {
                lastHoverSegment.TryGetValue(barId, out int prev);
                if (prev != hovered + 1)
                {
                    SoundDefOf.Mouseover_Tab.PlayOneShotOnCamera();
                    lastHoverSegment[barId] = hovered + 1;
                }
            }
            else
            {
                lastHoverSegment[barId] = 0;
            }

            // ── 切页音效：只有真的换页才响，点当前页不响（避免"点了没反应还出声"）
            if (clicked >= 0 && clicked != selected)
            {
                SoundDefOf.RowTabSelect.PlayOneShotOnCamera();
            }

            return clicked;
        }

        /// <summary>
        /// 丢弃悬停状态。
        /// 窗口关闭时调用，避免下次打开时"鼠标刚好在第一段上"不响。
        /// </summary>
        public static void ResetHover()
        {
            lastHoverSegment.Clear();
        }

        // ═══════════════════════════════════════════════════════════
        // 栏标识
        // ═══════════════════════════════════════════════════════════

        public const int BarIdVisuals = 2005;
        public const int BarIdMain = 2001;
        public const int BarIdEvents = 2002;
        public const int BarIdTraitPool = 2003;

        public const int BarIdTraitEditMode = 2004; // 特性列表页「编辑列」四段单选（复用自绘标签栏画模式条）
    }

    /// <summary>
    /// 【切页转场 · P2】
    ///
    /// 120ms、8px 横向滑入 + SmoothStep 缓动。
    ///
    /// 为什么不做整体淡入：IMGUI 没有"容器 alpha"，只能靠 GUI.color 硬传，
    /// 而工程内还有大量控件会自己把 GUI.color 写回 Color.white（历史遗留 273 处），
    /// 外层设的 alpha 会被内层抹掉 —— 淡入必然逐块失效、出现"有的地方先亮"。
    /// 位移则完全可靠：它不依赖任何颜色状态。
    ///
    /// 为什么也不包 GUI.BeginGroup：内容只右移 8px，而内页 Rect 右侧本来就留着
    /// PanelPadX(12) 的边距，溢出落在面板内边距里看不见，不需要 GUIClip。
    /// 少一层 group 就少一份坐标换算风险（Mouse.IsOver / TooltipHandler 在 group 内的行为
    /// 依赖 Event.current.mousePosition 的局部化，能不碰就不碰）。
    ///
    /// 另外：只改 x、不改宽度。宽度一变，内部 Text.CalcHeight 的换行结果和
    /// ScrollView 的 clamp 边界都会跟着抖，那比不做动画更难看。
    /// </summary>
    internal static class QingUITransition
    {
        public const float Duration = 0.12f;
        public const float SlideDistance = 8f;

        /// <summary>
        /// 推进转场计时并返回当前进度（0..1）。
        /// startTime 传负数表示"当前不在转场中"，直接返回 1。
        ///
        /// 【时间源必须是 Time.realtimeSinceStartup，不能用 RealTime.UnpausedRealTime】
        /// 已核实 RimWorld 1.7 的 <c>Verse.RealTime.Update</c>：
        /// <code>
        /// deltaTime = Time.deltaTime;
        /// ...
        /// unpausedTime += deltaTime * Find.TickManager.TickRateMultiplier;
        /// </code>
        /// 而 <c>Time.deltaTime</c> 受 <c>Time.timeScale</c> 影响 —— 游戏暂停时 timeScale 为 0，
        /// 于是 UnpausedRealTime 冻在原地（名字叫 Unpaused 其实只是"不被 TickManager 的
        /// 暂停标志拦截"，照样受 timeScale 支配）。
        /// 设置窗口打开时游戏通常处于暂停状态，用它做转场计时就会出现
        /// 「t 永远到不了 1 → startTime 永不清零 → 内页永久偏移几像素」的固定错位。
        /// realtimeSinceStartup 与 timeScale、暂停、timeScale 全部无关，是唯一安全的选择。
        /// </summary>
        public static float Advance(ref float startTime)
        {
            if (startTime <= 0f) return 1f;

            float t = Mathf.Clamp01((Time.realtimeSinceStartup - startTime) / Duration);
            if (t >= 1f)
            {
                startTime = -1f;
                return 1f;
            }
            return t;
        }

        /// <summary>把进度换算成横向偏移（px）</summary>
        public static float SlideOffset(float progress)
        {
            if (progress >= 1f) return 0f;
            // SmoothStep：起步和收尾都软，中段快，比线性更像"被磁力吸回原位"
            float eased = Mathf.SmoothStep(0f, 1f, progress);
            return (1f - eased) * SlideDistance;
        }
    }
}
