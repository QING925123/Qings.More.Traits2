using System;
using System.Collections.Generic;
using QING_Traits.Utilities;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 通用设置页面模块
    ///
    /// 【P1 改造说明】
    /// 原实现有两个结构性问题：
    ///   1. 内容总高度写死 5000f —— 滚动条长度与真实内容无关，永远只有一小截可拖；
    ///   2. 每个区块用 curY += 215f / 130f / 200f 这类魔法值推进 ——
    ///      分组 1 实际内容只有「标题 30 + 3×36 = 138」，却推进 215，凭空多出 77px 空白，
    ///      5 个区块累积下来，滚动条位置与视觉内容完全对不上。
    ///
    /// 现改为「量一次、画一次」的双遍布局：
    ///   第 1 遍 draw=false：只跑高度累加，不产生任何绘制；
    ///   第 2 遍 draw=true ：用第一遍算出的总高度建立滚动视图，再按同样的算法绘制。
    /// 两遍共用同一份代码，所以高度与实际绘制永远一致，不存在"改一行忘改高度"的失配。
    ///
    /// 同时把 5 个 new Listing_Standard() 全部去掉：
    /// Listing 每帧构造会产生托管分配，且它的 GetRect 隐式推进让布局无法精确控制。
    /// 现在每个控件的位置都是显式 Rect，换算全走 QingTheme 的间距令牌。
    /// </summary>
    public partial class Qing_Mod
    {
        private Vector2 scrollPositionGeneral;

        /// <summary>
        /// 概率数据是否需要重算。
        /// 原实现在 OnGUI 里每帧调用 Settings.UpdateProbabilities()，
        /// 而它内部有 .Sum() / .ToList() / .Keys.ToList() 三处堆分配 + 全表遍历，
        /// 于是"拖滑块→界面重绘→又重算概率"形成正反馈，手感发黏。
        /// 改为脏标记：只在进页首帧、开关由关转开、上下限变化、重置时重算。
        /// </summary>
        private bool generalProbabilitiesDirty = true;

        /// <summary>总概率字符串缓存（避免每帧 ToString("P2") + 翻译拼接）</summary>
        private float generalLastTotalRaw = -1f;
        private string generalTotalText;

        /// <summary>
        /// 脉冲判定用的上一次总概率。
        /// 与 generalLastTotalRaw 分开：前者服务文案缓存，后者服务动效，
        /// 合用会互相把对方的"上一帧值"覆盖掉。
        /// </summary>
        private float generalPulseTotalRaw = -1f;

        /// <summary>总概率数值脉冲的动画标识</summary>
        private const int PulseIdTotalProbability = 9101;

        /// <summary>
        /// 绘制通用设置页面
        /// </summary>
        /// <param name="inRect">绘制区域</param>
        private void DoGeneralSettings(Rect inRect)
        {
            // ── 首帧/脏标记时才重算概率分布
            if (generalProbabilitiesDirty)
            {
                if (Settings.EnableTraitWeightSystem)
                {
                    Settings.UpdateProbabilities();
                }
                generalProbabilitiesDirty = false;
            }

            float contentWidth = inRect.width - QingTheme.ScrollbarW;

            // 第一遍：只量高度
            float totalHeight = GeneralBody(contentWidth, draw: false);

            Rect viewRect = new(0f, 0f, contentWidth, Mathf.Max(totalHeight, inRect.height));

            QingUIScroll.Begin(inRect, ref scrollPositionGeneral, viewRect, QingUIScroll.IdGeneral);

            // 第二遍：正式绘制
            GeneralBody(contentWidth, draw: true);

            QingUIScroll.End();
        }

        /// <summary>
        /// 通用设置页的全部内容（两遍布局的唯一实现）。
        /// </summary>
        /// <param name="width">内容宽度</param>
        /// <param name="draw">false = 只量高度；true = 真正绘制</param>
        /// <returns>内容总高度</returns>
        private float GeneralBody(float width, bool draw)
        {
            float y = 0f;

            y += GeneralBlockSystemControl(0f, y, width, draw);
            y += GeneralBlockWorkbench(0f, y, width, draw);
            y += GeneralBlockTraitSlots(0f, y, width, draw);
            y += GeneralBlockTraitWeight(0f, y, width, draw);

            if (ModDetectionUtility.IsBiotechActive)
            {
                y += GeneralBlockAgeBased(0f, y, width, draw);
            }

            // 仅开发者模式可见：正式玩家不渲染，也不占高度（高度是现算的，
            // 不会像旧的 curY += 魔法值那样凭空多出空白）
            if (Prefs.DevMode)
            {
                y += GeneralBlockPerfDebug(0f, y, width, draw);
            }

            return y;
        }

        // ═══════════════════════════════════════════════════════════
        // 分组 6：性能采样（仅开发者模式可见）
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 性能采样面板 —— 把 <see cref="TraitPerfTimer"/> 的累计结果读出来。
        ///
        /// 为什么要自己搭：1.7 自带帧 profiler，但没有任何导出入口，
        /// 也没法按「本 mod 的某个方法」切片。这里不追求全局剖析，
        /// 只回答一个问题：「我们自己的 tick 分发到底花了多少」。
        ///
        /// 两个按钮：
        /// - 「输出采样到日志」：按总耗时降序打到 Player.log，不清零；
        /// - 「清空采样」：清零后重新累积，用于「改前 / 改后」对照。
        /// </summary>
        private float GeneralBlockPerfDebug(float x, float y, float width, bool draw)
        {
            const int rowCount = 2;
            float panelH = QingUI.CardHeight(rowCount, QingTheme.RowH, QingTheme.GapS);
            float totalH = QingTheme.TitleH + QingTheme.GapXS + panelH + QingTheme.SectionGap;

            if (!draw) return totalH;

            QingUI.SectionHeader(new Rect(x, y, width, QingTheme.TitleH),
                "QING_Settings_PerfDebug_Title".Translate());

            Rect panel = new(x, y + QingTheme.TitleH + QingTheme.GapXS, width, panelH);
            QingUI.Card(panel, out Rect inner);

            float rowY = inner.y;

            if (Widgets.ButtonText(new Rect(inner.x, rowY, inner.width, QingTheme.RowH),
                    "QING_Settings_PerfDump".Translate()))
            {
                TraitPerfTimer.DumpToLog();
            }
            rowY += QingTheme.RowH + QingTheme.GapS;

            if (Widgets.ButtonText(new Rect(inner.x, rowY, inner.width, QingTheme.RowH),
                    "QING_Settings_PerfReset".Translate()))
            {
                TraitPerfTimer.Reset();
            }

            return totalH;
        }

        // ═══════════════════════════════════════════════════════════
        // 分组 1：全局系统控制（3 个开关）
        // ═══════════════════════════════════════════════════════════

        private float GeneralBlockSystemControl(float x, float y, float width, bool draw)
        {
            const int rowCount = 3;
            float panelH = QingUI.CardHeight(rowCount, QingTheme.RowH, QingTheme.GapS);
            float totalH = QingTheme.TitleH + QingTheme.GapXS + panelH + QingTheme.SectionGap;

            if (!draw) return totalH;

            QingUI.SectionHeader(new Rect(x, y, width, QingTheme.TitleH),
                "QING_Settings_General_Title".Translate());

            Rect panel = new(x, y + QingTheme.TitleH + QingTheme.GapXS, width, panelH);
            QingUI.Card(panel, out Rect inner);

            float rowY = inner.y;

            GeneralCheckRow(new Rect(inner.x, rowY, inner.width, QingTheme.RowH),
                "QING_Settings_DebugLog", ref Settings.ShowDebugLog, "QING_Settings_DebugLog_Desc");
            rowY += QingTheme.RowH + QingTheme.GapS;

            GeneralCheckRow(new Rect(inner.x, rowY, inner.width, QingTheme.RowH),
                "QING_Settings_TestMood", ref Settings.EnableTestMood, "QING_Settings_TestMood_Desc");
            rowY += QingTheme.RowH + QingTheme.GapS;

            // 事件触发框架：勾选后不再弹三选一对话框，直接随机获得并发信告知
            GeneralCheckRow(new Rect(inner.x, rowY, inner.width, QingTheme.RowH),
                "QING_Settings_RandomTraitSelection", ref Settings.RandomTraitSelection,
                "QING_Settings_RandomTraitSelection_Desc");

            return totalH;
        }

        // ═══════════════════════════════════════════════════════════
        // 分组 2：特性修饰工作台（1 个开关）
        // ═══════════════════════════════════════════════════════════

        private float GeneralBlockWorkbench(float x, float y, float width, bool draw)
        {
            float panelH = QingUI.CardHeight(1, QingTheme.RowH);
            float totalH = QingTheme.TitleH + QingTheme.GapXS + panelH + QingTheme.SectionGap;

            if (!draw) return totalH;

            QingUI.SectionHeader(new Rect(x, y, width, QingTheme.TitleH),
                "QING_Settings_TraitWorkbench_Title".Translate());

            Rect panel = new(x, y + QingTheme.TitleH + QingTheme.GapXS, width, panelH);
            QingUI.Card(panel, out Rect inner);

            Rect row = new(inner.x, inner.y, inner.width, QingTheme.RowH);

            bool oldValue = Settings.StripApparelFromHumanCorpse;
            GeneralCheckRow(row, "QING_Settings_StripApparel",
                ref Settings.StripApparelFromHumanCorpse, "QING_Settings_StripApparel_Desc");

            // 变更后立即应用并落盘（与原实现行为一致）
            if (oldValue != Settings.StripApparelFromHumanCorpse)
            {
                ApplyTraitWorkbenchSettings();
                Settings.Write();
            }

            return totalH;
        }

        // ═══════════════════════════════════════════════════════════
        // 分组 3：生存者特性限制（两个上下限滑块）
        // ═══════════════════════════════════════════════════════════

        private float GeneralBlockTraitSlots(float x, float y, float width, bool draw)
        {
            // 原来的布局是「Label 一行 + Slider 一行」，占 150px；
            // 改成「标签与滑块同行」后只要 2×26 + 8 = 60px，信息密度明显提升。
            float panelH = QingTheme.PanelPadY * 2f + QingTheme.SliderH * 2f + QingTheme.GapM;
            float totalH = QingTheme.TitleH + QingTheme.GapXS + panelH + QingTheme.SectionGap;

            if (!draw) return totalH;

            QingUI.SectionHeader(new Rect(x, y, width, QingTheme.TitleH),
                "QING_Settings_TraitSlots_Title".Translate());

            Rect panel = new(x, y + QingTheme.TitleH + QingTheme.GapXS, width, panelH);
            QingUI.Card(panel, out Rect inner);

            float rowY = inner.y;

            int oldMin = Settings.minTraitSlots;
            int oldMax = Settings.maxTraitSlots;

            Settings.minTraitSlots = DrawLabeledIntSlider(
                new Rect(inner.x, rowY, inner.width, QingTheme.SliderH),
                "QING_Settings_MinTraitSlots", Settings.minTraitSlots, 0f, 10f, QingTheme.Success, 1100,
                "QING_Settings_MinTraitSlots_Tooltip");
            rowY += QingTheme.SliderH + QingTheme.GapM;

            Settings.maxTraitSlots = DrawLabeledIntSlider(
                new Rect(inner.x, rowY, inner.width, QingTheme.SliderH),
                "QING_Settings_MaxTraitSlots", Settings.maxTraitSlots, 1f, 10f, QingTheme.Danger, 1110,
                "QING_Settings_MaxTraitSlots_Tooltip");

            // 保住原有约束：上限不得低于下限
            if (Settings.maxTraitSlots < Settings.minTraitSlots)
            {
                Settings.maxTraitSlots = Settings.minTraitSlots;
            }

            // 区间变了意味着概率字典的键集合要重建
            if (oldMin != Settings.minTraitSlots || oldMax != Settings.maxTraitSlots)
            {
                generalProbabilitiesDirty = true;
            }

            return totalH;
        }

        // ═══════════════════════════════════════════════════════════
        // 分组 4：特性概率系统
        // ═══════════════════════════════════════════════════════════

        private float GeneralBlockTraitWeight(float x, float y, float width, bool draw)
        {
            bool enabled = Settings.EnableTraitWeightSystem;
            int slotMin = Settings.minTraitSlots;
            int slotMax = Settings.maxTraitSlots;
            int slotCount = Mathf.Max(0, slotMax - slotMin + 1);

            // 内容体高度（不含面板内边距）
            float bodyH = QingTheme.RowH + QingTheme.GapS;   // 总开关

            bool overLimit = false;

            if (enabled)
            {
                // 说明文字已从面板里撤掉，内容搬进「启用概率系统」开关的 tooltip
                // （用户裁定：功能框下面不再挂大段小字）。
                float rawTotal = SumProbabilities();
                overLimit = rawTotal > 1.01f;

                bodyH += QingTheme.LabelH + QingTheme.GapXS;                       // 总概率
                bodyH += QingTheme.LabelH + QingTheme.GapM;                        // 超限提示行（常驻预留，避免开关抖动）
                bodyH += slotCount * (QingTheme.LabelH + QingTheme.SliderH + QingTheme.GapM);
                bodyH += QingTheme.RowH;                                           // 归一化按钮
                bodyH += QingTheme.GapM + QingTheme.RowH;                          // 重置按钮
            }
            else
            {
                bodyH += QingTheme.LabelH;
            }

            float panelH = QingTheme.PanelPadY * 2f + bodyH;
            float totalH = QingTheme.TitleH + QingTheme.GapXS + panelH + QingTheme.SectionGap;

            if (!draw) return totalH;

            QingUI.SectionHeader(new Rect(x, y, width, QingTheme.TitleH),
                "QING_Settings_TraitWeight_Title".Translate());

            Rect panel = new(x, y + QingTheme.TitleH + QingTheme.GapXS, width, panelH);
            QingUI.Card(panel, out Rect inner);

            float cur = inner.y;

            // ── 总开关
            Rect enableRow = new(inner.x, cur, inner.width, QingTheme.RowH);
            {
                bool was = Settings.EnableTraitWeightSystem;
                GeneralCheckRow(enableRow, "QING_Settings_TraitWeight_Enable",
                    ref Settings.EnableTraitWeightSystem, "QING_Settings_TraitWeight_Enable_Tooltip");
                if (!was && Settings.EnableTraitWeightSystem)
                {
                    // 由关转开：需要把字典补齐
                    generalProbabilitiesDirty = true;
                }
            }
            cur += QingTheme.RowH + QingTheme.GapS;

            if (!enabled)
            {
                QingUI.Label(new Rect(inner.x, cur, inner.width, QingTheme.LabelH),
                    "QING_Settings_TraitWeight_Disabled".Translate(), QingTheme.TextMuted);
                return totalH;
            }

            // ── 总概率
            // 数值一变就给一次脉冲：拖任一档滑块时，眼角能瞥到"总和正在动"，
            // 不用把视线从滑块挪到总概率那一行去核对。
            float drawTotal = SumProbabilities();
            if (Mathf.Abs(drawTotal - generalPulseTotalRaw) > 0.0005f)
            {
                generalPulseTotalRaw = drawTotal;
                QingUIAnim.MarkPulse(PulseIdTotalProbability);
            }

            Color totalColor = drawTotal > 1.01f
                ? QingTheme.Danger
                : (drawTotal < 0.99f ? QingTheme.Warning : QingTheme.Success);

            float pulse = QingUIAnim.PulseAlpha(PulseIdTotalProbability, 0.2f);
            if (pulse > 0f)
            {
                totalColor = Color.Lerp(totalColor, Color.white, pulse * 0.7f);
            }

            QingUI.Label(new Rect(inner.x, cur, inner.width, QingTheme.LabelH),
                GetTotalProbabilityText(drawTotal), totalColor);
            cur += QingTheme.LabelH + QingTheme.GapXS;

            // ── 超限提示（高度恒定预留，避免出现/消失时整体跳动）
            if (overLimit)
            {
                QingUI.Label(new Rect(inner.x, cur, inner.width, QingTheme.LabelH),
                    "QING_Settings_TraitWeight_Over100".Translate(), QingTheme.Warning);
            }
            cur += QingTheme.LabelH + QingTheme.GapM;

            // ── 每一档的滑块
            for (int i = slotMin; i <= slotMax; i++)
            {
                float probability = Settings.TraitProbabilities.TryGetValue(i, out float val) ? val : 0f;

                string slotLabel = GetSlotLabelText(i, probability);
                QingUI.Label(new Rect(inner.x, cur, inner.width, QingTheme.LabelH),
                    slotLabel, QingTheme.TextMain);
                cur += QingTheme.LabelH;

                Rect sliderRect = new(inner.x + QingTheme.GapS, cur,
                    Mathf.Max(0f, inner.width - QingTheme.GapS * 2f), QingTheme.SliderH);

                float sliderValue = QingUIControls.Slider(sliderRect, probability * 100f, 0f, 100f,
                    300 + i, QingTheme.AccentCyan, "QING_Settings_TraitWeight_Slot_Tooltip");
                Settings.TraitProbabilities[i] = sliderValue / 100f;
                // 总概率随滑块而变，缓存作废
                generalLastTotalRaw = -1f;

                cur += QingTheme.SliderH + QingTheme.GapM;
            }

            // ── 归一化
            if (QingUIControls.Button(new Rect(inner.x, cur, inner.width, QingTheme.RowH),
                    "QING_Settings_TraitWeight_Normalize".Translate(), primary: true,
                    tipKey: "QING_Settings_TraitWeight_Normalize_Tooltip"))
            {
                Settings.NormalizeProbabilities(Settings.TraitProbabilities);
                generalLastTotalRaw = -1f;
            }
            cur += QingTheme.RowH + QingTheme.GapM;

            // ── 重置
            if (QingUIControls.Button(new Rect(inner.x, cur, inner.width, QingTheme.RowH),
                    "QING_Settings_TraitWeight_Reset".Translate(),
                    tipKey: "QING_Settings_TraitWeight_Reset_Tooltip"))
            {
                Settings.TraitProbabilities.Clear();
                Settings.ChildrenTraitProbabilities.Clear();
                Settings.BabyTraitProbabilities.Clear();
                Settings.UpdateProbabilities();
                generalLastTotalRaw = -1f;
            }

            return totalH;
        }

        // ═══════════════════════════════════════════════════════════
        // 分组 5：Biotech 年龄分段（仅在 Biotech 加载时出现）
        // ═══════════════════════════════════════════════════════════

        private float GeneralBlockAgeBased(float x, float y, float width, bool draw)
        {
            // 行构成：婴儿开关 + (婴儿滑块) + 间隔 + 儿童开关 + (儿童滑块)
            float bodyH = QingTheme.RowH;
            if (Settings.NoTraitsForBabies) bodyH += QingTheme.GapS + QingTheme.SliderH;
            bodyH += QingTheme.GapL;
            bodyH += QingTheme.RowH;
            if (Settings.NoTraitsForChildren) bodyH += QingTheme.GapS + QingTheme.SliderH;

            float panelH = QingTheme.PanelPadY * 2f + bodyH;
            float totalH = QingTheme.TitleH + QingTheme.GapXS + panelH + QingTheme.SectionGap;

            if (!draw) return totalH;

            QingUI.SectionHeader(new Rect(x, y, width, QingTheme.TitleH),
                "QING_Settings_AgeBased_Title".Translate());

            Rect panel = new(x, y + QingTheme.TitleH + QingTheme.GapXS, width, panelH);
            QingUI.Card(panel, out Rect inner);

            float cur = inner.y;

            // ── 婴儿：启用后清空原版特性，按设定数量重新生成
            Rect babyRow = new(inner.x, cur, inner.width, QingTheme.RowH);
            GeneralCheckRow(babyRow, "QING_Settings_NoTraitsForBabies", ref Settings.NoTraitsForBabies,
                "QING_Settings_NoTraitsForBabies_Tooltip");
            cur += QingTheme.RowH;

            if (Settings.NoTraitsForBabies)
            {
                cur += QingTheme.GapS;
                Settings.BabyTraitsMin = DrawLabeledIntSlider(
                    new Rect(inner.x, cur, inner.width, QingTheme.SliderH),
                    "QING_Settings_BabyTraitsMin", Settings.BabyTraitsMin, 0f, 5f, QingTheme.Success, 1200,
                    "QING_Settings_BabyTraitsMin_Tooltip");
                cur += QingTheme.SliderH;
            }

            cur += QingTheme.GapL;

            // ── 儿童
            Rect childRow = new(inner.x, cur, inner.width, QingTheme.RowH);
            GeneralCheckRow(childRow, "QING_Settings_NoTraitsForChildren", ref Settings.NoTraitsForChildren,
                "QING_Settings_NoTraitsForChildren_Tooltip");
            cur += QingTheme.RowH;

            if (Settings.NoTraitsForChildren)
            {
                cur += QingTheme.GapS;
                Settings.ChildrenTraitsMin = DrawLabeledIntSlider(
                    new Rect(inner.x, cur, inner.width, QingTheme.SliderH),
                    "QING_Settings_ChildrenTraitsMin", Settings.ChildrenTraitsMin, 0f, 8f, QingTheme.Success, 1210,
                    "QING_Settings_ChildrenTraitsMin_Tooltip");
            }

            return totalH;
        }

        // ═══════════════════════════════════════════════════════════
        // 通用小控件
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 一行开关：自绘悬停底 + 左侧青条 + 自绘胶囊开关 + tooltip。
        ///
        /// 原版 Widgets.CheckboxLabeled 的 24×24 方框在深底面板上是一块亮斑，
        /// 换成本工程自绘的窄胶囊后，整行的视觉重心回到标签文字上。
        /// </summary>
        private static void GeneralCheckRow(Rect row, string labelKey, ref bool value, string tipKey = null)
        {
            QingUIControls.Toggle(row, labelKey.Translate(), ref value, tipKey);
        }

        /// <summary>
        /// 整数滑块行：左侧固定宽度标签 + 可拖动数值（着色）+ 右侧细轨道滑块。
        ///
        /// 数值从只读文本改成 <see cref="QingUIControls.DragNumber"/>：
        /// 滑块适合"大致拖到某档"，而要精确挪一格时，左右拖动那个数字比微调滑块准得多。
        /// </summary>
        /// <param name="dragId">
        /// 本行两个控件的拖拽标识基准，滑块用 dragId，数值用 dragId + 1。
        /// 同一页面内不得与其它行重复。
        /// </param>
        /// <param name="tipKey">悬停说明；数值控件与滑块共用，因为两者调的是同一个量</param>
        private static int DrawLabeledIntSlider(Rect row, string labelKey, int value,
            float min, float max, Color valueColor, int dragId, string tipKey = null)
        {
            const float labelW = 210f;
            const float valueW = 42f;

            // 窗口过窄时按比例收缩，避免滑块被挤成 0 宽
            float effectiveLabelW = Mathf.Min(labelW, row.width * 0.55f);

            QingUI.Label(new Rect(row.x, row.y, effectiveLabelW, row.height),
                labelKey.Translate(), QingTheme.TextMain);

            int newValue = QingUIControls.DragNumber(
                new Rect(row.x + effectiveLabelW, row.y, valueW, row.height),
                value, Mathf.RoundToInt(min), Mathf.RoundToInt(max), dragId + 1, valueColor, tipKey);

            float sliderX = row.x + effectiveLabelW + valueW + QingTheme.GapM;
            Rect sliderRect = new(sliderX, row.y, Mathf.Max(60f, row.xMax - sliderX), row.height);

            float v = QingUIControls.Slider(sliderRect, newValue, min, max, dragId, valueColor, tipKey);

            // 拖动数值控件时它自己已经改过值，滑块这一帧拿到的是同一个值，取整回写即可
            return Mathf.Clamp(Mathf.RoundToInt(v), Mathf.RoundToInt(min), Mathf.RoundToInt(max));
        }

        // ═══════════════════════════════════════════════════════════
        // 文本/数值工具（带缓存，避免每帧堆分配）
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 累加当前概率总和。
        /// 用 foreach 遍历 Dictionary：其枚举器是 struct，不产生 LINQ 的迭代器与 List 分配。
        /// （原实现 Values.Sum() 每帧都会分配一次）
        /// </summary>
        private static float SumProbabilities()
        {
            var dict = Settings.TraitProbabilities;
            if (dict == null) return 0f;

            float total = 0f;
            foreach (KeyValuePair<int, float> kv in dict)
            {
                total += kv.Value;
            }
            return total;
        }

        /// <summary>总概率文案缓存：数值未变时复用同一个字符串对象</summary>
        private string GetTotalProbabilityText(float rawTotal)
        {
            if (generalTotalText != null && Mathf.Abs(generalLastTotalRaw - rawTotal) < 0.0005f)
            {
                return generalTotalText;
            }

            generalTotalText = $"{"QING_Settings_TraitWeight_Total".Translate()}: {rawTotal:P2}";
            generalLastTotalRaw = rawTotal;
            return generalTotalText;
        }

        /// <summary>
        /// 单档概率行文案，按数值是否落在 0..1 内着色。
        /// 这里返回富文本而不是自己画两段字，是因为它要跟随 Label 的单行居中基线，
        /// 拆成两个 Label 反而会在不同字号下对不齐。
        /// </summary>
        private static string GetSlotLabelText(int slot, float probability)
        {
            string head = $"{slot} {"QING_Settings_TraitWeight_Traits".Translate()}: ";
            string pct = probability.ToString("P2");

            Color c = probability > 1f ? QingTheme.Danger : QingTheme.TextMain;
            string hex = ColorUtility.ToHtmlStringRGB(c);
            return $"{head}<color=#{hex}>{pct}</color>";
        }
    }
}
