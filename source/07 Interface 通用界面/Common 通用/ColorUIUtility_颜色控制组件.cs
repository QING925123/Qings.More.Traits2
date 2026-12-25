using UnityEngine;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 颜色控制组组件 - 增加亮度滑动条版
    /// </summary>
    internal static class QingColorUIUtility
    {
        private const int ContextHash = 195906069;

        /// <summary>
        /// 在指定区域绘制颜色控制组
        /// </summary>
        public static void DrawColorControlGroup(Rect rect, ref Color color, ref bool hsvDragging, ref string[] buffers, ref Color colorBuffer, string previousFocusedControlName)
        {
            // 1. 输入框区域 (右侧)
            float inputWidth = 140f;
            float inputX = rect.xMax - inputWidth - 20f;

            Rect aggregatorStartRect = new(inputX, rect.y + 10f, inputWidth, 0f);
            RectAggregator aggregator = new(aggregatorStartRect, ContextHash);

            // 执行输入框逻辑 (RGB + HSV)
            // 依然保留文本输入以便精确控制，但重点转向下方的滑动条
            Widgets.ColorTextfields(ref aggregator, ref color, ref buffers, ref colorBuffer, previousFocusedControlName, "colorFields", Widgets.ColorComponents.All, Widgets.ColorComponents.All);

            // 2. 色轮区域 (左侧)
            float maxWheelSize = Mathf.Min(rect.height - 40f, inputX - rect.x - 40f); // 预留高度给滑动条
            float wheelSize = Mathf.Min(maxWheelSize, 250f);

            Rect wheelRect = new(rect.x + 20f, rect.y, wheelSize, wheelSize);
            Widgets.DrawMenuSection(wheelRect.ExpandedBy(4f));
            Widgets.HSVColorWheel(wheelRect, ref color, ref hsvDragging);

            // 3. 亮度滑动条 (色轮下方) - 再次下移以腾出空间
            Rect sliderRect = new(wheelRect.x, wheelRect.yMax + 50f, wheelRect.width, 24f);

            // 计算当前 HSV
            Color.RGBToHSV(color, out float h, out float s, out float v);

            // 绘制标签
            Text.Font = GameFont.Tiny;
            GUI.color = Color.gray;
            Widgets.Label(new Rect(sliderRect.x, sliderRect.y - 18f, 100f, 18f), "QING_ColorPicker_Brightness".Translate());
            GUI.color = Color.white;
            Text.Font = GameFont.Small;

            // 绘制滑动条控制 V 值
            float newV = Widgets.HorizontalSlider(sliderRect, v, 0f, 1f, false, null, null, null, -1f);
            if (newV != v)
            {
                color = Color.HSVToRGB(h, s, newV);
                // 强制同步缓冲区，防止文本框数值不更新
                colorBuffer = color;
            }
        }
    }
}
