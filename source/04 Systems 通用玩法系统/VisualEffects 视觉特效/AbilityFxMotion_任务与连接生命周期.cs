#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits;

/// <summary>跨目标和任务的短时画面按地图管理。所有入口只读结算结果，不重新选择随机目标。</summary>
internal sealed partial class AbilityFxLifecycle
{
    private static Vector2 Plane(Vector3 v) => new(v.x, v.z);
    private static bool Visible(Pawn p, Map m) => p.Spawned && p.Map == m && !p.Dead &&
        !p.Position.Fogged(m) && !p.IsPsychologicallyInvisible();

    private static bool Enabled(AbilityDef def, bool finish) =>
        def.GetModExtension<QING_AbilityExtension_ContinuousFx>() is { } fx &&
        QingAbilityFxAPI.Allows(def, fx, finish);

    // 不在逐帧路径调用医疗组件的随机截取逻辑。只检查半径内的格子，每十五刻刷新一次。
    private void Preview(Entry entry, AbilityFxGeometry g, CellRect view, int now, float progress, float alpha)
    {
        var c = entry.Context;
        bool recall = entry.Cue.visual == QingFxVisual.Recall;
        IntVec3 center = recall ? c.Target.Cell : c.Caster.Position;
        if (recall && view.ExpandedBy(2).Contains(c.Caster.Position) && Visible(c.Caster, map))
            g.Beacon(Plane(c.Caster.DrawPos), progress, alpha);
        if (!center.InBounds(map) || !view.ExpandedBy(7).Contains(center)) return;
        entry.Candidates ??= new List<Pawn>();
        if (entry.RefreshAt <= now)
        {
            entry.RefreshAt = now + 15;
            entry.Candidates.Clear();
            var heal = recall ? null : c.Ability.CompOfType<CompAbilityEffect_GeneralHeal>();
            int count = GenRadial.NumCellsInRadius(entry.Cue.radius);
            for (int i = 0; i < count; i++)
            {
                var cell = center + GenRadial.RadialPattern[i];
                if (!cell.InBounds(map)) continue;
                var things = cell.GetThingList(map);
                for (int j = 0; j < things.Count; j++)
                {
                    if (things[j] is not Pawn pawn || pawn == c.Caster || pawn.Dead) continue;
                    if (recall ? pawn.Faction == Faction.OfPlayer : heal?.PreviewPatient(pawn) == true)
                        entry.Candidates.Add(pawn);
                }
            }
        }
        foreach (var pawn in entry.Candidates)
            if (Visible(pawn, map) && pawn.Position.InHorDistOf(center, entry.Cue.radius))
                g.Candidate(Plane(c.Caster.DrawPos), Plane(pawn.DrawPos), progress, alpha, recall);
    }

    private readonly record struct Result(AbilityDef Def, Pawn Caster, Pawn Subject, Vector2 Start,
        Vector2 End, int Tick, QingFxVisual Kind);
    private readonly List<Result> results = new();

    internal static void ShowResult(Ability ability, Pawn subject, QingFxVisual kind, IntVec3 departure = default)
    {
        try
        {
            var caster = ability.pawn;
            if (!caster.Spawned || !subject.Spawned || subject.Map != caster.Map ||
                !Enabled(ability.def, true)) return;
            var fx = caster.Map.GetComponent<TraitDraftVisualDrawer>()?.EnsureAbilityEffects();
            if (fx == null || fx.renderFaulted) return;
            var start = kind == QingFxVisual.Recall ? departure.ToVector3Shifted() : caster.DrawPos;
            var end = kind == QingFxVisual.Recall ? subject.Position.ToVector3Shifted() : subject.DrawPos;
            fx.results.Add(new Result(ability.def, caster, subject, Plane(start), Plane(end), GenTicks.TicksGame, kind));
        }
        catch (Exception e) { Log.ErrorOnce("[QING] 技能落点特效登记失败：" + e, 1904561); }
    }

    private sealed class Link(Hediff_PainGraft owner)
    {
        internal readonly Hediff_PainGraft Owner = owner;
        internal int Pulse = -1;
        internal int Seen;
    }

