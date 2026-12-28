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
        /// 绘制通用设置页面
        /// </summary>
        /// <param name="inRect">绘制区域</param>
        private void DoGeneralSettings(Rect inRect)
        {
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

            return y;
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
            // 等概率和自定义权重共用同一套豁免规则，始终在上下限下方显示。
            string rules = "QING_Settings_TraitWeight_Rules".Translate().ToString();
            float rulesH;
            using (QingUI.WithFont(GameFont.Small))
                rulesH = Text.CalcHeight(rules, Mathf.Max(1f, width - 2f * QingTheme.PanelPadX)) + QingTheme.GapS;
            float panelH = QingTheme.PanelPadY * 2f + QingTheme.SliderH * 2f + QingTheme.GapM * 2f + rulesH;
            float totalH = QingTheme.TitleH + QingTheme.GapXS + panelH + QingTheme.SectionGap;

            if (!draw) return totalH;

            QingUI.SectionHeader(new Rect(x, y, width, QingTheme.TitleH),
                "QING_Settings_TraitSlots_Title".Translate());

            Rect panel = new(x, y + QingTheme.TitleH + QingTheme.GapXS, width, panelH);
            QingUI.Card(panel, out Rect inner);

            float rowY = inner.y;

            Settings.minTraitSlots = DrawLabeledIntSlider(
                new Rect(inner.x, rowY, inner.width, QingTheme.SliderH),
                "QING_Settings_MinTraitSlots", Settings.minTraitSlots, 0f, 10f, QingTheme.Success, 1100,
                "QING_Settings_TraitWeight_MinTraitSlotsTip");
            rowY += QingTheme.SliderH + QingTheme.GapM;

            Settings.maxTraitSlots = DrawLabeledIntSlider(
                new Rect(inner.x, rowY, inner.width, QingTheme.SliderH),
                "QING_Settings_MaxTraitSlots", Settings.maxTraitSlots, 1f, 10f, QingTheme.Danger, 1110,
                "QING_Settings_TraitWeight_MaxTraitSlotsTip");

            // 保住原有约束：上限不得低于下限
            if (Settings.maxTraitSlots < Settings.minTraitSlots)
            {
                Settings.maxTraitSlots = Settings.minTraitSlots;
            }

            rowY += QingTheme.SliderH + QingTheme.GapM;
            QingUI.Label(new Rect(inner.x, rowY, inner.width, rulesH), rules, QingTheme.TextMain);

            return totalH;
        }

        // ═══════════════════════════════════════════════════════════
        // 分组 4：特性概率系统
        // ═══════════════════════════════════════════════════════════

        private float GeneralBlockTraitWeight(float x, float y, float width, bool draw)
        {
            bool enabled = Settings.EnableTraitWeightSystem;
            var range = Settings.AdultDistribution;
            int slotCount = range.Max - range.Min + 1;
            float bodyH = QingTheme.RowH + QingTheme.GapS;
            if (enabled)
            {
                bodyH += QingTheme.LabelH + QingTheme.GapM;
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
            GeneralCheckRow(enableRow, "QING_Settings_TraitWeight_Enable",
                ref Settings.EnableTraitWeightSystem, "QING_Settings_TraitWeight_CountTip");
            if (!enabled && Settings.EnableTraitWeightSystem) Settings.UpdateProbabilities();
            cur += QingTheme.RowH + QingTheme.GapS;

            if (!enabled)
            {
                QingUI.Label(new Rect(inner.x, cur, inner.width, QingTheme.LabelH),
                    "QING_Settings_TraitWeight_Off".Translate(), QingTheme.TextMuted);
                return totalH;
            }

            string summary = (range.Total > 0 ? "QING_Settings_TraitWeight_Mean" : "QING_Settings_TraitWeight_Uniform")
                .Translate(range.Mean.ToString("F2")).ToString();
            QingUI.Label(new Rect(inner.x, cur, inner.width, QingTheme.LabelH), summary,
                range.Total > 0 ? QingTheme.AccentCyan : QingTheme.Warning);
            cur += QingTheme.LabelH + QingTheme.GapM;

            for (int i = range.Min; i <= range.Max; i++)
            {
                float raw = range.Weight(i) * 100f;
                string slotLabel = "QING_Settings_TraitWeight_Preview".Translate(i, raw.ToString("F2"),
                    range.Chance(i).ToString("P2")).ToString();
                QingUI.Label(new Rect(inner.x, cur, inner.width, QingTheme.LabelH), slotLabel, QingTheme.TextMain);
                cur += QingTheme.LabelH;

                Rect sliderRect = new(inner.x + QingTheme.GapS, cur,
                    Mathf.Max(0f, inner.width - QingTheme.GapS * 2f), QingTheme.SliderH);

                float sliderValue = QingUIControls.Slider(sliderRect, raw, 0f, 100f,
                    300 + i, QingTheme.AccentCyan, "QING_Settings_TraitWeight_CountTip");
                if (sliderValue != raw) Settings.TraitProbabilities[i] = sliderValue / 100f;

                cur += QingTheme.SliderH + QingTheme.GapM;
            }

            // ── 归一化
            if (QingUIControls.Button(new Rect(inner.x, cur, inner.width, QingTheme.RowH),
                    "QING_Settings_TraitWeight_Scale".Translate(), primary: true,
                    tipKey: "QING_Settings_TraitWeight_VisibleTip"))
            {
                Settings.NormalizeProbabilities(Settings.TraitProbabilities);
            }
            cur += QingTheme.RowH + QingTheme.GapM;

            // ── 重置
            if (QingUIControls.Button(new Rect(inner.x, cur, inner.width, QingTheme.RowH),
                    "QING_Settings_TraitWeight_Reset".Translate(),
                    tipKey: "QING_Settings_TraitWeight_Reset_Tooltip"))
            {
                Settings.TraitProbabilities.Clear();
                Settings.UpdateProbabilities();
            }

            return totalH;
        }

        // ═══════════════════════════════════════════════════════════
        // 分组 5：Biotech 年龄分段（仅在 Biotech 加载时出现）
        // ═══════════════════════════════════════════════════════════

        private float GeneralBlockAgeBased(float x, float y, float width, bool draw)
        {
            // 行构成：婴儿开关 + (婴儿滑块) + 间隔 + 儿童开关 + (儿童滑块) + 间隔 + 成长排除阅历开关
            float bodyH = QingTheme.RowH;
            if (Settings.NoTraitsForBabies) bodyH += QingTheme.GapS + QingTheme.SliderH;
            bodyH += QingTheme.GapL;
            bodyH += QingTheme.RowH;
            if (Settings.NoTraitsForChildren) bodyH += QingTheme.GapS + QingTheme.SliderH;
            bodyH += QingTheme.GapL + QingTheme.RowH;

            float panelH = QingTheme.PanelPadY * 2f + bodyH;
            float totalH = QingTheme.TitleH + QingTheme.GapXS + panelH + QingTheme.SectionGap;

            if (!draw) return totalH;

            QingUI.SectionHeader(new Rect(x, y, width, QingTheme.TitleH),
                "QING_Settings_AgeBased_Title".Translate());

            Rect panel = new(x, y + QingTheme.TitleH + QingTheme.GapXS, width, panelH);
            QingUI.Card(panel, out Rect inner);

            float cur = inner.y;

            // ── 婴儿：启用后按固定目标增减，保留受保护特性。
            Rect babyRow = new(inner.x, cur, inner.width, QingTheme.RowH);
            GeneralCheckRow(babyRow, "QING_Settings_NoTraitsForBabies", ref Settings.NoTraitsForBabies,
                "QING_Settings_TraitWeight_YoungTip");
            cur += QingTheme.RowH;

            if (Settings.NoTraitsForBabies)
            {
                cur += QingTheme.GapS;
                Settings.BabyTraitsMin = DrawLabeledIntSlider(
                    new Rect(inner.x, cur, inner.width, QingTheme.SliderH),
                    "QING_Settings_BabyTraitsMin", Settings.BabyTraitsMin, 0f, 5f, QingTheme.Success, 1200,
                    "QING_Settings_TraitWeight_YoungTip");
                cur += QingTheme.SliderH;
            }

            cur += QingTheme.GapL;

            // ── 儿童
            Rect childRow = new(inner.x, cur, inner.width, QingTheme.RowH);
            GeneralCheckRow(childRow, "QING_Settings_NoTraitsForChildren", ref Settings.NoTraitsForChildren,
                "QING_Settings_TraitWeight_YoungTip");
            cur += QingTheme.RowH;

            if (Settings.NoTraitsForChildren)
            {
                cur += QingTheme.GapS;
                Settings.ChildrenTraitsMin = DrawLabeledIntSlider(
                    new Rect(inner.x, cur, inner.width, QingTheme.SliderH),
                    "QING_Settings_ChildrenTraitsMin", Settings.ChildrenTraitsMin, 0f, 8f, QingTheme.Success, 1210,
                    "QING_Settings_TraitWeight_YoungTip");
                cur += QingTheme.SliderH;
            }

            cur += QingTheme.GapL;

            // ── 儿童成长时刻排除「阅历」标签特性
            // 原版成长时刻的候选权重取 TraitDef 自身 commonality，不认本 Mod 的刷新率设置，
            // 所以「需要人生履历才成立」的特性会随机长到小孩身上。开这个就按标签剔掉。
            // 属于年龄分段规则而非界面显示，故放在这里而不是「其他 → UI 显示设置」。
            bool excludeExperience = Settings.ExcludeExperienceTraitsFromGrowth;
            GeneralCheckRow(new Rect(inner.x, cur, inner.width, QingTheme.RowH),
                "QING_Settings_AgeBased_ExcludeExperienceTraits",
                ref Settings.ExcludeExperienceTraitsFromGrowth,
                "QING_Settings_AgeBased_ExcludeExperienceTraits_Tooltip");
            if (Settings.ExcludeExperienceTraitsFromGrowth != excludeExperience)
            {
                WriteSettings();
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
    }
}
