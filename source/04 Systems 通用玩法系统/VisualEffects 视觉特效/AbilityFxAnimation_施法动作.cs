#nullable enable
using System;
using Verse;

namespace QING_Traits;

/// <summary>只借用空闲的角色动画通道。Def、渲染器和开始刻必须同时匹配才能停止。</summary>
internal struct AbilityFxAnimation
{
    private PawnRenderer? owner;
    private AnimationDef? animation;
    private int started;

    internal readonly bool Active => owner != null;

    internal void Start(in AbilityFxContext context, AnimationDef? def)
    {
        if (def == null || def.durationTicks <= 0 || !AbilityFxQuality.Current.Animations ||
            !context.Valid || context.Map != Find.CurrentMap) return;
        try
        {
            var renderer = context.Caster.Drawer?.renderer;
            if (renderer?.renderTree == null || renderer.HasAnimation) return;
            renderer.SetAnimation(def);
            owner = renderer;
            animation = def;
            started = renderer.renderTree.animationStartTick;
        }
        catch (Exception e)
        {
            Log.WarningOnce("[QING] 跳过施法动作：" + e.Message, 1904571);
        }
    }

    internal void Stop()
    {
        var renderer = owner;
        if (renderer == null) return;
        owner = null;
        try
        {
            if (renderer.renderTree != null && renderer.CurAnimation == animation &&
                renderer.renderTree.animationStartTick == started)
                renderer.SetAnimation(null);
        }
        catch (Exception e)
        {
            Log.WarningOnce("[QING] 无法结束施法动作：" + e.Message, 1904572);
        }
        finally { animation = null; }
    }
}
