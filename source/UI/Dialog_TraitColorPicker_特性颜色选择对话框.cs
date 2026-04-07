using UnityEngine;
using Verse;
using Verse.Sound;
using RimWorld;
using System.Collections.Generic;

namespace QING_Traits
{
    /// <summary>
    /// 特性颜色选择器对话框 - UI优化版
    /// </summary>
    public class Dialog_TraitColorPicker : Window
    {
        private readonly TraitDef def;
        private readonly TraitDegreeData data;
        private readonly string key;
        private Color curColor;
        private Color originalXmlColor; // 记录 XML 定义的原始颜色
        private bool hsvDragging;
        private string[] textfieldBuffers = new string[6];
        private Color textfieldColorBuffer;
        private string previousFocusedControlName;

        private string newPresetName;

        // UI 布局常量
        private new const float Margin = 10f;
        private const float Spacing = 12f;
        private const float FooterHeight = 40f;
        private const float ButtonHeight = 30f;

        public override Vector2 InitialSize => new(650f, 680f); //稍微加高一点以保证宽裕

        public Dialog_TraitColorPicker(TraitDef def, TraitDegreeData data)
        {
            this.def = def;
            this.data = data;
            this.key = $"{def.defName}_{data.degree}";

            // 1. 识别 XML 原始颜色
            string rawLabel = data.label ?? def.label;
            originalXmlColor = ColorUtil.ExtractColorFromRichText(rawLabel, Color.white);

            // 2. 初始值：如果有自定义则用自定义，否则用原始颜色
            if (!Qing_Mod.Settings.CustomTraitColors.TryGetValue(key, out curColor))
                curColor = originalXmlColor;

            this.forcePause = true;
            this.absorbInputAroundWindow = true;
            this.closeOnClickedOutside = true;
            this.doCloseX = true; // 添加右上角关闭按钮

            this.newPresetName = "QING_ColorPicker_DefaultPresetName".Translate();
        }

