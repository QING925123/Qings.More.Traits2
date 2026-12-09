using UnityEngine;
using Verse;
using Verse.Sound;
using RimWorld;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace QING_Traits
{
    /// <summary>
    /// 颜色预设管理弹窗 - 优化版
    /// 继承自 Window_QingBase 轻量基类，标准窗口行为由基类统一处理
    /// </summary>
    public class Dialog_ColorPresetList : Window_QingBase
    {
        private readonly List<Qing_ModSettings.ColorPreset> presets;
        private readonly System.Action<Color> onSelected;

        // UI 常量
        private const float RowHeight = 32f;
        private const float IconSize = 24f;
        private new const float Margin = 6f;

        public override Vector2 InitialSize => new(400f, 520f);

        public Dialog_ColorPresetList(System.Action<Color> onSelected)
        {
            this.presets = Qing_Mod.Settings.ColorPresets;
            this.onSelected = onSelected;
            this.closeOnClickedOutside = true;
            this.absorbInputAroundWindow = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Rect titleRect = new(0, 0, inRect.width, 35f);
            Widgets.Label(titleRect, "QING_ColorPicker_PresetsTitle".Translate());

            Text.Font = GameFont.Small;
            Widgets.DrawLineHorizontal(0, 38f, inRect.width);

            Rect outRect = new(0, 50f, inRect.width, inRect.height - 100f);
            Rect viewRect = new(0, 0, outRect.width - 16f, presets.Count * RowHeight);

            Widgets.DrawMenuSection(outRect);

            Widgets.BeginScrollView(outRect, ref scrollPosition, viewRect);

            if (presets.Count > 0)
            {
                for (int i = 0; i < presets.Count; i++)
                {
                    var preset = presets[i];
                    Rect rowRect = new(0, i * RowHeight, viewRect.width, RowHeight);

                    if (i % 2 == 1) Widgets.DrawAltRect(rowRect);
                    Widgets.DrawHighlightIfMouseover(rowRect);

                    float colorBoxSize = RowHeight - 10f;
                    Rect colorRect = new(rowRect.x + Margin, rowRect.y + 5f, colorBoxSize, colorBoxSize);
                    Widgets.DrawBoxSolid(colorRect, preset.color);
                    GUI.color = new Color(0.6f, 0.6f, 0.6f, 1f);
                    Widgets.DrawBox(colorRect);
                    GUI.color = Color.white;

                    Rect delRect = new(rowRect.width - IconSize - Margin, rowRect.y + (RowHeight - IconSize) / 2f, IconSize, IconSize);
                    if (Widgets.ButtonImage(delRect, Widgets.CheckboxOffTex, Color.white, GenUI.MouseoverColor))
                    {
                        presets.RemoveAt(i);
                        Qing_Mod.Settings.Write();
                        SoundStarter.PlayOneShotOnCamera(SoundDefOf.Click, null);
                        break;
                    }

                    Rect clickRect = new(rowRect.x, rowRect.y, rowRect.width - IconSize - Margin * 2, RowHeight);
                    if (Widgets.ButtonInvisible(clickRect))
                    {
                        onSelected?.Invoke(preset.color);
                        SoundStarter.PlayOneShotOnCamera(SoundDefOf.Click, null);
                        Close();
                    }

                    Rect textRect = new(colorRect.xMax + Margin, rowRect.y, clickRect.width - colorRect.width - Margin * 2, RowHeight);
                    Text.Anchor = TextAnchor.MiddleLeft;
                    Widgets.Label(textRect, preset.name);
                    Text.Anchor = TextAnchor.UpperLeft;
                }
            }
            else
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = Color.gray;
                Widgets.Label(viewRect.height < outRect.height ? new Rect(0, 0, outRect.width, outRect.height) : viewRect,
                    "(" + "QING_ColorPicker_NoPresets".Translate() + ")");
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
            }

            Widgets.EndScrollView();

            float btnWidth = 120f;
            if (Widgets.ButtonText(new Rect((inRect.width - btnWidth) / 2f, inRect.height - 40f, btnWidth, 35f), "Close".Translate()))
            {
                Close();
            }
        }
    }

    /// <summary>
    /// 颜色工具扩展类
    /// </summary>
    internal static class ColorUtil
    {
        private static readonly Regex ColorTagRegex = new(@"<color=#([A-Fa-f0-9]{6})>", RegexOptions.Compiled);

        /// <summary>
        /// 从富文本标签（如 &lt;color=#RRGGBB&gt;）中提取颜色
        /// </summary>
        public static Color ExtractColorFromRichText(string text, Color defaultColor)
        {
            if (string.IsNullOrEmpty(text)) return defaultColor;

            Match match = ColorTagRegex.Match(text);
            if (match.Success)
            {
                if (ColorUtility.TryParseHtmlString("#" + match.Groups[1].Value, out Color result))
                {
                    return result;
                }
            }
            return defaultColor;
        }
    }
}
