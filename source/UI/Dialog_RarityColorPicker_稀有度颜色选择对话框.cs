using UnityEngine;
using Verse;
using Verse.Sound;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 稀有度颜色选择器对话框
    /// </summary>
    public class Dialog_RarityColorPicker : Window
    {
        private readonly TraitRaritySystem.RarityType rarityType;
        private Color curColor;
        private Color originalColor;
        private bool hsvDragging;
        private string[] textfieldBuffers = new string[6];
        private Color textfieldColorBuffer;
        private string previousFocusedControlName;

        private readonly System.Action<Color> onColorSelected;

        private new const float Margin = 10f;
        private const float Spacing = 12f;
        private const float FooterHeight = 40f;
        private const float ButtonHeight = 30f;

        public override Vector2 InitialSize => new(650f, 680f);

        public Dialog_RarityColorPicker(TraitRaritySystem.RarityType rarityType, Color currentColor, System.Action<Color> onColorSelected)
        {
            this.rarityType = rarityType;
            this.curColor = currentColor;
            this.originalColor = currentColor;
            this.onColorSelected = onColorSelected;

            this.forcePause = true;
            this.absorbInputAroundWindow = true;
            this.closeOnClickedOutside = true;
            this.doCloseX = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            float curY = 0f;

            // 获取稀有度定义
            var rarityDef = TraitRaritySystem.TraitRarityDefCache.GetRarityDef(rarityType);
            string rarityLabel = rarityDef?.label ?? rarityType.ToString();

            // 标题区域
            Text.Font = GameFont.Medium;
            Rect titleRect = new(0, curY, inRect.width, 35f);
            Widgets.Label(titleRect, "QING_RarityColorPicker_Title".Translate(rarityLabel));

            curY += 35f;
            Widgets.DrawLineHorizontal(0, curY, inRect.width);
            curY += Spacing;

            // 颜色选择控件组
            float colorPickerHeight = 320f;
            Rect controlRect = new(0, curY, inRect.width, colorPickerHeight);

            QingColorUIUtility.DrawColorControlGroup(controlRect, ref curColor, ref hsvDragging, ref textfieldBuffers, ref textfieldColorBuffer, previousFocusedControlName);

            curY += colorPickerHeight + Spacing;

            // 实时效果预览区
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
            string previewText = rarityLabel.Colorize(curColor);
            Widgets.Label(previewTextRect, "<size=30><b>" + previewText + "</b></size>");

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;

            curY += previewHeight + Spacing;

            // 底部功能按钮
            float footerY = inRect.height - FooterHeight;
            float btnW = 150f;

            if (Widgets.ButtonText(new Rect(0, footerY, btnW, FooterHeight), "Cancel".Translate()))
            {
                Close();
            }

            if (Widgets.ButtonText(new Rect((inRect.width - btnW) / 2f, footerY, btnW, FooterHeight), "Reset".Translate()))
            {
                curColor = originalColor;
                textfieldBuffers = new string[6];
                textfieldColorBuffer = originalColor;
                SoundStarter.PlayOneShotOnCamera(SoundDefOf.Click, null);
            }

            if (Widgets.ButtonText(new Rect(inRect.width - btnW, footerY, btnW, FooterHeight), "Accept".Translate()))
            {
                onColorSelected?.Invoke(curColor);
                Close();
            }

            if (Event.current.type == EventType.Layout)
            {
                previousFocusedControlName = GUI.GetNameOfFocusedControl();
            }
        }
    }
}