    private readonly List<Link> links = new();
    private AbilityDef? graftDef;

    // 复用原有十刻一次的连接维护，读档后由仍存在的 Hediff 自动重新登记。
    internal static bool TrackGraft(Hediff_PainGraft owner, bool transfer = false)
    {
        try
        {
            var map = owner.pawn?.Map;
            if (map == null || owner.targetPawn?.Map != map) return false;
            var fx = map.GetComponent<TraitDraftVisualDrawer>()?.EnsureAbilityEffects();
            if (fx == null || fx.renderFaulted) return false;
            fx.graftDef ??= DefDatabase<AbilityDef>.GetNamedSilentFail("QING_Ability_PainGraft");
            if (fx.graftDef == null || !Enabled(fx.graftDef, true)) return false;
            Link? link = null;
            foreach (var item in fx.links)
                if (item.Owner == owner) { link = item; break; }
            if (link == null)
            {
                link = new Link(owner);
                fx.links.Add(link);
            }
            link.Seen = GenTicks.TicksGame;
            if (transfer) link.Pulse = link.Seen;
            return true;
        }
        catch (Exception e)
        {
            Log.ErrorOnce("[QING] 痛楚嫁接特效登记失败：" + e, 1904562);
            return false;
        }
    }

    internal void EndLink(Hediff_PainGraft owner)
    {
        for (int i = links.Count - 1; i >= 0; i--)
            if (links[i].Owner == owner) links.RemoveAt(i);
    }

    private bool HasMotion => results.Count + links.Count + trails.Count != 0;

    private void PruneMotion(int now)
    {
        for (int i = results.Count - 1; i >= 0; i--)
        {
            var r = results[i];
            if (now - r.Tick >= (r.Kind == QingFxVisual.Mirror ? 81 : 72) ||
                r.Subject.Map != map || r.Caster.Map != map) results.RemoveAt(i);
        }
        for (int i = links.Count - 1; i >= 0; i--)
            if (now - links[i].Seen > 12 || links[i].Owner.targetPawn?.Map != map ||
                links[i].Owner.pawn?.Map != map) links.RemoveAt(i);
        for (int i = trails.Count - 1; i >= 0; i--)
            if (now - trails[i].Last >= 18 || trails[i].Pawn.Map != map) trails.RemoveAt(i);
    }

    private void DrawMotion(AbilityFxGeometry g, CellRect view, int now)
    {
        var visible = view.ExpandedBy(5);
        foreach (var r in results)
        {
            if (!Enabled(r.Def, true) || !Visible(r.Subject, map) || !Visible(r.Caster, map)) continue;
            if (!visible.Contains(new IntVec3((int)r.Start.x, 0, (int)r.Start.y)) && !visible.Contains(r.Subject.Position) &&
                !visible.Contains(r.Caster.Position)) continue;
            int age = now - r.Tick;
            if (r.Kind == QingFxVisual.Mirror)
                g.Mirror(r.End, 1, age / 81f, 1 - age / 81f);
            else if (r.Kind == QingFxVisual.Recall)
                g.Arrival(r.Start, r.End, age / 72f, true);
            else
                g.Arrival(Plane(r.Caster.DrawPos), Plane(r.Subject.DrawPos), age / 72f, false);
        }
        if (graftDef != null && links.Count != 0 && Enabled(graftDef, true))
        {
            foreach (var link in links)
            {
                var source = link.Owner.pawn;
                var target = link.Owner.targetPawn;
                if (source == null || target == null || !Visible(source, map) || !Visible(target, map)) continue;
                Vector2 from = Plane(source.DrawPos), to = Plane(target.DrawPos);
                if (Math.Max(from.x, to.x) < visible.minX || Math.Min(from.x, to.x) > visible.maxX ||
                    Math.Max(from.y, to.y) < visible.minZ || Math.Min(from.y, to.y) > visible.maxZ) continue;
                g.Graft(from, to, now % 6283, 1, link.Pulse < 0 ? -1 : now - link.Pulse);
            }
        }
        foreach (var trail in trails)
            if (visible.ExpandedBy(5).Contains(trail.Pawn.Position) && Visible(trail.Pawn, map) &&
                QingAbilityFxAPI.AllowsTask(trail.Def)) trail.Draw(g, now);
    }

