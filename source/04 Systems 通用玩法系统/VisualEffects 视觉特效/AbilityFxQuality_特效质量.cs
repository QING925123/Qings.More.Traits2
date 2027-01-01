#nullable enable
using System;

namespace QING_Traits;

/// <summary>每轮绘制只读取一次配置。基础范围、目标、方向和原版 Fleck 不消耗装饰预算。</summary>
internal readonly struct AbilityFxQuality
{
    internal readonly int Level;
    internal readonly bool Advanced;
    internal bool Animations => Advanced && Level > 0;
    internal int Ghosts => !Advanced ? 0 : Level == 0 ? 1 : 3;

    internal AbilityFxQuality(int level, bool advanced)
    {
        Level = Normalize(level);
        Advanced = advanced;
    }

    internal static int Normalize(int level) => level is >= 0 and <= 3 ? level : 1;

    internal static AbilityFxQuality Current
    {
        get
        {
            var settings = Qing_Mod.Settings;
            return settings == null ? new(1, true) :
                new(settings.FxQuality, settings.ShowAllFx && settings.AdvancedFx);
        }
    }

    // 标准档保持原有死亡图层数量。技能模板以高档为设计数量，单层最多 96 枚。
    internal int Particles(int count, bool legacy)
    {
        if (!Advanced || count <= 0) return 0;
        int quarters = Level switch { 0 => 1, 1 => legacy ? 4 : 2, 2 => legacy ? 5 : 4, _ => 6 };
        return (Math.Min(count, 64) * quarters + 3) / 4;
    }

    internal int TemplateBudget => !Advanced ? 0 : Level switch
    {
        0 => 256, 1 => 512, 2 => 1024, _ => 1536
    };
}
