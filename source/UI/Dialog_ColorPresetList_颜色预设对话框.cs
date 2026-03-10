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
    /// </summary>
    public class Dialog_ColorPresetList : Window
    {
        private readonly List<Qing_ModSettings.ColorPreset> presets;
        private Vector2 scrollPos;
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
            this.doCloseX = true;
            this.closeOnClickedOutside = true;
            this.absorbInputAroundWindow = true;
            this.forcePause = true; // 既然是弹窗，建议暂停游戏
        }

        public override void DoWindowContents(Rect inRect)
        {
            // 1. 标题区
            Text.Font = GameFont.Medium;
            Rect titleRect = new(0, 0, inRect.width, 35f);
            Widgets.Label(titleRect, "QING_ColorPicker_PresetsTitle".Translate());

            Text.Font = GameFont.Small;
            Widgets.DrawLineHorizontal(0, 38f, inRect.width);

            // 2. 列表容器区
            Rect outRect = new(0, 50f, inRect.width, inRect.height - 100f);
            Rect viewRect = new(0, 0, outRect.width - 16f, presets.Count * RowHeight);

            // 绘制列表背景框，看起来更专业
            Widgets.DrawMenuSection(outRect);

            // 开始滚动视图
            Widgets.BeginScrollView(outRect, ref scrollPos, viewRect);

            if (presets.Count > 0)
            {
                for (int i = 0; i < presets.Count; i++)
                {
                    var preset = presets[i];
                    Rect rowRect = new(0, i * RowHeight, viewRect.width, RowHeight);

                    // 绘制交替背景色和鼠标悬停高亮
                    if (i % 2 == 1) Widgets.DrawAltRect(rowRect);
                    Widgets.DrawHighlightIfMouseover(rowRect);

                    // --- 颜色预览块 ---
                    // 垂直居中计算
                    float colorBoxSize = RowHeight - 10f;
                    Rect colorRect = new(rowRect.x + Margin, rowRect.y + 5f, colorBoxSize, colorBoxSize);
                    Widgets.DrawBoxSolid(colorRect, preset.color);
                    GUI.color = new Color(0.6f, 0.6f, 0.6f, 1f); // 边框颜色稍淡
                    Widgets.DrawBox(colorRect);
                    GUI.color = Color.white;

                    // --- 删除按钮 (使用原版图标) ---
                    Rect delRect = new(rowRect.width - IconSize - Margin, rowRect.y + (RowHeight - IconSize) / 2f, IconSize, IconSize);
                    if (Widgets.ButtonImage(delRect, Widgets.CheckboxOffTex, Color.white, GenUI.MouseoverColor))
                    {
                        presets.RemoveAt(i);
                        Qing_Mod.Settings.Write();
                        // 播放删除音效
                        SoundStarter.PlayOneShotOnCamera(SoundDefOf.Click, null);
                        break;
                    }

                    // --- 选择区域 (整行点击，除了删除按钮) ---
                    Rect clickRect = new(rowRect.x, rowRect.y, rowRect.width - IconSize - Margin * 2, RowHeight);
                    if (Widgets.ButtonInvisible(clickRect))
                    {
                        onSelected?.Invoke(preset.color);
                        SoundStarter.PlayOneShotOnCamera(SoundDefOf.Click, null);
                        Close();
                    }

                    // --- 名称标签 ---
                    Rect textRect = new(colorRect.xMax + Margin, rowRect.y, clickRect.width - colorRect.width - Margin * 2, RowHeight);
                    Text.Anchor = TextAnchor.MiddleLeft;
                    Widgets.Label(textRect, preset.name);
                    Text.Anchor = TextAnchor.UpperLeft;
                }
            }
            else
            {
                // 空列表提示
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = Color.gray;
                Widgets.Label(viewRect.height < outRect.height ? new Rect(0, 0, outRect.width, outRect.height) : viewRect,
                    "(" + "QING_ColorPicker_NoPresets".Translate() + ")");
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
            }

            Widgets.EndScrollView();

            // 3. 底部关闭按钮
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
    public static class ColorUtil
    {
        // 将 Regex 缓存为静态只读，避免每次调用都重新编译，提高微乎其微的性能
        private static readonly Regex ColorTagRegex = new(@"<color=#([A-Fa-f0-9]{6})>", RegexOptions.Compiled);

        /// <summary>
        /// 从富文本标签（如 <color=#RRGGBB>）中提取颜色
        /// </summary>
        public static Color ExtractColorFromRichText(string text, Color defaultColor)
        {
            if (string.IsNullOrEmpty(text)) return defaultColor;

            Match match = ColorTagRegex.Match(text);
            if (match.Success)
            {
                // 使用 TryParseHtmlString 解析更稳健
                if (ColorUtility.TryParseHtmlString("#" + match.Groups[1].Value, out Color result))
                {
                    return result;
                }
            }
            return defaultColor;
        }
    }
}