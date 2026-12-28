using RimWorld;
using System;
using System.Collections.Generic;
using Verse;
using Verse.AI;
using UnityEngine;

namespace QING_Traits;

public sealed class CompProperties_FireLane : CompProperties_AbilityEffect
{
    public CompProperties_FireLane() => compClass = typeof(CompAbilityEffect_FireLane);
}

internal sealed class CompAbilityEffect_FireLane : CompAbilityEffect
{
    private readonly List<IntVec3> preview = new();

    internal static Verb Weapon(Pawn pawn)
    {
        Verb verb = pawn.equipment?.PrimaryEq?.PrimaryVerb;
        if (verb == null || !verb.verbProps.Ranged || verb.verbProps.onlyManualCast ||
            verb.verbProps.CausesExplosion ||
            verb.verbProps.defaultProjectile?.projectile is not { flyOverhead: false, explosionRadius: <= 0f })
            return null;
        return verb;
    }

    public override bool GizmoDisabled(out string reason)
    {
        if (Weapon(parent.pawn) == null)
        {
            reason = "QING_FireLane_Weapon".Translate().ToString();
            return true;
        }
        return base.GizmoDisabled(out reason);
    }

    public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
    {
        Pawn pawn = parent.pawn;
        Verb weapon = Weapon(pawn);
        if (weapon != null && weapon.Available() && !weapon.ApparelPreventsShooting() && target.Cell != pawn.Position &&
            pawn.Position.InHorDistOf(target.Cell, weapon.EffectiveRange))
            return true;
        if (throwMessages)
            Messages.Message("QING_FireLane_Invalid".Translate(), pawn, MessageTypeDefOf.RejectInput, false);
        return false;
    }

    // 夹角不超过 30°。用点积平方比较，避免对每个目标做反三角运算。
    internal static bool InCone(IntVec3 aim, IntVec3 delta, float range)
    {
        int dot = aim.x * delta.x + aim.z * delta.z;
        int distanceSq = delta.x * delta.x + delta.z * delta.z;
        return dot > 0 && distanceSq <= range * range &&
            4 * dot * dot >= 3 * distanceSq * (aim.x * aim.x + aim.z * aim.z);
    }

    public override void DrawEffectPreview(LocalTargetInfo target)
    {
        Pawn pawn = parent.pawn;
        Verb weapon = Weapon(pawn);
        if (weapon == null || !target.IsValid || target.Cell == pawn.Position) return;
        float range = Math.Min(weapon.EffectiveRange, parent.verb.EffectiveRange);
        CollectCells(pawn, target.Cell, range, preview);
        if (preview.Count > 0) GenDraw.DrawFieldEdges(preview);
    }

    internal static void CollectCells(Pawn pawn, IntVec3 target, float range, List<IntVec3> preview)
    {
        IntVec3 aim = target - pawn.Position;
        preview.Clear();
        int count = GenRadial.NumCellsInRadius(range);
        for (int i = 1; i < count; i++)
        {
            IntVec3 delta = GenRadial.RadialPattern[i];
            IntVec3 cell = pawn.Position + delta;
            if (InCone(aim, delta, range) && cell.InBounds(pawn.Map) &&
                GenSight.LineOfSight(pawn.Position, cell, pawn.Map))
                preview.Add(cell);
        }
    }
}

// 只保存活跃任务的引用，读档后由任务首次 tick 重新登记。
public sealed class MapComponent_FireLane(Map map) : MapComponent(map)
{
    private readonly List<JobDriver_FireLane> active = new();

    internal bool HasActive => active.Count > 0;

    internal void Register(JobDriver_FireLane driver)
    {
        active.Add(driver);
        map.GetComponent<TraitDraftVisualDrawer>().EnsureAbilityEffects().FireLanes = this;
    }

    internal void Append(AbilityFxGeometry geometry, CellRect view)
    {
        foreach (var driver in active)
            if (driver.IsActive(map)) driver.AppendVisuals(geometry, view);
    }

    public override void MapComponentUpdate()
    {
        for (int i = active.Count - 1; i >= 0; i--)
            if (!active[i].IsActive(map)) active.RemoveAt(i);
    }
}

public sealed class JobDriver_FireLane : JobDriver_TraitAction
{
    private const int DurationTicks = 30 * 60;
    private IntVec3 origin = IntVec3.Invalid;
    private bool registered;
    // 只记录画面上尚未落地的曳光，不写入存档，也不占用游戏随机数序列。
    private readonly List<(int tick, Vector3 point, bool dust)> impacts = new(16);

