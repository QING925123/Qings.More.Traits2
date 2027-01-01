#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits;

/// <summary>
/// 地图只跟踪显式启用消散或余韵的动作。粒子由原版维护，队列不写存档，
/// 重载后仅由仍然存在的前摇重建。不会据前摇结束推断出手成功。
/// </summary>
internal sealed partial class AbilityFxLifecycle(Map map)
{
    private sealed class Entry(AbilityFxContext context, QingCastCue cue, Stance_Warmup? stance, int start, int duration)
    {
        internal readonly AbilityFxContext Context = context;
        internal readonly QingCastCue Cue = cue;
        internal readonly Stance_Warmup? Stance = stance;
        internal readonly int Duration = duration;
        internal int Start = start;
        internal int Beat = 1;
        internal AbilityFxAnimation Animation;
        internal List<Pawn>? Candidates;
        internal int RefreshAt;
    }

    // 持续任务没有 Stance_Warmup，借用同一张地图的网格批次，避免两次上传覆盖前一批。
    internal MapComponent_FireLane? FireLanes;
    private bool renderFaulted;
    // 装饰层排到范围与标记之后。列表按需创建，不在无模板的地图分配。
    private List<(Entry Entry, float Progress, float Alpha, float Seconds)>? decorations;
    private readonly List<Entry> active = new();
    // 先为所有施法画出范围，再分配目标标记，防止密集人群挤掉下一位施法者的范围提示。
    private readonly List<(Entry Entry, float Progress, float Alpha)> previews = [];

    // 地图持有短时落雷与已生成的护盾。只记录真实事件，不写入存档，也不扫描全图角色。
    private readonly record struct Strike(IntVec3 Cell, int Start, float Radius);
    private readonly List<Strike> strikes = new();

    private sealed class Shield(Pawn pawn, HediffComp_CrystalShield owner)
    {
        internal readonly Pawn Pawn = pawn;
        internal readonly HediffComp_CrystalShield Owner = owner;
        internal int Hit = -1;
        internal int Broken = -1;
        internal int Facet;
    }

    private readonly List<Shield> shields = new();
    private AbilityDef? shieldDef;

    internal bool QueueStrike(IntVec3 cell, int start, float radius)
    {
        if (renderFaulted) return false;
        strikes.Add(new Strike(cell, start, radius));
        return true;
    }

    internal void TrackShield(HediffComp_CrystalShield owner, bool damaged, Thing? attacker)
    {
        shieldDef ??= DefDatabase<AbilityDef>.GetNamedSilentFail("QING_CrystalShield");
        if (!ShieldEnabled()) return;
        Shield? state = null;
        foreach (var existing in shields)
            if (existing.Owner == owner) { state = existing; break; }
        if (state == null)
        {
            state = new Shield(owner.Pawn, owner);
            shields.Add(state);
        }
        if (!damaged) return;
        int now = Find.TickManager.TicksGame;
        if (owner.crystalEnergy <= 0)
        {
            state.Broken = now;
            return;
        }
        state.Hit = now;
        if (attacker?.Map == map)
        {
            var delta = attacker.Position - owner.Pawn.Position;
            float degrees = MathF.Atan2(delta.z, delta.x) * (180f / MathF.PI);
            state.Facet = (6 + (int)MathF.Floor(degrees / 60f)) % 6;
        }
    }

    // 普通移除立即消失。归零也会移除 Hediff，但此时应保留已登记的破碎和治疗余韵。
    internal void RemoveShield(HediffComp_CrystalShield owner)
    {
        for (int i = shields.Count - 1; i >= 0; i--)
            if (shields[i].Owner == owner && shields[i].Broken < 0)
                shields.RemoveAt(i);
    }

    private bool ShieldEnabled() => shieldDef?.GetModExtension<QING_AbilityExtension_ContinuousFx>() is { } fx
        && QingAbilityFxAPI.Allows(shieldDef, fx, true);

    private void PruneEvents(int now)
    {
        for (int i = strikes.Count - 1; i >= 0; i--)
            if (now - strikes[i].Start >= 29) strikes.RemoveAt(i);
        for (int i = shields.Count - 1; i >= 0; i--)
        {
            var state = shields[i];
            if (state.Pawn.Map != map || state.Pawn.Dead ||
                (state.Broken >= 0 && now - state.Broken >= 38))
                shields.RemoveAt(i);
        }
    }

