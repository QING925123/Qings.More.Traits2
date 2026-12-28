using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;
using Verse.Sound;

namespace QING_Traits;

/// <summary>前摇按实际读条百分比切段。每段只启动一次，由施法姿态续播。</summary>
public sealed class QingAbilitySoundCue
{
    public float at;
    public SoundDef sound;
}

/// <summary>独立于视觉特效。manual 技能由实际结算、任务或开关通知，不能由出手代替成功。</summary>
public sealed class QING_AbilityAudio : DefModExtension
{
    public List<QingAbilitySoundCue> warmup;
    public SoundDef finish;
    public SoundDef off;
    public bool manual;
}

/// <summary>一次前摇只持有一个音源。取消、换姿态、离图或丢失技能时由原版 PerTick 回收。</summary>
internal static class AbilityAudio
{
    private sealed class Channel
    {
        internal int index = -1;
        internal Sustainer playing;

        internal void Stop()
        {
            if (playing is { Ended: false }) playing.End();
            playing = null;
        }
    }

    private static readonly ConditionalWeakTable<Stance_Warmup, Channel> channels = new();

    private static float Volume(bool charge)
    {
        var settings = Qing_Mod.Settings;
        if (settings?.EnableSkillAudio == false) return 0f;
        float gain = Math.Clamp(settings?.SkillAudioVolume ?? 100, 0, 100) / 100f;
        return charge ? gain * Math.Clamp(settings?.SkillChargeVolume ?? 80, 0, 100) / 100f : gain;
    }

    internal static void Tick(Ability ability, Stance_Warmup stance)
    {
        var cues = ability.def.GetModExtension<QING_AbilityAudio>()?.warmup;
        if (cues == null || cues.Count == 0 || stance.ticksLeft <= 0) return;
        float gain = Volume(true);
        if (gain <= 0 || ability.pawn.Map != Find.CurrentMap)
        {
            if (channels.TryGetValue(stance, out var silent)) silent.Stop();
            return;
        }

        int elapsed = Math.Max(0, GenTicks.TicksGame - stance.startedTick);
        int total = elapsed + stance.ticksLeft;
        var channel = channels.GetValue(stance, static _ => new Channel());
        int next = channel.index + 1;
        if (next < cues.Count && elapsed * 100f >= total * cues[next].at)
        {
            channel.Stop();
            while (next + 1 < cues.Count && elapsed * 100f >= total * cues[next + 1].at) next++;
            channel.index = next;
            // 中途读档或切回地图时跳过已错过的声音，等待下一个节点。
            if (elapsed - total * cues[next].at / 100f > 2f) return;
            // 静音段也推进索引，避免重播上一段或阻塞下一段。
            if (Qing_Mod.Settings?.SoundEnabled(cues[next].sound) == false) return;
            SoundInfo info = SoundInfo.InMap(ability.pawn, MaintenanceType.PerTick);
            info.volumeFactor = gain;
            channel.playing = cues[next].sound?.TrySpawnSustainer(info);
        }
        if (channel.playing is { Ended: false } active)
        {
            if (Qing_Mod.Settings?.SoundEnabled(cues[channel.index].sound) == false)
            {
                channel.Stop();
                return;
            }
            active.info.volumeFactor = gain;
            active.Maintain();
        }
    }

    /// <summary>通用出手与独立结算互斥。音频异常不得影响技能结算、冷却或任务清理。</summary>
    internal static void Play(Ability ability, LocalTargetInfo target, bool enabled = true, bool manual = true)
    {
        try
        {
            var audio = ability?.def?.GetModExtension<QING_AbilityAudio>();
            if (audio == null || audio.manual != manual || ability.pawn?.Spawned != true) return;
            Pawn pawn = ability.pawn;
            float gain = Volume(false);
            if (gain <= 0 || pawn.Map != Find.CurrentMap) return;
            var sound = enabled ? audio.finish : audio.off;
            if (sound == null || Qing_Mod.Settings?.SoundEnabled(sound) == false) return;
            var cell = target.IsValid && target.Cell.InBounds(pawn.Map) ? target.Cell : pawn.Position;
            SoundInfo info = SoundInfo.InMap(new TargetInfo(cell, pawn.Map));
            info.volumeFactor = gain;
            sound.PlayOneShot(info);
        }
        catch (Exception e)
        {
            Log.ErrorOnce("[QING] 技能音效播放失败：" + e, 1904571);
        }
    }
}
