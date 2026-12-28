using RimWorld;
using System.Collections.Generic;
using Verse;

namespace QING_Traits;

public sealed class CompProperties_FishChorus : CompProperties_AbilityEffect
{
    public CompProperties_FishChorus() => compClass = typeof(CompAbilityEffect_FishChorus);
}

internal sealed class CompAbilityEffect_FishChorus : CompAbilityEffect
{
    public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
    {
        Map map = parent.pawn.Map;
        IntVec3 cell = target.Cell;
        if (ModsConfig.OdysseyActive && map != null && cell.InBounds(map) &&
            cell.GetTerrain(map).IsWater && cell.GetWaterBody(map) is { HasFish: true } body &&
            body.waterBodyType != WaterBodyType.None && body.Population >= FishingUtility.MinFishPopulationForFishing)
            return true;
        if (throwMessages)
            Messages.Message("QING_FishChorus_Invalid".Translate(), parent.pawn, MessageTypeDefOf.RejectInput, false);
        return false;
    }

    public override void DrawEffectPreview(LocalTargetInfo target)
    {
        if (Valid(target)) parent.pawn.Map.GetComponent<MapComponent_FishChorus>().DrawArea(target.Cell);
        OnGizmoUpdate();
    }

    public override void OnGizmoUpdate() => parent.pawn.Map?.GetComponent<MapComponent_FishChorus>()?.DrawAreas();

    public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
    {
        if (!Valid(target)) return;
        base.Apply(target, dest);
        parent.pawn.Map.GetComponent<MapComponent_FishChorus>().Sing(target.Cell);
        AbilityAudio.Play(parent, target);
    }
}

// 保存中心格与绝对失效时间。水域会随结冰、地形变化重建，不能持久化 WaterBody 引用。
public sealed class MapComponent_FishChorus : MapComponent
{
    private const float Radius = 8f;
    private readonly Dictionary<IntVec3, Thing> markers = new();
    private readonly List<IntVec3> covered = new();

    public override void FinalizeInit()
    {
        base.FinalizeInit();
        if (!ModsConfig.OdysseyActive) return;
        foreach (var area in areas)
            if (area.Value > GenTicks.TicksGame && area.Key.InBounds(map) && area.Key.GetTerrain(map).IsWater)
                EnsureMarker(area.Key);
    }

    // 标记本身不存档，旧存档也从原来的中心格和截止时间恢复。
    private void EnsureMarker(IntVec3 center)
    {
        if (markers.TryGetValue(center, out var marker) && marker.Spawned) return;
        markers[center] = GenSpawn.Spawn(ThingDef.Named("QING_FishChorusMarker"), center, map);
    }

    internal int Remaining(IntVec3 center) =>
        areas.TryGetValue(center, out int end) ? System.Math.Max(0, end - GenTicks.TicksGame) : 0;

    internal void DrawArea(IntVec3 center)
    {
        if (!ModsConfig.OdysseyActive || !center.InBounds(map) || center.GetWaterBody(map) is not { } body) return;
        covered.Clear();
        int count = GenRadial.NumCellsInRadius(Radius);
        for (int i = 0; i < count; i++)
        {
            IntVec3 cell = center + GenRadial.RadialPattern[i];
            if (cell.InBounds(map) && cell.GetTerrain(map).IsWater && cell.GetWaterBody(map) == body)
                covered.Add(cell);
        }
        if (covered.Count > 0) GenDraw.DrawFieldEdges(covered);
    }
    private Dictionary<IntVec3, int> areas = new();
    private readonly List<IntVec3> expired = new();

    public MapComponent_FishChorus(Map map) : base(map) { }

    public override void ExposeData()
    {
        Scribe_Collections.Look(ref areas, "qingFishChorus", LookMode.Value, LookMode.Value);
        areas ??= new();
    }

    internal void Sing(IntVec3 center)
    {
        areas[center] = GenTicks.TicksGame + 15000;
        EnsureMarker(center);
        FleckMaker.WaterSplash(center.ToVector3Shifted(), map, 4f, 2f);
        FleckMaker.Static(center, map, QING_TraitsDefOf.QING_Fleck_ShoalRipple, 2f);
    }

    internal void DrawAreas()
    {
        foreach (var area in areas)
            if (area.Value > GenTicks.TicksGame) DrawArea(area.Key);
    }

    internal bool Covers(IntVec3 hook, WaterBody body)
    {
        foreach (var area in areas)
            if (area.Value > GenTicks.TicksGame && area.Key.InHorDistOf(hook, Radius) &&
                area.Key.GetWaterBody(map) == body) return true;
        return false;
    }

    public override void MapComponentTick()
    {
        if (areas.Count == 0) return;
        bool pulse = GenTicks.TicksGame % 150 == 0;
        expired.Clear();
        foreach (var area in areas)
        {
            IntVec3 center = area.Key;
            if (!ModsConfig.OdysseyActive || area.Value <= GenTicks.TicksGame ||
                !center.InBounds(map) || !center.GetTerrain(map).IsWater)
                expired.Add(center);
            else if (pulse)
            {
                EnsureMarker(center);
                if (Find.CurrentMap != map) continue;
                FleckMaker.Static(center, map, QING_TraitsDefOf.QING_Fleck_ShoalRipple, 1.2f);
                IntVec3 spot = center + GenRadial.RadialPattern[1 + GenTicks.TicksGame / 150 % 20];
                if (spot.InBounds(map) && spot.GetTerrain(map).IsWater &&
                    spot.GetWaterBody(map) == center.GetWaterBody(map))
                {
                    FleckMaker.WaterRipple(spot.ToVector3Shifted(), map, 1f);
                    FleckMaker.Static(spot, map, DefDatabase<FleckDef>.GetNamed("QING_Fleck_ShoalFish"), 0.8f);
                }
            }
        }
        foreach (IntVec3 cell in expired)
        {
            areas.Remove(cell);
            if (markers.Remove(cell, out var marker) && marker.Spawned) marker.Destroy();
        }
    }
}

public sealed class Thing_FishChorusMarker : Thing
{
    public override void DrawExtraSelectionOverlays()
    {
        base.DrawExtraSelectionOverlays();
        Map?.GetComponent<MapComponent_FishChorus>().DrawArea(Position);
    }

    public override string GetInspectString()
    {
        int ticks = Map?.GetComponent<MapComponent_FishChorus>().Remaining(Position) ?? 0;
        return "QING_FishChorus_Remaining".Translate(ticks.ToStringTicksToPeriod()).ToString();
    }
}
