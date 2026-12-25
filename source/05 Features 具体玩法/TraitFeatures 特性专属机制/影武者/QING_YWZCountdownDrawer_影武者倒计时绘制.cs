using System.Collections.Generic;
using System.Globalization;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    internal enum YWZCountdownKind : byte
    {
        Shadow,
        Field
    }

    internal struct YWZCountdownEntry
    {
        public IntVec3 Cell;
        public int RemainingTicks;
        public YWZCountdownKind Kind;
    }

    /// <summary>
    /// 影武者的世界内倒计时：虚影头顶显示剩余存续时间，静置力场期间在角色头顶显示剩余静置时间。
    /// 只在当前查看的地图上、真正的 OnGUI 阶段绘制（与 PawnMarkVisualDrawer 同一套定位方式）。
    /// 绘制器本身不保存任何玩法状态，状态仍在 GameComponent_QING_YWZManager 里；按需挂到地图上。
    /// </summary>
    internal class MapComponent_QING_YWZCountdownDrawer : MapComponent
    {
        private const float ShadowOffsetY = 28f;
        private const float FieldOffsetY = 44f;
        private const float CullMargin = 96f;

        private readonly List<YWZCountdownEntry> entries = new List<YWZCountdownEntry>();

        public MapComponent_QING_YWZCountdownDrawer(Map map) : base(map)
        {
        }

        public static void GetOrCreate(Map targetMap)
        {
            if (targetMap == null) return;
            if (targetMap.GetComponent<MapComponent_QING_YWZCountdownDrawer>() != null) return;
            targetMap.components.Add(new MapComponent_QING_YWZCountdownDrawer(targetMap));
        }

        public override void MapComponentOnGUI()
        {
            base.MapComponentOnGUI();
            if (map == null || map != Find.CurrentMap) return;
            if (Current.ProgramState != ProgramState.Playing || Find.Camera == null) return;

            GameComponent_QING_YWZManager manager = GameComponent_QING_YWZManager.Instance;
            if (manager == null) return;

            try
            {
                entries.Clear();
                manager.CollectCountdowns(map, GenTicks.TicksGame, entries);
                if (entries.Count == 0) return;

                float screenWidth = UI.screenWidth;
                float screenHeight = UI.screenHeight;
                for (int i = 0; i < entries.Count; i++)
                {
                    YWZCountdownEntry entry = entries[i];
                    if (entry.RemainingTicks <= 0 || !entry.Cell.InBounds(map)) continue;

                    Vector2 screenPos = GenMapUI.LabelDrawPosFor(entry.Cell);
                    screenPos.y -= entry.Kind == YWZCountdownKind.Shadow ? ShadowOffsetY : FieldOffsetY;
                    if (screenPos.x < -CullMargin || screenPos.x > screenWidth + CullMargin
                        || screenPos.y < -CullMargin || screenPos.y > screenHeight + CullMargin)
                    {
                        continue;
                    }

                    DrawCountdown(screenPos, entry);
                }
            }
            catch (System.Exception ex)
            {
                // 与项目的其它 OnGUI 绘制器一致：绘制栈里的异常绝不抛回 Unity。
                LogUtil.Error("影武者", "倒计时绘制出现异常：" + ex);
            }
        }

        private static void DrawCountdown(Vector2 screenPos, YWZCountdownEntry entry)
        {
            string text;
            if (entry.Kind == YWZCountdownKind.Shadow)
            {
                int seconds = Mathf.Max(1, (entry.RemainingTicks + 59) / 60);
                text = "QING_YWZ_Countdown_Shadow".Translate(seconds).ToString();
            }
            else
            {
                // 力场只有 5 秒，用 0.1 秒粒度显示，肉眼能看到数字持续往下走。
                int tenths = Mathf.Max(0, (entry.RemainingTicks + 5) / 6);
                string seconds = (tenths / 10f).ToString("0.0", CultureInfo.InvariantCulture);
                text = "QING_YWZ_Countdown_Field".Translate(seconds).ToString();
            }

            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;
            bool prevWrap = Text.WordWrap;
            Color prevColor = GUI.color;
            try
            {
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleCenter;
                Text.WordWrap = false;

                Vector2 size = Text.CalcSize(text);
                const float padX = 7f;
                const float padY = 3f;
                Rect rect = new Rect(
                    screenPos.x - size.x * 0.5f - padX,
                    screenPos.y - size.y * 0.5f - padY,
                    size.x + padX * 2f,
                    size.y + padY * 2f);

                Color borderColor;
                Color fillColor;
                Color textColor;
                if (entry.Kind == YWZCountdownKind.Shadow)
                {
                    borderColor = new Color(0.64f, 0.46f, 0.96f, 0.94f);
                    fillColor = new Color(0.10f, 0.055f, 0.18f, 0.86f);
                    textColor = new Color(0.88f, 0.80f, 1f, 1f);
                }
                else
                {
                    borderColor = new Color(0.88f, 0.72f, 1f, 0.98f);
                    fillColor = new Color(0.17f, 0.085f, 0.29f, 0.90f);
                    textColor = new Color(0.98f, 0.92f, 1f, 1f);
                }

                // 1 像素亮边 + 深色底 + 文字下投影，保证在亮色地板和暗夜里都能一眼读清。
                GUI.color = borderColor;
                GUI.DrawTexture(rect, BaseContent.WhiteTex);
                Rect inner = new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, rect.height - 2f);
                GUI.color = fillColor;
                GUI.DrawTexture(inner, BaseContent.WhiteTex);

                GUI.color = new Color(0f, 0f, 0f, 0.85f);
                Widgets.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), text);
                GUI.color = textColor;
                Widgets.Label(rect, text);
            }
            finally
            {
                Text.Font = prevFont;
                Text.Anchor = prevAnchor;
                Text.WordWrap = prevWrap;
                GUI.color = prevColor;
            }
        }
    }
}