    private void DrawEvents(AbilityFxGeometry geometry, CellRect view, int now)
    {
        foreach (var strike in strikes)
        {
            if (!QingAbilityFxAPI.Active("QING_Ability_LightningStrike")) break;
            if (!view.ExpandedBy(11).Contains(strike.Cell) || strike.Cell.Fogged(map)) continue;
            var cell = strike.Cell;
            geometry.Lightning(new UnityEngine.Vector2(cell.x + .5f, cell.z + .5f), now - strike.Start,
                (cell.x * 31 + cell.z + strike.Start) & 1023, strike.Radius);
        }
        if (shields.Count == 0 || !ShieldEnabled()) return;
        foreach (var state in shields)
        {
            Pawn pawn = state.Pawn;
            if (pawn.Map != map || pawn.Dead || !view.ExpandedBy(5).Contains(pawn.Position) ||
                pawn.Position.Fogged(map) || pawn.IsPsychologicallyInvisible()) continue;
            var pos = pawn.DrawPos;
            float broken = state.Broken < 0 ? 0 : Math.Min(1f, (now - state.Broken + 1) / 38f);
            float hit = broken > 0 || state.Hit < 0 || now - state.Hit >= 23 ? 0 : (now - state.Hit + 1) / 24f;
            geometry.Crystal(new UnityEngine.Vector2(pos.x, pos.z), 1f, 1f - broken, hit, broken, state.Facet);
        }
    }

    internal void Watch(in AbilityFxContext context, QingCastCue cue, Stance_Warmup stance, int duration, bool startAnimation)
    {
        var entry = new Entry(context, cue, stance, -1, duration);
        active.Add(entry);
        if (startAnimation && cue.animation != null) entry.Animation.Start(context, cue.animation);
    }

    internal void Tail(in AbilityFxContext context, QingCastCue cue)
    {
        var entry = new Entry(context, cue, null, Find.TickManager.TicksGame,
            cue.tailTicks > 0 ? cue.tailTicks : 12);
        active.Add(entry);
        if (cue.animation != null) entry.Animation.Start(context, cue.animation);
    }

    // 设置页也能在暂停中关闭特效，不依赖下一次游戏刻才能还原姿态。
    internal void RefreshAnimations()
    {
        foreach (var entry in active)
            if (entry.Animation.Active && (!AbilityFxQuality.Current.Animations || !CanPlay(entry)))
                entry.Animation.Stop();
    }

    private void RemoveEntry(int index)
    {
        active[index].Animation.Stop();
        active.RemoveAt(index);
    }

    internal void StopAnimations()
    {
        foreach (var entry in active) entry.Animation.Stop();
    }

    // 成功确认只结束尚在等待的前摇，不能误删上一次释放的余韵。
    internal void Confirm(Ability ability)
    {
        for (int i = active.Count - 1; i >= 0; i--)
            if (active[i].Stance != null && active[i].Start < 0 && active[i].Context.Ability == ability)
                RemoveEntry(i);
    }

    internal void Tick()
    {
        if (active.Count == 0 && strikes.Count == 0 && shields.Count == 0 && pulses.Count == 0 && deaths.Count == 0 && !HasMotion) return;
        int now = Find.TickManager.TicksGame;
        PruneEvents(now);
        PrunePassive(now);
        PruneDeaths(now);
        if (HasMotion) PruneMotion(now);
        for (int i = active.Count - 1; i >= 0; i--)
        {
            try
            {
                if (!UpdateEntry(active[i], now)) RemoveEntry(i);
            }
            catch (Exception e)
            {
                RemoveEntry(i);
                Log.ErrorOnce("[QING] 持续特效已停止：" + e, 1904556);
            }
        }
    }

    private bool CanPlay(Entry entry)
    {
        var context = entry.Context;
        if (!context.Valid) return false;
        bool finish = entry.Stance == null;
        var def = context.Ability.def;
        var fx = def.GetModExtension<QING_AbilityExtension_ContinuousFx>();
        return fx != null && QingAbilityFxAPI.Allows(def, fx, finish) &&
            (finish ? fx.finish : fx.warmup).Contains(entry.Cue);
    }

