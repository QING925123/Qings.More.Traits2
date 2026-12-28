using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits;

public sealed class CompProperties_SilenceField : CompProperties_AbilityEffect
{
    public CompProperties_SilenceField() => compClass = typeof(CompAbilityEffect_SilenceField);
}

internal sealed class CompAbilityEffect_SilenceField : CompAbilityEffect
{
    public override bool Valid(LocalTargetInfo target, bool throwMessages = false) =>
        parent.pawn.Map is { } map && target.IsValid && target.Cell.InBounds(map) &&
        base.Valid(target, throwMessages);

    public override void DrawEffectPreview(LocalTargetInfo target)
    {
        if (Valid(target))
            GenDraw.DrawRadiusRing(target.Cell, MapComponent_SilenceField.Radius);
    }

    public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
    {
        if (!Valid(target)) return;
        base.Apply(target, dest);
        MapComponent_SilenceField.ForMap(parent.pawn.Map).Deploy(target.Cell);
        AbilityAudio.Play(parent, target);
    }
}

[StaticConstructorOnStartup]
public sealed class MapComponent_SilenceField : MapComponent
{
    internal const float Radius = 5f;
    private const int Duration = 2 * GenDate.TicksPerHour;
    private const float ShieldTextureScale = 1.1601562f;
    private static readonly ConditionalWeakTable<Map, MapComponent_SilenceField> Components = new();
    private static Material fieldMaterial;

    private Dictionary<IntVec3, int> fields = new();
    private volatile KeyValuePair<IntVec3, int>[] coverage = [];
    private readonly List<IntVec3> expired = new();
    private readonly HashSet<Pawn> affected = new();
    private readonly HashSet<Pawn> nextAffected = new();

    public MapComponent_SilenceField(Map map) : base(map) { }

    internal static MapComponent_SilenceField ForMap(Map map)
    {
        if (Components.TryGetValue(map, out var component)) return component;
        return map.GetComponent<MapComponent_SilenceField>();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Collections.Look(ref fields, "qingSilenceFields", LookMode.Value, LookMode.Value);
        fields ??= new();
    }

    public override void FinalizeInit()
    {
        Components.AddOrUpdate(map, this);
        PublishCoverage();
        RefreshCoverage();
    }

    internal void Deploy(IntVec3 center)
    {
        fields[center] = GenTicks.TicksGame + Duration;
        PublishCoverage();
        RefreshCoverage();
    }

    private void PublishCoverage()
    {
        var current = new KeyValuePair<IntVec3, int>[fields.Count];
        ((ICollection<KeyValuePair<IntVec3, int>>)fields).CopyTo(current, 0);
        coverage = current;
    }

    internal bool Covers(IntVec3 cell)
    {
        var current = coverage;
        if (current.Length == 0) return false;
        int now = GenTicks.TicksGame;
        foreach (var field in current)
            if (field.Value > now && field.Key.InHorDistOf(cell, Radius))
                return true;
        return false;
    }

    public override void MapComponentTick()
    {
        if (fields.Count != 0 || affected.Count != 0)
            RefreshCoverage();
    }

    private void RefreshCoverage()
    {
        int now = GenTicks.TicksGame;
        nextAffected.Clear();
        expired.Clear();
        foreach (var field in fields)
        {
            if (field.Value <= now)
            {
                expired.Add(field.Key);
                continue;
            }

            int cellCount = GenRadial.NumCellsInRadius(Radius);
            for (int i = 0; i < cellCount; i++)
            {
                IntVec3 cell = field.Key + GenRadial.RadialPattern[i];
                if (!cell.InBounds(map)) continue;
                var things = cell.GetThingList(map);
                for (int j = 0; j < things.Count; j++)
                    if (things[j] is Pawn pawn)
                        nextAffected.Add(pawn);
            }
        }

        foreach (IntVec3 center in expired)
            fields.Remove(center);
        if (expired.Count != 0)
            PublishCoverage();
        foreach (Pawn pawn in affected)
            if (!nextAffected.Contains(pawn))
                TraitSilence.RefreshPawn(pawn);
        foreach (Pawn pawn in nextAffected)
            if (!affected.Contains(pawn))
                TraitSilence.RefreshPawn(pawn);
        affected.Clear();
        affected.UnionWith(nextAffected);
    }

    public override void MapComponentUpdate()
    {
        if (fields.Count == 0 || map != Find.CurrentMap) return;
        fieldMaterial ??= MaterialPool.MatFrom("Other/ForceField", ShaderDatabase.MoteGlow,
            new Color(0.59f, 0.53f, 0.92f, 0.52f));
        int now = GenTicks.TicksGame;
        foreach (var field in fields)
        {
            if (field.Value <= now) continue;
            float open = Mathf.Clamp01((Duration - (field.Value - now) + 1f) / 12f);
            float diameter = 2f * Radius * ShieldTextureScale * open;
            Vector3 center = field.Key.ToVector3ShiftedWithAltitude(AltitudeLayer.MoteOverhead);
            var matrix = Matrix4x4.TRS(center, Quaternion.identity, new Vector3(diameter, 1f, diameter));
            Graphics.DrawMesh(MeshPool.plane10, matrix, fieldMaterial, 0);
        }
    }
}