        public override void DoWindowContents(Rect inRect)
        {
            // 初始化布局游标
            float curY = 0f;
            string plainLabel = (data.label ?? def.label).StripTags();

            // ---------------------------------------------------------
            // 1. 标题区域
            // ---------------------------------------------------------
            Text.Font = GameFont.Medium;
            Rect titleRect = new(0, curY, inRect.width, 35f);
            Widgets.Label(titleRect, "QING_ColorPicker_Title".Translate(plainLabel));

            curY += 35f;
            Widgets.DrawLineHorizontal(0, curY, inRect.width);
            curY += Spacing; // 增加一点间距

            // ---------------------------------------------------------
            // 2. 颜色选择控件组
            // ---------------------------------------------------------
            // 假设 QingColorUIUtility 占据 320 高度，这里预留空间
            float colorPickerHeight = 320f;
            Rect controlRect = new(0, curY, inRect.width, colorPickerHeight);

            // 调用原有的绘制逻辑
            QingColorUIUtility.DrawColorControlGroup(controlRect, ref curColor, ref hsvDragging, ref textfieldBuffers, ref textfieldColorBuffer, previousFocusedControlName);

            curY += colorPickerHeight + Spacing;

            // ---------------------------------------------------------
            // 3. 实时效果预览区 (视觉优化)
            // ---------------------------------------------------------
            float previewHeight = 100f;
            Rect previewRect = new(Margin, curY, inRect.width - (Margin * 2), previewHeight);

            // 绘制一个深色背景框，突出预览文字
            Widgets.DrawBoxSolid(previewRect, new Color(0.1f, 0.1f, 0.1f, 0.5f));
            Widgets.DrawMenuSection(previewRect); // 叠加标准的菜单边框样式

            // 预览标题
            Rect previewLabelRect = new(previewRect.x + 10f, previewRect.y + 8f, previewRect.width - 20f, 24f);
            GUI.color = Color.gray;
            Text.Font = GameFont.Tiny;
            Widgets.Label(previewLabelRect, "QING_ColorPicker_Preview".Translate());
            GUI.color = Color.white;

            // 预览内容 (居中显示)
            Rect previewTextRect = previewRect.ContractedBy(10f);
            Text.Anchor = TextAnchor.MiddleCenter;
            Text.Font = GameFont.Medium;
            string previewText = plainLabel.Colorize(curColor);
            // 稍微放大字体，看的更清楚
            Widgets.Label(previewTextRect, "<size=30><b>" + previewText + "</b></size>");

            // 还原文本设置
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;

            curY += previewHeight + Spacing;

            // ---------------------------------------------------------
            // 4. 预设操作区 (布局优化)
            // ---------------------------------------------------------
            float presetRowHeight = 30f;
            Rect presetRect = new(Margin, curY, inRect.width - (Margin * 2), presetRowHeight);

            // 左侧：输入框 + 保存按钮
            float inputWidth = 180f;
            float saveBtnWidth = 100f;
            float loadBtnWidth = 120f;

            // 绘制输入框
            newPresetName = Widgets.TextField(new Rect(presetRect.x, presetRect.y, inputWidth, presetRowHeight), newPresetName);

            // 绘制保存按钮 (紧跟输入框)
            if (Widgets.ButtonText(new Rect(presetRect.x + inputWidth + 5f, presetRect.y, saveBtnWidth, presetRowHeight), "QING_ColorPicker_SavePreset".Translate()))
            {
                if (!newPresetName.NullOrEmpty())
                {
                    Qing_Mod.Settings.ColorPresets.Add(new Qing_ModSettings.ColorPreset { name = newPresetName, color = curColor });
                    Qing_Mod.Settings.Write();
                    Messages.Message("QING_ColorPicker_Msg_PresetSaved".Translate(newPresetName), MessageTypeDefOf.PositiveEvent);
                }
            }

            // 右侧：加载按钮 (靠右对齐)
            if (Widgets.ButtonText(new Rect(presetRect.xMax - loadBtnWidth, presetRect.y, loadBtnWidth, presetRowHeight), "QING_ColorPicker_LoadPreset".Translate()))
            {
                Find.WindowStack.Add(new Dialog_ColorPresetList((selectedColor) =>
                {
                    curColor = selectedColor;
                    textfieldBuffers = new string[6]; // 同步缓冲区
                }));
            }

            // ---------------------------------------------------------
            // 5. 底部功能按钮 (对齐优化)
            // ---------------------------------------------------------
            // 计算底部区域位置
            float footerY = inRect.height - FooterHeight;
            float btnW = 150f;

            // Cancel (左下)
            if (Widgets.ButtonText(new Rect(0, footerY, btnW, FooterHeight), "Cancel".Translate()))
            {
                Close();
            }

            // Reset (中下)
            if (Widgets.ButtonText(new Rect((inRect.width - btnW) / 2f, footerY, btnW, FooterHeight), "Reset".Translate()))
            {
                curColor = originalXmlColor;
                textfieldBuffers = new string[6];
                textfieldColorBuffer = originalXmlColor;
                // 可选：播放一个小音效提示重置成功
                SoundStarter.PlayOneShotOnCamera(SoundDefOf.Click, null);
            }

            // Accept (右下)
            if (Widgets.ButtonText(new Rect(inRect.width - btnW, footerY, btnW, FooterHeight), "Accept".Translate()))
            {
                Qing_Mod.Settings.CustomTraitColors[key] = curColor;
                // 清除特性标签颜色缓存，确保颜色变更能立即反映到UI中
                Qing_PatchManager.TraitDegreeData_LabelCap_Patch.ClearColorCache();
                Qing_Mod.Settings.Write();
                Close();
            }

            // ---------------------------------------------------------
            // 杂项处理
            // ---------------------------------------------------------
            if (Event.current.type == EventType.Layout)
            {
                previousFocusedControlName = GUI.GetNameOfFocusedControl();
            }
        }
    }
}