using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits;

/// <summary>每个动画定义也是设置页和外部替换包的稳定标识。</summary>
public sealed class QING_DeathFxDef : Def
{
    public int durationTicks = 60;
    public List<QingCastCue> layers = [];

    public override IEnumerable<string> ConfigErrors()
    {
        foreach (var error in base.ConfigErrors()) yield return error;
        if (durationTicks is < 1 or > 1800 || layers == null || layers.Count is < 1 or > 24)
            yield return "死亡动画需要 1–24 层，时长 1–1800 tick";
        else foreach (var cue in layers)
            if (!AbilityFxGeometry.ValidLayer(cue)) yield return "死亡动画图层参数无效，请核对图形、时间和尺寸";
    }
}

public static class QingDeathFxAPI
{
    private static readonly HashSet<string> hidden = new(StringComparer.Ordinal);
    public static void Suppress(string id) => hidden.Add(id);
    public static void Restore(string id) => hidden.Remove(id);

    internal static bool Enabled(string id) => Qing_Mod.Settings is { ShowAllFx: true, ShowDeathFx: true } s
        && s.Selected(id) && !hidden.Contains(id);

    internal static void Play(string id, Map map, IntVec3 cell)
    {
        if (string.IsNullOrEmpty(id) || map == null) return;
        try
        {
            if (!Enabled(id) || !cell.IsValid || !cell.InBounds(map) || cell.Fogged(map)) return;
            var def = DefDatabase<QING_DeathFxDef>.GetNamedSilentFail(id);
            if (def == null) { Log.WarningOnce("[QING] 缺少死亡特效 " + id, id.GetHashCode()); return; }
            map.GetComponent<TraitDraftVisualDrawer>()?.EnsureAbilityEffects().QueueDeath(def, cell);
        }
        catch (Exception ex) { Log.ErrorOnce("[QING] 死亡特效登记失败 " + ex, 1976231); }
    }
}

internal sealed partial class AbilityFxLifecycle
{
    // 固定坐标，不持有死者或尸体。跟随地图释放，读档不重放。
    private readonly record struct DeathPulse(QING_DeathFxDef Def, IntVec3 Cell, int Start);
    private readonly List<DeathPulse> deaths = new();

    internal void QueueDeath(QING_DeathFxDef def, IntVec3 cell)
    {
        if (renderFaulted || deaths.Count >= 48 || def.durationTicks is < 1 or > 1800 ||
            def.layers == null || def.layers.Count is < 1 or > 24) return;
        int now = Find.TickManager.TicksGame;
        for (int i = deaths.Count-1; i >= 0 && deaths[i].Start == now; i--)
            if (deaths[i].Def == def && deaths[i].Cell == cell) return;
        var pulse = new DeathPulse(def, cell, now);
        deaths.Add(pulse);
        EmitDeathFlecks(pulse, 0);
    }

    // 原版贴图图层只在跨过起点时发射一次，寿命交给 FleckDef。与几何图层共用开关。
    private int lastDeathTick = -1;
    private int fleckTick = -1, fleckCount;

    private void EmitDeathFlecks(DeathPulse e, int age)
    {
        if (map != Find.CurrentMap || e.Cell.Fogged(map)) return;
        int now = e.Start + age;
        if (fleckTick != now) { fleckTick = now; fleckCount = 0; }
        foreach (var q in e.Def.layers)
        {
            if (fleckCount >= 24) break;
            if (q?.fleck == null || (q.at * e.Def.durationTicks + 99) / 100 != age ||
                !AbilityFxGeometry.ValidLayer(q)) continue;
            try
            {
                fleckCount++;
                map.flecks.CreateFleck(new FleckCreationData
                {
                    def = q.fleck, spawnPosition = e.Cell.ToVector3Shifted(), scale = q.scale,
                    rotation = q.angle, rotationRate = q.spin, ageTicksOverride = -1,
                    solidTimeOverride = q.hold >= 0f ? q.hold : null
                });
            }
            catch (Exception ex) { Log.ErrorOnce("[QING] 死亡粒子播放失败 " + ex, 1976232); }
        }
    }

    private void PruneDeaths(int now)
    {
        for (int i = deaths.Count-1; i >= 0; i--)
        {
            var e = deaths[i];
            if (now-e.Start >= e.Def.durationTicks || !QingDeathFxAPI.Enabled(e.Def.defName))
                deaths.RemoveAt(i);
            else if (now > e.Start && lastDeathTick != now) EmitDeathFlecks(e, now-e.Start);
        }
        lastDeathTick = now;
    }

    private void DrawDeaths(AbilityFxGeometry g, CellRect view, int now)
    {
        if (deaths.Count == 0) return;
        var bounds = view.ExpandedBy(32);
        int drawn = 0;
        foreach (var e in deaths)
        {
            if (!bounds.Contains(e.Cell) || e.Cell.Fogged(map) || !QingDeathFxAPI.Enabled(e.Def.defName)) continue;
            if (++drawn > 16) break;
            var c = new Vector2(e.Cell.x+.5f, e.Cell.z+.5f);
            g.DeathLayers(e.Def.layers, c, now-e.Start, e.Def.durationTicks);
        }
    }
}
