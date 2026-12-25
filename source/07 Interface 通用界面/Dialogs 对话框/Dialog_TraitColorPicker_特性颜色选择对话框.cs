using UnityEngine;
using Verse;
using Verse.Sound;
using RimWorld;
using System.Collections.Generic;

namespace QING_Traits
{
    /// <summary>
    /// 特性颜色选择器对话框 - UI优化版
    /// 继承自 Window_QingBase 轻量基类，标准窗口行为由基类统一处理
    /// </summary>
    public class Dialog_TraitColorPicker : Window_QingBase
    {
        private readonly TraitDef def;
        private readonly TraitDegreeData data;
        private readonly string key;
        private Color curColor;
        private Color originalXmlColor;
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

        public override Vector2 InitialSize => new(650f, 680f);

        public Dialog_TraitColorPicker(TraitDef def, TraitDegreeData data)
        {
            this.def = def;
            this.data = data;
            this.key = $"{def.defName}_{data.degree}";

            string rawLabel = data.label ?? def.label;
            originalXmlColor = ColorUtil.ExtractColorFromRichText(rawLabel, Color.white);

            if (!Qing_Mod.Settings.CustomTraitColors.TryGetValue(key, out curColor))
                curColor = originalXmlColor;

            this.closeOnClickedOutside = true;
            this.absorbInputAroundWindow = true;
            this.doCloseButton = false;

            this.newPresetName = "QING_ColorPicker_DefaultPresetName".Translate();
        }

        public override void DoWindowContents(Rect inRect)
        {
            float curY = 0f;
            string plainLabel = (data.label ?? def.label).StripTags();

            Text.Font = GameFont.Medium;
            Rect titleRect = new(0, curY, inRect.width, 35f);
            Widgets.Label(titleRect, "QING_ColorPicker_Title".Translate(plainLabel));

            curY += 35f;
            Widgets.DrawLineHorizontal(0, curY, inRect.width);
            curY += Spacing;

            float colorPickerHeight = 320f;
            Rect controlRect = new(0, curY, inRect.width, colorPickerHeight);

            QingColorUIUtility.DrawColorControlGroup(controlRect, ref curColor, ref hsvDragging, ref textfieldBuffers, ref textfieldColorBuffer, previousFocusedControlName);

            curY += colorPickerHeight + Spacing;

            float previewHeight = 100f;
            Rect previewRect = new(Margin, curY, inRect.width - (Margin * 2), previewHeight);

            Widgets.DrawBoxSolid(previewRect, new Color(0.1f, 0.1f, 0.1f, 0.5f));
            Widgets.DrawMenuSection(previewRect);

            Rect previewLabelRect = new(previewRect.x + 10f, previewRect.y + 8f, previewRect.width - 20f, 24f);
            GUI.color = Color.gray;
            Text.Font = GameFont.Tiny;
            Widgets.Label(previewLabelRect, "QING_ColorPicker_Preview".Translate());
            GUI.color = Color.white;

            Rect previewTextRect = previewRect.ContractedBy(10f);
            Text.Anchor = TextAnchor.MiddleCenter;
            Text.Font = GameFont.Medium;
            string previewText = plainLabel.Colorize(curColor);
            Widgets.Label(previewTextRect, "<size=30><b>" + previewText + "</b></size>");

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;

            curY += previewHeight + Spacing;

            float presetRowHeight = 30f;
            Rect presetRect = new(Margin, curY, inRect.width - (Margin * 2), presetRowHeight);

            float inputWidth = 180f;
            float saveBtnWidth = 100f;
            float loadBtnWidth = 120f;

            newPresetName = Widgets.TextField(new Rect(presetRect.x, presetRect.y, inputWidth, presetRowHeight), newPresetName);

            if (Widgets.ButtonText(new Rect(presetRect.x + inputWidth + 5f, presetRect.y, saveBtnWidth, presetRowHeight), "QING_ColorPicker_SavePreset".Translate()))
            {
                if (!newPresetName.NullOrEmpty())
                {
                    Qing_Mod.Settings.ColorPresets.Add(new Qing_ModSettings.ColorPreset { name = newPresetName, color = curColor });
                    Qing_Mod.Settings.Write();
                    Messages.Message("QING_ColorPicker_Msg_PresetSaved".Translate(newPresetName), MessageTypeDefOf.PositiveEvent);
                }
            }

            if (Widgets.ButtonText(new Rect(presetRect.xMax - loadBtnWidth, presetRect.y, loadBtnWidth, presetRowHeight), "QING_ColorPicker_LoadPreset".Translate()))
            {
                Find.WindowStack.Add(new Dialog_ColorPresetList((selectedColor) =>
                {
                    curColor = selectedColor;
                    textfieldBuffers = new string[6];
                }));
            }

            float footerY = inRect.height - FooterHeight;
            float btnW = 150f;
            float twoBtnTotalWidth = btnW * 2 + 15f;

            // Reset (左中) — 重置为XML原始颜色
            if (Widgets.ButtonText(new Rect((inRect.width - twoBtnTotalWidth) / 2f, footerY, btnW, FooterHeight), "Reset".Translate()))
            {
                curColor = originalXmlColor;
                textfieldBuffers = new string[6];
                textfieldColorBuffer = originalXmlColor;
                SoundStarter.PlayOneShotOnCamera(SoundDefOf.Click, null);
            }

            // Accept (右中) — 保存颜色并关闭
            if (Widgets.ButtonText(new Rect((inRect.width + 15f) / 2f, footerY, btnW, FooterHeight), "Accept".Translate()))
            {
                Qing_Mod.Settings.CustomTraitColors[key] = curColor;
                Qing_PatchManager.TraitDegreeData_LabelCap_Patch.ClearColorCache();
                // 立即应用颜色设置到 degreeData.label，确保游戏内即时生效
                Qing_Mod.Settings.ApplyColorSettings();
                Qing_Mod.Settings.Write();
                Close();
            }

            if (Event.current.type == EventType.Layout)
            {
                previousFocusedControlName = GUI.GetNameOfFocusedControl();
            }
        }
    }
}
