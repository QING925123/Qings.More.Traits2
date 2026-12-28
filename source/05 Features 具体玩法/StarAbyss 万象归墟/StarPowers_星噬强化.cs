using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using QING_Traits.PatchSystem;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace QING_Traits;

public sealed class JobDriver_StarDevour : JobDriver
{
    internal const int Duration = 15 * 60;

    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        InRange(pawn, TargetThingA) && pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

    internal static bool InRange(Pawn caster, Thing target) =>
        StarArchives.CurrentArchive?.FindRecord(caster)?.CanDevour(caster) == true &&
        StarArchive.Eligible(target) && caster.Map == target.Map &&
        caster.Position.InHorDistOf(target.Position, 12f) &&
        GenSight.LineOfSight(caster.Position, target.Position, caster.Map);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        var channel = Toils_General.Wait(Duration);
        channel.FailOn(() => !InRange(pawn, TargetThingA));
        channel.WithProgressBarToilDelay(TargetIndex.A);
        channel.AddPreTickIntervalAction(delta =>
        {
            pawn.rotationTracker.FaceTarget(TargetThingA);
            int age = Duration - ticksLeftThisToil;
            if (age % 5 < delta) StarEffects.Horizon(pawn, TargetThingA, age);
        });
        yield return channel;
        yield return Toils_General.Do(() =>
        {
            if (TargetThingA is Corpse corpse)
                StarArchives.CurrentArchive.FindRecord(pawn)?.Consume(pawn, corpse);
        });
    }
}

internal static class StarEffects
{
    private static readonly Color Violet = new(0.66f, 0.35f, 1f);
    private static readonly Color Silver = new(0.72f, 0.84f, 1f);
    private static readonly Color Gold = new(1f, 0.79f, 0.34f);

    private static void Emit(Map map, FleckDef def, Vector3 position, float scale, Color tint,
        float angle = 0, Vector3? velocity = null, float? seconds = null)
    {
        map.flecks.CreateFleck(new FleckCreationData
        {
            def = def, spawnPosition = position, scale = scale, instanceColor = tint,
            rotation = angle, velocity = velocity, airTimeLeft = seconds, solidTimeOverride = seconds
        });
    }

    private static void Burst(Pawn pawn, Color tint, float radius, bool inward)
    {
        if (!pawn.Spawned) return;
        const float flight = 0.42f;
        Emit(pawn.Map, StarDefs.QING_StarGlyph, pawn.DrawPos, radius, tint);
        for (int i = 0; i < 14; i++)
        {
            float angle = MathF.Tau * i / 14;
            var offset = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle)) * (radius * (1 + i % 3 * 0.35f));
            Emit(pawn.Map, StarDefs.QING_StarShard, inward ? pawn.DrawPos + offset : pawn.DrawPos,
                0.7f + i % 3 * 0.3f, tint, i * 17f, offset * ((inward ? -1 : 1) / flight), flight);
        }
    }

    internal static void Open(Pawn pawn) => Burst(pawn, Violet, 0.85f, false);
    internal static void Flash(Pawn pawn) => Burst(pawn, Gold, 0.7f, false);
    internal static void Upgrade(Pawn pawn, int branch) =>
        Burst(pawn, branch switch { 0 => new Color(1f, 0.2f, 0.32f), 1 => Silver, _ => Gold }, 1.25f, true);

    internal static void Transform(Pawn pawn, bool entering)
    {
        Burst(pawn, entering ? Silver : Violet, 0.85f, false);
        Burst(pawn, entering ? Violet : Silver, 1.4f, true);
    }

    internal static void Shatter(Pawn pawn)
    {
        if (!pawn.Spawned) return;
        Emit(pawn.Map, StarDefs.QING_StarHorizon, pawn.DrawPos, 1.1f, Color.white, seconds: 0.28f);
        FleckMaker.Static(pawn.DrawPos, pawn.Map, StarDefs.QING_Fleck_QuakeDistortion, 0.55f);
        Burst(pawn, Silver, 1.8f, false);
    }

    internal static void Absorb(Pawn pawn, IntVec3 cell)
    {
        Vector3 origin = cell.ToVector3Shifted();
        Emit(pawn.Map, StarDefs.QING_StarCore, origin, 1.5f, Violet,
            velocity: (pawn.DrawPos - origin) * 2f, seconds: 0.5f);
        Burst(pawn, Violet, 1f, true);
    }

    internal static void Horizon(Pawn caster, Thing target, int age)
    {
        if (!target.Spawned) return;
        var map = target.Map;
        var center = target.DrawPos;
        float rise = Math.Clamp(age / 480f, 0f, 1f);
        float collapse = Math.Clamp((JobDriver_StarDevour.Duration - age) / 120f, 0f, 1f);
        float radius = (0.12f + rise) * collapse;
        if (age % 60 < 5)
            Emit(map, StarDefs.QING_StarGlyph, caster.DrawPos, 0.95f, Violet, age * 0.21f, seconds: 0.85f);
        FleckMaker.Static(center, map, StarDefs.QING_StarHorizon, radius);
        if (age >= 180)
        {
            Emit(map, StarDefs.QING_StarDisk, center, radius, Violet, age * 1.2f);
            Emit(map, StarDefs.QING_StarDisk, center, radius * 0.83f, Silver, -age * 1.6f);
        }
        if (age >= 480 && age % 90 < 5)
            FleckMaker.Static(center, map, StarDefs.QING_Fleck_QuakeDistortion, radius * 0.42f);
        for (int arm = 0; arm < 3; arm++)
        {
            float angle = age * (0.04f + age * 0.00004f) + arm * MathF.Tau / 3;
            float distance = radius * (2.9f - age % 75 / 34f);
            var offset = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle) * 0.62f) * distance;
            Emit(map, StarDefs.QING_StarShard, center + offset, radius * 0.7f, Silver,
                velocity: offset * -3f, seconds: 0.18f);
        }
    }
}

