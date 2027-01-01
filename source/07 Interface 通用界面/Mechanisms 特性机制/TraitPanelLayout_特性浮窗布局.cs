#nullable enable
using System;

namespace QING_Traits;

/// <summary>按 UI 逻辑宽度决定并排或页签。原版提示始终由 ActiveTip 单独绘制。</summary>
internal readonly record struct TraitPanelLayout(float Main, float Social, bool Tabs)
{
    internal const float Gap = 10f;
    internal float Width => Tabs || Main == 0 || Social == 0 ? Math.Max(Main, Social) : Main + Gap + Social;

    internal static TraitPanelLayout Fit(float available, bool mechanics, bool social)
    {
        float space = Math.Max(200f, available);
        float main = Math.Min(418f, space);
        if (!social) return new(main, 0, false);
        if (!mechanics) return new(0, Math.Min(340f, space), false);
        if (space < 330f + Gap + 300f) return new(main, main, true);
        float third = Math.Clamp(space - Gap - 418f, 300f, 340f);
        return new(Math.Min(space - Gap - third, 418f), third, false);
    }
}