    // 临时视觉数据与原有覆盖格共用半秒刷新节奏。离开任务后不再保留目标引用。
    private readonly float[] rays = new float[61];
    private readonly List<Pawn> pinned = new();
    private float bearing, visualRange;

    internal bool IsActive(Map current) =>
        pawn.Map == current && pawn.jobs?.curDriver == this && pawn.Position == origin;

    private static float SweepDegrees(int elapsed) => 26f * MathF.Sin(elapsed * (MathF.PI / 48f));

    internal void AppendVisuals(AbilityFxGeometry geometry, CellRect view)
    {
        if (!QingAbilityFxAPI.AllowsTask(job.ability.def) ||
            !view.ExpandedBy((int)MathF.Ceiling(visualRange) + 2).Contains(origin)) return;
        int tick = DurationTicks - ticksLeftThisToil;
        Vector3 center = origin.ToVector3Shifted();
        // 弹道正角从北向东，绘图正角从东向北。
        geometry.FireSector(new Vector2(center.x, center.z), bearing, visualRange, rays, tick, -SweepDegrees(tick));
        foreach (Pawn enemy in pinned)
        {
            if (!enemy.Spawned || enemy.Map != pawn.Map || enemy.DeadOrDowned ||
                enemy.Position.Fogged(pawn.Map) || enemy.IsPsychologicallyInvisible() ||
                !enemy.health.hediffSet.HasHediff(QING_TraitsDefOf.QING_PinnedDown)) continue;
            Vector3 point = enemy.DrawPos;
            geometry.Pinned(new Vector2(point.x, point.z), tick);
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref origin, "qingFireOrigin", IntVec3.Invalid);
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        AddFailCondition(() => LostAbility || (origin.IsValid && origin != pawn.Position)
            || CompAbilityEffect_FireLane.Weapon(pawn) == null);
        Toil hold = Toils_General.Wait(DurationTicks);
        hold.handlingFacing = true;
        hold.initAction += () =>
        {
            if (!BeginCast()) return;
            origin = pawn.Position;
            AbilityAudio.Play(job.ability, pawn);
            pawn.rotationTracker.FaceCell(TargetA.Cell);
        };
        hold.tickAction = () =>
        {
            if (!registered || ticksLeftThisToil % 30 == 0)
            {
                Verb weapon = CompAbilityEffect_FireLane.Weapon(pawn);
                if (weapon == null) return;
                float range = Math.Min(weapon.EffectiveRange, job.ability.verb.EffectiveRange);
                visualRange = range;
                IntVec3 aim = TargetA.Cell - origin;
                bearing = MathF.Atan2(aim.z, aim.x) * (180f / MathF.PI);
                for (int i = 0; i < rays.Length; i++)
                {
                    float angle = (bearing + i - 30) * (MathF.PI / 180f);
                    rays[i] = ClearDistance(pawn.Map, new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)), range);
                }
                if (!registered)
                {
                    pawn.Map.GetComponent<MapComponent_FireLane>().Register(this);
                    registered = true;
                }
            }
            TickBarrage();
            if (ticksLeftThisToil % 12 == 11) Sweep();
        };
        hold.WithProgressBarToilDelay(TargetIndex.A);
        hold.AddFinishAction(() =>
        {
            if (origin.IsValid) AbilityAudio.Play(job.ability, pawn, false);
            pawn.stances.CancelBusyStanceSoft();
        });
        yield return hold;
    }

    private void TickBarrage()
    {
        Map map = pawn.Map;
        if (!QingAbilityFxAPI.Active(job.ability.def.defName) || map != Find.CurrentMap || !origin.IsValid || pawn.Position != origin)
        {
            impacts.Clear();
            return;
        }

        int now = GenTicks.TicksGame;
        for (int i = impacts.Count - 1; i >= 0; i--)
        {
            var hit = impacts[i];
            if (now < hit.tick) continue;
            impacts.RemoveAt(i);
            FleckMaker.Static(hit.point, map, FleckDefOf.MicroSparks, 0.48f);
            if (hit.dust) FleckMaker.ThrowDustPuff(hit.point, map, 0.38f);
        }

        // 每四 tick 三条曳光。主束往返横扫，第三条在整个扇区内散射。
        int elapsed = DurationTicks - ticksLeftThisToil;
        if (elapsed % 4 != 0) return;
        Verb weapon = CompAbilityEffect_FireLane.Weapon(pawn);
        if (weapon == null) return;
        float range = Math.Min(weapon.EffectiveRange, job.ability.verb.EffectiveRange);
        IntVec3 aim = TargetA.Cell - origin;
        float bearing = MathF.Atan2(aim.x, aim.z);
        float sweep = SweepDegrees(elapsed);
        Vector3 start = origin.ToVector3Shifted();
        for (int i = 0; i < 3; i++)
        {
            float noise = MathF.Sin(elapsed * 7.31f + pawn.thingIDNumber % 997 + i * 4.73f);
            float offset = i == 2 ? noise * 29.5f : sweep + (i == 0 ? -2f : 2f) + noise * 1.9f;
            float angle = bearing + offset * (MathF.PI / 180f);
            Vector3 dir = new(MathF.Sin(angle), 0f, MathF.Cos(angle));
            float distance = ClearDistance(map, dir, range);
            if (distance < 0.8f) continue;
            if (i == 0) FleckMaker.Static(start + dir * 0.65f, map, FleckDefOf.ShotFlash, 0.85f);

            // 首尾各预留半条光迹，避免长条贴图伸进墙后。飞行寿命按整 tick 对齐。
            float length = Math.Min(2.8f, (distance - 0.55f) * 0.55f);
            float travel = distance - 0.55f - length;
            int ticks = Math.Max(2, (int)MathF.Ceiling(travel / (1.45f + i * 0.18f)));
            map.flecks.CreateFleck(new FleckCreationData
            {
                def = QING_TraitsDefOf.QING_Fleck_FireLaneTracer,
                spawnPosition = start + dir * (0.55f + length / 2f),
                velocity = dir * (travel * 60f / ticks),
                rotation = angle * (180f / MathF.PI),
                scale = length / 2.8f,
                solidTimeOverride = (ticks - 1) / 60f,
                ageTicksOverride = -1
            });
            impacts.Add((now + ticks, start + dir * distance, i == 0));
        }
    }

    // 从格心沿射线逐一穿过网格边界，使用与原版视线相同的遮挡判断。
    private float ClearDistance(Map map, Vector3 dir, float range)
    {
        IntVec3 cell = origin;
        float dx = 1f / MathF.Abs(dir.x), dz = 1f / MathF.Abs(dir.z);
        float nextX = dx / 2f, nextZ = dz / 2f;
        while (Math.Min(nextX, nextZ) < range)
        {
            float boundary = Math.Min(nextX, nextZ);
            if (nextX == boundary)
            {
                cell.x += Math.Sign(dir.x);
                nextX += dx;
            }
            if (nextZ == boundary)
            {
                cell.z += Math.Sign(dir.z);
                nextZ += dz;
            }
            if (!cell.InBounds(map) || !cell.CanBeSeenOverFast(map)) return boundary - 0.04f;
        }
        return range;
    }

    private void Sweep()
    {
        Verb weapon = CompAbilityEffect_FireLane.Weapon(pawn);
        if (weapon == null || pawn.stances.stunner.Stunned || !weapon.Available()) return;
        float range = Math.Min(weapon.EffectiveRange, job.ability.verb.EffectiveRange);
        IntVec3 aim = TargetA.Cell - origin;
        pinned.Clear();
        Pawn nearest = null;
        int best = int.MaxValue;
        var pawns = pawn.Map.mapPawns.AllPawnsSpawned;
        for (int i = pawns.Count - 1; i >= 0; --i)
        {
            Pawn enemy = pawns[i];
            if (enemy.DeadOrDowned || !CompAbilityEffect_FireLane.InCone(aim, enemy.Position - origin, range)
                || !enemy.HostileTo(pawn)
                || !GenSight.LineOfSight(origin, enemy.Position, pawn.Map)
                || !weapon.CanHitTarget(enemy)) continue;

            Refresh(enemy, QING_TraitsDefOf.QING_PinnedDown);
            pinned.Add(enemy);
            int distance = origin.DistanceToSquared(enemy.Position);
            if (distance >= best) continue;
            nearest = enemy;
            best = distance;
        }

        // 不重置武器冷却，不跳过瞄准、连射或弹药检查。
        if (nearest != null && !pawn.stances.FullBodyBusy && !weapon.Bursting)
            weapon.TryStartCastOn(nearest, canHitNonTargetPawns: false, preventFriendlyFire: true);
    }
}
