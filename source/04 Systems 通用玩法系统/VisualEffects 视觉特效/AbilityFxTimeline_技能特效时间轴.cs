#nullable enable
using System;
using System.Collections.Generic;

namespace QING_Traits;

/// <summary>只改变动作的空间进度，触发时间和频率始终使用线性时间。</summary>
public enum QingFxCurve { Linear, EaseIn, EaseOut, Smooth, Pulse, Breathe }

/// <summary>一个前摇实例一条时间轴。只保留各动作的下一次触发时间和拍数，不持有 Def 列表。</summary>
internal sealed class AbilityFxTimeline
{
    private struct Slot
    {
        internal int Next, Beat;
        internal bool Watching;
    }

    private readonly Slot[] slots;
    private readonly int duration;
    private int last = -1;

    internal AbilityFxTimeline(int remaining, int passed, List<QingCastCue>? cues)
    {
        duration = Math.Max(1, remaining + passed);
        slots = cues is { Count: > 0 } ? new Slot[cues.Count] : Array.Empty<Slot>();
        // 读档后略过已经结束的一次性动作，边界上的动作仍须播放。
        if (passed <= 1 || cues == null) return;
        for (int i = 0; i < cues.Count; i++)
            if (cues[i].interval == 0 && (long)cues[i].at * duration < (long)passed * 100)
                slots[i].Next = int.MaxValue;
    }

    internal static float Evaluate(QingFxCurve curve, float p) => curve switch
    {
        QingFxCurve.EaseIn => p * p,
        QingFxCurve.EaseOut => p * (2f - p),
        QingFxCurve.Smooth => p * p * (3f - 2f * p),
        QingFxCurve.Pulse => 1f - MathF.Abs(2f * p - 1f),
        QingFxCurve.Breathe => 0.5f - 0.5f * MathF.Cos(2f * MathF.PI * p),
        _ => p
    };

    internal static float Envelope(QingCastCue cue, float percent, int duration)
    {
        float size = 1f;
        if (cue.fadeIn > 0) size = Math.Min(size, ((percent - cue.at) * duration / 100f + 1f) / cue.fadeIn);
        if (cue.fadeOut > 0) size = Math.Min(size, (cue.until - percent) * duration / (100f * cue.fadeOut));
        return size;
    }

    internal void Advance(int remaining, List<QingCastCue> cues, in AbilityFxContext context,
        Verse.Stance_Warmup stance)
    {
        int elapsed = duration - remaining;
        if (elapsed <= last) return;
        last = elapsed;
        float percent = 100f * elapsed / duration;
        for (int i = 0; i < Math.Min(cues.Count, slots.Length); i++)
        {
            ref Slot slot = ref slots[i];
            QingCastCue cue = cues[i];
            if (percent < cue.at || percent > cue.until) continue;
            // 读档后一次性粒子可能已经播过，仍须恢复处于可见时间窗内的连续图形。
            if (!slot.Watching && (cue.TrackGraphic || ((cue.TrackAnimation || cue.cancelTicks > 0) && elapsed >= slot.Next)))
            {
                context.Map.GetComponent<TraitDraftVisualDrawer>()?.EnsureAbilityEffects().Watch(context, cue, stance, duration, elapsed >= slot.Next);
                slot.Watching = true;
            }
            if (elapsed < slot.Next) continue;
            float p = (percent - cue.at) / Math.Max(1, cue.until - cue.at);
            int step = cue.finalInterval > 0
                ? (int)MathF.Round(cue.interval + (cue.finalInterval - cue.interval) * p)
                : cue.interval;
            slot.Next = cue.interval > 0 ? elapsed + Math.Max(1, step) : int.MaxValue;
            float size = Envelope(cue, percent, duration);
            float progress = Evaluate(cue.curve, p);
            context.Emit(cue, slot.Beat++, progress, size);
        }
    }
}