    /// <summary>每帧只提交当前地图的图形。进度取游戏时钟，暂停期间不推进。</summary>
    internal void Draw()
    {
        if (renderFaulted) return;
        if (strikes.Count == 0 && shields.Count == 0 && pulses.Count == 0 && deaths.Count == 0 &&
            !HasMotion && FireLanes?.HasActive != true)
        {
            // 单纯的动作、粒子余韵以及关闭的装饰层都不需要准备网格。
            if (active.Count == 0) return;
            bool drawable = false;
            foreach (var item in active)
                if (item.Cue.TrackGraphic) { drawable = true; break; }
            if (!drawable) return;
        }
        if (Find.CurrentMap != map || Find.CameraDriver == null || Qing_Mod.Settings?.ShowAllFx == false) return;
        try
        {
            using (PerfMonitor.Measure(PerfModule.FxGeometry))
            {
                if (PerfMonitor.Enabled)
                {
                    // 统计地图上跟踪的记录峰值，包含视野外与等待播放的条目，不等同于已绘制数。
                    PerfMonitor.Maximum(PerfCounter.FxPeakEntries, active.Count + strikes.Count + shields.Count +
                        pulses.Count + deaths.Count + results.Count + links.Count + trails.Count);
                }
                var geometry = AbilityFxRenderer.Begin(Find.CameraDriver.CurrentZoom);
                var view = Find.CameraDriver.CurrentViewRect;
                int now = Find.TickManager.TicksGame;
                foreach (var entry in active)
                {
                    var cue = entry.Cue;
                    if (!cue.TrackGraphic || !CanPlay(entry)) continue;
                    float progress, alpha;
                    int age;
                    if (entry.Start < 0 && entry.Stance != null)
                    {
                        if (entry.Context.Caster.stances?.curStance != entry.Stance) continue;
                        age = entry.Duration - entry.Stance.ticksLeft;
                        float percent = 100f * age / entry.Duration;
                        if (percent < cue.at || percent > cue.until) continue;
                        progress = (percent - cue.at) / Math.Max(1, cue.until - cue.at);
                        alpha = AbilityFxTimeline.Envelope(cue, percent, entry.Duration);
                    }
                    else
                    {
                        age = now - entry.Start;
                        int length = entry.Stance == null ? entry.Duration : cue.cancelTicks;
                        if (age < 0 || age >= length) continue;
                        progress = (float)age / length;
                        alpha = 1f - progress;
                    }
                    if (cue.visual is QingFxVisual.Recall or QingFxVisual.Aid)
                        previews.Add((entry, progress, alpha));
                    float eased = AbilityFxTimeline.Evaluate(cue.curve, progress);
                    if (cue.visual >= QingFxVisual.Flash)
                        (decorations ??= []).Add((entry, eased, alpha, age / 60f));
                    else AbilityFxRenderer.Append(entry.Context, cue, eased, alpha, age / 60f, view);
                }
                if (FireLanes?.HasActive == true) AbilityFxRenderer.AppendLanes(FireLanes, view);
                foreach (var preview in previews)
                    Preview(preview.Entry, geometry, view, now, preview.Progress, preview.Alpha);
                if (HasMotion) DrawMotion(geometry, view, now);
                DrawEvents(geometry, view, now);
                DrawPassive(geometry, view, now);
                DrawDeaths(geometry, view, now);
                if (decorations is { Count: > 0 })
                    foreach (var layer in decorations)
                        AbilityFxRenderer.Append(layer.Entry.Context, layer.Entry.Cue,
                            layer.Progress, layer.Alpha, layer.Seconds, view);
            }
            AbilityFxRenderer.Flush();
        }
        catch (Exception e)
        {
            renderFaulted = true; // 避免后端异常每帧重试，粒子、音效和结算仍照常运行。
            Log.ErrorOnce("[QING] 技能图形绘制失败：" + e, 1904557);
        }
        finally
        {
            previews.Clear();
            decorations?.Clear();
        }
    }

    private bool UpdateEntry(Entry entry, int now)
    {
        var context = entry.Context;
        if (!CanPlay(entry)) return false;
        bool finish = entry.Stance == null;
        if (entry.Animation.Active && (!AbilityFxQuality.Current.Animations || Find.CurrentMap != map ||
            entry.Cue.animation == null || (entry.Stance != null &&
            (context.Caster.stances?.curStance != entry.Stance ||
             100L * (entry.Duration - entry.Stance.ticksLeft) >= (long)entry.Cue.until * entry.Duration))))
            entry.Animation.Stop();

        if (entry.Start < 0 && entry.Stance != null)
        {
            if (context.Caster.stances?.curStance == entry.Stance) return true;
            // 正常耗尽前摇但结算失败时保持静默，不能补播成功或提前中断的效果。
            if (entry.Stance.ticksLeft <= 0) return false;
            entry.Start = now;
        }

        int age = now - entry.Start;
        int duration = finish ? entry.Duration : entry.Cue.cancelTicks;
        if (age < 0 || age >= duration) return false;
        // 释放当帧已有主效果。切换地图时仍推进时间，不在返回时补发。
        if ((entry.Cue.fleck != null || entry.Cue.alternate != null) && (!finish || entry.Cue.tailTicks > 0) &&
            Find.CurrentMap == map && (!finish || age > 0) && age % Math.Max(1, entry.Cue.interval) == 0)
        {
            float p = (float)age / duration;
            context.Emit(entry.Cue, entry.Beat++, finish ? 1f : 1f - p, 1f - p);
        }
        return true;
    }
}
