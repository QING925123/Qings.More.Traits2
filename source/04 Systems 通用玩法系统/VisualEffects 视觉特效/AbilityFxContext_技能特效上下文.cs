#nullable enable
using RimWorld;
using Verse;

namespace QING_Traits;

/// <summary>捕获本次播放的目标。跨图或目标离场后不能在旧地图继续发射粒子。</summary>
internal readonly record struct AbilityFxContext(Ability Ability, Pawn Caster, Map Map, LocalTargetInfo Target)
{
    internal bool Valid => Caster.Spawned && Caster.Map == Map && !Caster.Dead &&
        (Target.Thing is not { } thing || (thing.Spawned && thing.Map == Map));

    internal void Emit(QingCastCue cue, int beat, float progress, float size = 1f)
    {
        if (size > 0f) cue.Emit(Caster, Target, beat, progress, size);
    }
}