    // 记录真实位置与朝向，固定容量覆盖最后十六刻。路径中断不发终点环，也不跨传送点连线。
    internal sealed class Trail(Pawn pawn, AbilityDef def, int start)
    {
        internal readonly Pawn Pawn = pawn;
        internal readonly AbilityDef Def = def;
        internal int Last;
        private readonly Vector3[] positions = new Vector3[16];
        private readonly Rot4[] rotations = new Rot4[16];
        private int count;
        private int head;
        private int arrived = -1;
        private Vector2 origin;
        private bool skipGhost;

        internal void Record(int now, bool done)
        {
            var pos = Pawn.DrawPos;
            if (count > 0 && (now - Last > 1 || (pos - positions[head]).sqrMagnitude > 2.56f)) count = 0;
            if (count == 0) origin = Plane(pos);
            if (count == 0 || now != Last)
            {
                head = (head + 1) & 15;
                count = Math.Min(16, count + 1);
            }
            positions[head] = pos;
            rotations[head] = Pawn.Rotation;
            Last = now;
            if (done) arrived = now;
        }

        internal void Draw(AbilityFxGeometry g, int now)
        {
            if (count == 0) return;
            if (now - start < 15) g.DashRing(origin, (now - start) / 15f, false);
            if (arrived >= 0 && now - arrived < 16)
                g.DashRing(Plane(positions[head]), (now - arrived) / 16f, true);
            for (int i = 1; i < count && i + now - Last < 16; i++)
            {
                int index = (head - i) & 15;
                g.DashLine(Plane(positions[index]), Plane(positions[(index + 1) & 15]), 1 - (i + now - Last) / 16f);
            }
            if (skipGhost) return;
            try
            {
                // 使用游戏的原生剪影和三档固定透明度，不重复执行角色绘制树，不保存角色贴图。
                Graphic? graphic = Pawn.Drawer?.renderer?.SilhouetteGraphic;
                if (graphic == null) return;
                for (int i = 3; i >= 1; i--)
                {
                    int offset = i * 4 - (now - Last);
                    if (offset <= 0 || offset >= count) continue;
                    int index = (head - offset) & 15;
                    var rot = rotations[index];
                    var pos = positions[index];
                    if ((pos - Pawn.DrawPos).sqrMagnitude < .035f) continue;
                    if (graphic.MatAt(rot).mainTexture is not Texture2D texture) continue;
                    var mat = MaterialPool.MatFrom(texture, ShaderDatabase.Transparent,
                        new Color(.31f, .84f, 1f, (4 - i) * .15f));
                    pos.y = AltitudeLayer.MoteOverhead.AltitudeFor();
                    Graphics.DrawMesh(graphic.MeshAt(rot), pos, Quaternion.identity, mat, 0);
                }
            }
            catch (Exception e)
            {
                skipGhost = true;
                Log.WarningOnce("[QING] 当前角色剪影不可用，瞬步保留轨迹：" + e.Message, 1904563);
            }
        }
    }

    private readonly List<Trail> trails = new();

    internal static Trail? Sample(Trail? trail, Pawn pawn, AbilityDef def, bool done)
    {
        try
        {
            if (!pawn.Spawned || !QingAbilityFxAPI.AllowsTask(def)) return null;
            int now = GenTicks.TicksGame;
            if (trail == null || now - trail.Last >= 18)
            {
                var fx = pawn.Map.GetComponent<TraitDraftVisualDrawer>()?.EnsureAbilityEffects();
                if (fx == null || fx.renderFaulted) return null;
                trail = new Trail(pawn, def, now);
                fx.trails.Add(trail);
            }
            trail.Record(now, done);
        }
        catch (Exception e) { Log.ErrorOnce("[QING] 瞬步轨迹采样失败：" + e, 1904564); }
        return trail;
    }
}
