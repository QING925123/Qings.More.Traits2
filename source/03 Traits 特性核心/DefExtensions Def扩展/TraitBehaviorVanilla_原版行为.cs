#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RimWorld;
using Verse;
using QING_Traits.MentalStates;

namespace QING_Traits;

internal sealed partial class TraitBehaviorResolver
{
    // 只解释原版给予器。自定义 CheckGive 可以完全忽略这些字段。
    private void Vanilla(TraitDef def, TraitDegreeData d, ref string? intro)
    {
        if (d.mentalStateGiverClass == typeof(TraitMentalStateGiver))
        {
            if (d.randomMentalState?.label is { Length: > 0 } state &&
                d.randomMentalStateMtbDaysMoodCurve is { PointsCount: > 0 } curve)
            {
                var rows = new List<string>();
                for (int i = 0; i < curve.PointsCount; i++)
                {
                    var point = curve[i];
                    var interval = point.y > 0 ? B("Days",Num(point.y)) : B("Off");
                    rows.Add(curve.PointsCount == 1 ? interval :
                        B("MoodPoint", Percent(point.x),interval));
                }
                Add(B("Spontaneous",state),
                    curve.PointsCount == 1 && curve[0].y > 0 ? B("Attempt",rows[0]) : Lines(B("Average"),Join(rows,"\n")));
            }
            if (d.forcedMentalState?.label is { Length: > 0 } forced && d.forcedMentalStateMtbDays > 0)
            {
                var profile = PanicProfileRegistry.ForTrait(def.defName);
                string? condition = profile?.DefName == d.forcedMentalState.defName ? profile.ThreatKind.ToString() switch
                {
                    "WildAnimal" => B("Animal",Num(profile.Radius)),
                    "Fire" => B("Fire",Num(profile.Radius)),
                    "AnomalyEntity" => B("Entity",Num(profile.Radius)),
                    _ => null
                } : null;
                if (profile?.DefName == d.forcedMentalState.defName && profile.ThreatKind.ToString() == "Confinement")
                {
                    condition = intro;
                    intro = null;
                }
                Add(B("Spontaneous",forced),Lines(condition,B("Attempt",B("Days",Num(d.forcedMentalStateMtbDays)))));
            }
        }
        var excluded = Join((d.disallowedMentalStates ?? []).Select(s => s?.label).Distinct());
        if (excluded.Length > 0) Add(B("Exclude"),excluded);
        var choices = Join((d.mentalBreakInspirationGainSet ?? []).Select(i => i?.label));
        if (choices.Length > 0 && d.mentalBreakInspirationGainChance > 0)
            Add(B("Inspire"),
                B("InspireTry",Percent(d.mentalBreakInspirationGainChance),choices));
        if (def.GetModExtension<ModExtension_QING_ActionLock>()?.locks?.Any(x =>
            x is { lockType: QingActionLockType.DraftBlock, target: QingActionLockTarget.Eating, foodOnly:true }) == true)
            Add(B("Lock"),B("Eating"));
    }

    internal static IEnumerable<string> Ingestion(TraitDegreeData data)
    {
        foreach (bool allow in new[] {false,true})
        foreach (var x in (allow ? data.extraThoughtsFromIngestion : data.disallowedThoughtsFromIngestion) ?? [])
        {
            if (x == null) continue;
            string? food = x.thing?.label ?? (x.meatSource.ToString() == "Humanlike" ? B("Human") : null);
            if (food.NullOrEmpty()) continue;
            foreach (var (name,list) in new[] { (B("Eat"),x.thoughts),
                (B("Direct"),x.thoughtsDirect),(B("Ingredient"),x.thoughtsAsIngredient) })
            {
                if (list == null) continue;
                var labels = Join(list.Where(t => t?.stages != null).Select(t => t.stages.FirstOrDefault(s => s != null && !s.label.NullOrEmpty())?.label)
                    .Where(t => t != null && !t.Contains('{')).Distinct());
                if (labels.Length > 0)
                    yield return Lines(food + " · " + name, allow ? B("Extra",labels) :
                        B("Skip",labels));
            }
        }
    }
}