public sealed class Hediff_StarAvatar : Hediff
{
    private int healingTicks, limbTicks, furyTicks;
    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref healingTicks, "healingTicks");
        Scribe_Values.Look(ref limbTicks, "limbTicks");
        Scribe_Values.Look(ref furyTicks, "furyTicks");
    }

    private bool Mastered(HediffDef branch) => pawn.health.hediffSet.GetFirstHediffOfDef(branch)?.Severity >= 5f;

    public override void Notify_KilledPawn(Pawn victim, DamageInfo? dinfo)
    {
        base.Notify_KilledPawn(victim, dinfo);
        if (!victim.HostileTo(pawn) || !Mastered(StarDefs.QING_StarWar)) return;
        var fury = pawn.health.hediffSet.GetFirstHediffOfDef(StarDefs.QING_StarFury);
        if (fury == null) pawn.health.AddHediff(StarDefs.QING_StarFury);
        else fury.Severity = Math.Min(5, fury.Severity + 1);
        furyTicks = 1800;
    }

    public override void PostTickInterval(int delta)
    {
        base.PostTickInterval(delta);
        if (furyTicks > 0 && (furyTicks -= delta) <= 0)
        {
            var fury = pawn.health.hediffSet.GetFirstHediffOfDef(StarDefs.QING_StarFury);
            if (fury != null) pawn.health.RemoveHediff(fury);
        }
        healingTicks += delta;
        if (healingTicks < 600) return;
        healingTicks -= 600;
        if (pawn.Spawned && Mastered(StarDefs.QING_StarWar) && Mastered(StarDefs.QING_StarLife) &&
            Mastered(StarDefs.QING_StarCraft))
            FleckMaker.Static(pawn.DrawPos, pawn.Map, StarDefs.QING_Fleck_StarDust, 1.5f);
        if (!Mastered(StarDefs.QING_StarLife)) return;
        var set = pawn.health.hediffSet;
        var injury = set.hediffs.OfType<Hediff_Injury>().FirstOrDefault(h => h.def.everCurableByItem);
        injury?.Heal(injury.IsPermanent() ? 0.1f : 1f);
        limbTicks += 600;
        if (limbTicks < GenDate.TicksPerDay * 5) return;
        var missing = set.GetMissingPartsCommonAncestors().FirstOrDefault(h =>
            !set.PartOrAnyAncestorHasDirectlyAddedParts(h.Part));
        if (missing == null) return;
        pawn.health.RestorePart(missing.Part);
        limbTicks = 0;
    }
}

[HarmonyPatch(typeof(QualityUtility), nameof(QualityUtility.GenerateQualityCreatedByPawn),
    new[] { typeof(Pawn), typeof(SkillDef), typeof(bool) })]
[QingPatchOwner("Trait")]
internal static class StarCraftQuality
{
    [HarmonyPostfix]
    private static void Postfix(Pawn pawn, ref QualityCategory __result)
    {
        if (__result < QualityCategory.Legendary &&
            pawn.health.hediffSet.GetFirstHediffOfDef(StarDefs.QING_StarCraft)?.Severity >= 5 &&
            Rand.Chance(0.25f))
        {
            __result++;
            StarEffects.Flash(pawn);
        }
    }
}
