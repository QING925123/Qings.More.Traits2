#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using UnityEngine;

namespace QING_Traits;

/// <summary>替换包可在加载后按特性或限伤状态的 defName 关闭内置动画。原版反馈独立保留。</summary>
public static class QingPassiveFxAPI
{
    private static readonly HashSet<string> suppressed = new(StringComparer.Ordinal);
    public static void Suppress(string defName) => suppressed.Add(defName);
    public static void Restore(string defName) => suppressed.Remove(defName);

    // 设置页与触发入口共用标识，避免新增效果漏登。
    internal static readonly Dictionary<string, PassiveVisual> Visuals = new(StringComparer.Ordinal)
    {
        ["QING_XLZ"] = PassiveVisual.Hunter,
        ["QING_XZJS"] = PassiveVisual.Kin,
        ["QING_SZMY"] = PassiveVisual.Ancestor,
        ["QING_Hediff_ChitinShell"] = PassiveVisual.Shell,
        ["QING_Hediff_InsectMolt"] = PassiveVisual.Molt,
        ["QING_Hediff_DefenseRune"] = PassiveVisual.Rune,
    };

    internal static bool Enabled(string key) =>
        Qing_Mod.Settings.AllowsVisual(key, true) && !suppressed.Contains(key);

    internal static void Play(string? key, Pawn pawn, Thing? other, int remaining = -1, int total = 0)
    {
        if (key == null || !Visuals.TryGetValue(key, out var kind) ||
            !Enabled(key) || pawn?.Spawned != true) return;
        try
        {
            pawn.Map.GetComponent<TraitDraftVisualDrawer>()?.EnsureAbilityEffects()
                .QueuePassive(key, kind, pawn, other, remaining, total);
        }
        catch (Exception ex) { Log.ErrorOnce("[QING] 被动特效登记失败 " + ex, 1904564); }
    }
}

internal sealed partial class AbilityFxLifecycle
{
    private readonly record struct Pulse(string Key, PassiveVisual Kind, Pawn Owner, Vector2 Origin,
        int Start, int Remaining, int Total);
    private readonly List<Pulse> pulses = new();

    internal void QueuePassive(string key, PassiveVisual kind, Pawn owner, Thing? other, int remaining, int total)
    {
        if (renderFaulted || owner.Position.Fogged(map) || owner.IsPsychologicallyInvisible()) return;
        int now = Find.TickManager.TicksGame;
        // 对端只保留触发时的位置，避免追踪消失或被隐藏的目标。
        bool visible = other?.Map == map && !other.Position.Fogged(map)
            && (other is not Pawn p || !p.IsPsychologicallyInvisible());
        var pos = visible ? other!.DrawPos : owner.DrawPos;
        var pulse = new Pulse(key, kind, owner, new Vector2(pos.x, pos.z), now, remaining, total);
        for (int i = pulses.Count - 1; i >= 0; --i)
        {
            var old = pulses[i];
            if (old.Owner != owner || old.Kind != kind || now - old.Start >= 9) continue;
            // 连击保留首帧时间，耗尽时单独重播破碎段。
            pulses[i] = remaining == 0 ? pulse : old with { Remaining = remaining, Total = total };
            return;
        }
        if (pulses.Count < 64) pulses.Add(pulse);
    }

    private void PrunePassive(int now)
    {
        for (int i = pulses.Count - 1; i >= 0; --i)
        {
            var e = pulses[i];
            if (now - e.Start >= AbilityFxGeometry.Lifetime(e.Kind) || e.Owner.Map != map ||
                !QingPassiveFxAPI.Enabled(e.Key)) pulses.RemoveAt(i);
        }
    }

    private void DrawPassive(AbilityFxGeometry geometry, CellRect view, int now)
    {
        foreach (var e in pulses)
        {
            var pawn = e.Owner;
            if (!QingPassiveFxAPI.Enabled(e.Key) || pawn.Map != map || !view.ExpandedBy(3).Contains(pawn.Position) ||
                pawn.Position.Fogged(map) || pawn.IsPsychologicallyInvisible()) continue;
            var pos = pawn.DrawPos;
            geometry.Passive(e.Kind, new Vector2(pos.x, pos.z), e.Origin,
                now - e.Start, e.Remaining, e.Total);
        }
    }
}
