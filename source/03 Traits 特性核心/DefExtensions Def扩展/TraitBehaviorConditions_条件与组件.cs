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
    private static string? Param(List<QING_CheckerParameter>? values,string key) =>
        values?.FirstOrDefault(x => x?.key == key)?.value;

    // 检测器有专用参数。未知模式不推断，也不为说明运行地图或目标扫描。
    internal static string? Check(string id,List<QING_CheckerParameter>? values)
    {
        string? V(string key) => Param(values,key);
        return id switch
        {
            "PawnSpaceHabitat" when V("mode")?.ToLowerInvariant() == "inspace" => B("Space"),
            "PawnMentalState_InAnyMentalState" => B("Mental"),
            "PawnBodyPart_HasOldInjury" when V("countDistinctParts") == "true" => B("Scars"),
            "PawnBodyPart_HasOldInjury" when V("permanentOnly") == "true" => B("Permanent"),
            "PawnApparel" when V("mode") == "naked" => B("Naked"),
            "PawnDraft" when V("requireDrafted") == "true" => B("Drafted"),
            "PawnLight" when V("requireDarkness") == "true" => B("Dark"),
            "PawnWeather" when V("mode") == "rain" => B("Rain"),
            "PawnMood" when V("minMood") is string mood => B("Mood",mood),
            "PawnSeason" => B("Season"),
            "PawnTimeOfDay" when V("startHour") is string start && V("endHour") is string end => B("Hour",start,end),
            "PawnColonyMentalStateCount" => B("CountMental"),
            "PawnJob" when V("requirePlayerForced") == "true" => B("Job"),
            "PawnNearbyLivingThingChecker" when V("targetKinds") == "mechanoid" && V("checkMode") == "hasTarget" && V("detectionRadius") is string range =>
                B("Nearby",range),
            _ => null
        };
    }

    // 只列出单一阶段中确定的属性，不把多阶段的最高值当作常驻收益。
    private static string StageEffects(HediffDef? source)
    {
        if (source?.stages is not [var stage] || stage == null) return "";
        return StageLine(stage);
    }

    private static string StageLine(HediffStage stage)
    {
        List<string> effects = [];
        if (stage.painFactor != 1f)
            effects.Add("QING_Mech_Pain".Translate(Percent(stage.painFactor)).ToString());
        foreach (var offset in stage.statOffsets ?? [])
            if (offset?.stat != null) effects.Add($"{offset.stat.LabelCap} {offset.ValueToStringAsOffset}");
        foreach (var factor in stage.statFactors ?? [])
            if (factor?.stat != null) effects.Add($"{factor.stat.LabelCap} {factor.ToStringAsFactor}");
        foreach (var cap in stage.capMods ?? [])
            if (cap?.capacity != null && cap.offset != 0f)
                effects.Add($"{cap.capacity.LabelCap} {cap.offset.ToString("+0.##%;-0.##%;0%", CultureInfo.InvariantCulture)}");
        foreach (var cap in stage.capMods ?? [])
            if (cap?.capacity != null && cap.postFactor != 1f)
                effects.Add($"{cap.capacity.LabelCap} × {Percent(cap.postFactor)}");
        if (stage.regeneration > 0f) effects.Add(B("Regeneration", Num(stage.regeneration)));
        foreach (var need in stage.disablesNeeds ?? [])
            if (need != null) effects.Add(B("DisableNeed", need.LabelCap.ToString()));
        return Join(effects);
    }

    private void Conditions(HediffApplicationConfig a)
    {
        List<string?> rows = [];
        if (a.conditionCheckers is [var id])
        {
            string? test = Check(id,a.checkerParameters);
            if (id == "PawnBodyPart_HasOldInjury" && test != null && Param(a.checkerParameters,"minCount") is string min)
            {
                var max = Param(a.checkerParameters,"maxCount");
                var count = max == null ? "≥ " + min : min == max ? min : min + "–" + max;
                var detail = count + "  ·  " + StageEffects(a.hediffDef);
                int slot = items.FindIndex(x => x.Name == test);
                if (slot < 0) Add(test, detail);
                else items[slot] = items[slot] with { Text = Lines(items[slot].Text,detail) };
                return;
            }
            rows.Add(test);
        }
        if (a.requireDarkness == true) rows.Add(B("Dark"));
        if (a.onlyWhenSick) rows.Add(B("Sick"));
        if (a.onlyWhenDrafted) rows.Add(B("Drafted"));
        if (a.activateOnKill)
        {
            if (a.killMustBeHumanlike) rows.Add(B("Humanlike"));
            if (a.killMustBeAnimal) rows.Add(B("Animals"));
            if (a.killMustBeMechanoid) rows.Add(B("Mechs"));
            if (a.durationTicks > 0 && a.hediffDef?.comps?.OfType<HediffCompProperties_Disappears>().Any() == true)
                rows.Add(B("Duration",Time(a.durationTicks)));
        }
        if (a.minMood > 0) rows.Add(B("Mood",Num(a.minMood)));
        if (a.maxMood < 100) rows.Add(B("Low",Num(a.maxMood)));
        if (a.requiredGameConditions != null) rows.Add(Join(a.requiredGameConditions.Select(Label<GameConditionDef>)));
        if (a.requiredHediffs is { Count: > 0 })
            rows.Add(Join(a.requiredHediffs.Select(Label<HediffDef>).OfType<string>().Select(n => B("While", n))));
        if (a.requiredColonyTraits is {Count:>0})
        {
            var required = Join(a.requiredColonyTraits.Where(n => !n.NullOrEmpty()).Select(n => DefDatabase<TraitDef>.GetNamedSilentFail(n))
                .Where(t => t != null).Select(TraitName),B("Either"));
            if (required.Length > 0) rows.Add(B("Colony",required));
        }
        if (a.affectWholeMap || a.effectRadius > 0)
        {
            rows.Add(a.affectWholeMap ? B("Map") : Radius(a.effectRadius));
            if (a.affectAllies) rows.Add(B("Allies"));
            if (a.affectEnemies) rows.Add(B("Enemies"));
            if (a.affectAnimals) rows.Add(B("Animals"));
            if (a.affectEveryone) rows.Add(B("Everyone"));
            if (a.onlyGiveToSlaves) rows.Add(B("Slaves"));
            if (a.onlyAffectMechanoids) rows.Add(a.onlyOwnedMechanoids ? B("OwnMech") : B("Mechs"));
            if (a.developmentalStageStrings is ["Child"]) rows.Add(B("Child"));
            rows.Add(a.affectSelf ? B("Include") : B("Other"));
        }
        if (a.activateOnKill || a.IsRadiusEffect)
            Add(B(a.activateOnKill ? "Kill" : "Aura"), Lines(Join(rows), a.hediffDef?.label, StageEffects(a.hediffDef)),
                guide: a.activateOnKill ? "Kill" : "Aura");
        else if (Join(rows) is { Length: > 0 } condition)
        {
            if (a.requiredColonyTraits is { Count: > 0 } || a.requiredHediffs is { Count: > 0 })
            {
                Add(B("Resonance"), condition, guide: "Resonance");
                Add(B("ResonanceEffect"), Lines(a.hediffDef?.label, StageEffects(a.hediffDef)), guide: "ResonanceEffect");
            }
            else Add(B("Condition"),Lines(condition, a.hediffDef?.label, StageEffects(a.hediffDef)));
        }
    }

    private void Special(HediffDef h,HediffCompProperties c)
    {
        switch (c)
        {
            case HediffCompProperties_MentalImmunity immunity:
                Add(B("MentalShield"), immunity.immunityMode == QING_MentalImmunityMode.All
                    ? B("AllStates") : Join((immunity.mentalStates ?? []).Select(x => x?.label)),
                    h,c,guide: "Immunity");
                break;
            case QING_HediffCompProperties_DynamicTrigger d when d.conditionCheckerIds.NullOrEmpty():
                var test = Check(d.conditionCheckerId,d.checkerParameters);
                if (test != null)
                    Add(B("Dynamic"),Lines(d.invertCondition ? B("Invert",test) : test,
                        DynamicStages(h, d),Cool(d.cooldownTicks)),h,c);
                break;
            case HediffCompProperties_QING_RangeCounter range when range.entries != null:
                foreach (var x in range.entries)
                {
                    if (x == null) continue;
                    var kind = x.targetType.ToString() switch
                    {
                        "Corpses" => B("Corpses"), "Enemies" => B("Enemies"), _ => null
                    };
                    if (kind == null) continue;
                    bool levels = x.levelMode == RangeCountLevelMode.LevelStack;
                    float countPerStage = levels ? x.levelPerCount : x.severityPerCount > 0 ? 1f / x.severityPerCount : 0f;
                    Add(B("Range"),Lines(Join([kind,Radius(x.radius),
                        x.maxCount > 0 ? B("CountCap",Num(x.maxCount)) : null]),
                        B("CheckEvery", Time(x.checkIntervalTicks)),
                        levels ? B("LevelStep",Num(Math.Max(1,x.levelUpPerCheck)),Num(Math.Max(1,x.levelDownPerCheck))) :
                            x.severityDownPerCheck > 0 ? B("Fade",Num(x.severityDownPerCheck)) : null,
                        countPerStage > 0 ? StageTable(h, (stage, _) =>
                            B("CountFrom",Num(Math.Ceiling(stage.minSeverity * countPerStage)))) : null));
                }
                break;
            case HediffCompProperties_TitanStrength titan:
                Add(B("Load"), StageTable(h, (_, i) => Join([
                    B("Kilograms",Num(i * HediffComp_TitanStrength.KilogramsPerLevel)),
                    titan.armorPenetrationOffsets is { } offsets && i < offsets.Count && offsets[i] > 0
                        ? B("Penetration",Percent(offsets[i])) : null])));
                break;
            case HediffCompProperties_SlaveMasterDominance master when master.maxStage > 0:
                Add(B("Masters"),StageTable(h, (stage, _) =>
                    B("CountFrom",Num(Math.Round(stage.minSeverity * master.maxStage)))));
                break;
            case HediffCompProperties_DamageLimiter l:
                Add(B("Limit"),Lines(
                    Join([l.minDamagePerHit > 0 ? B("Floor",Num(l.minDamagePerHit)) : null,
                        l.maxDamagePerHit > 0 ? B("Ceiling",Num(l.maxDamagePerHit)) : null,
                        l.totalCharges > 0 ? B("Times",Num(l.totalCharges)) : null,
                        l.maxDamagePerHit > 0 && l.totalCharges > 0 ? B("AboveCap") : null,
                        l.maxDamagePerHit > 0 && l.totalCharges < 0 || l.minDamagePerHit > 0 && l.separateChargesForMinLimit && l.totalChargesForMin < 0 ? B("Unlimited") : null]),
                    l.onlyWorkForDamageDefs is {Count:>0} ? Join([B("Restricted"),
                        Join(l.onlyWorkForDamageDefs.Select(Label<DamageDef>))]) : null,
                    l.excludeDamageDefs is {Count:>0} ? B("Blocked", Join(l.excludeDamageDefs.Select(Label<DamageDef>))) : null,
                    l.chargeRecoveryIntervalTicks > 0 ? B("Recover",Time(l.chargeRecoveryIntervalTicks)) : null,
                    l.cooldownMode == LimitCooldownMode.PeriodicResetCharges ? B("Reset",Time(l.cooldownTicks)) :
                        l.cooldownTicks > 0 && !l.removeParentHediffOnExpire ? B("Exhaust",Time(l.cooldownTicks)) : null,
                    LimitEffects(l, h),
                    Cool(l.cooldownTicksPerTrigger)),h,c,guide: l.maxDamagePerHit > 0 ? "Max" : "Min");
                if (l.giveHediffToSelfUseLevelStack && !l.giveHediffToSelfOnTrigger.NullOrEmpty() &&
                    DefDatabase<HediffDef>.GetNamedSilentFail(l.giveHediffToSelfOnTrigger) is { } stacked)
                    LevelEffects(stacked);
                break;
            case HediffCompProperties_Shield sh:
                Add(B("Shield"),Lines(h.label,
                    ShieldStats(sh),
                    sh.HasBreakRewards && Rewards(sh.onBreakRewards) is { Length: > 0 } burst ? B("BreakEffect", burst) : null),h,c);
                break;
            case CompProperties_QING_PsychicRegen focus:
                Add(B("Psy"),Lines(
                    focus.onlyRegenBelowThreshold ? B("Below",Percent(focus.regenThreshold)) : null,
                    B("Rate",Time(focus.regenIntervalTicks),Percent(focus.psyfocusGainPerInterval))));
                break;
            case HediffCompProperties_AutoRepair repair:
                Add(B("Repair"),Join([repair.repairWeapons ? B("Weapons") : null,
                    repair.repairApparel ? B("Clothes") : null,B("Rate",Time(60000),Percent(repair.repairPerDay))]));
                break;
            case HediffCompProperties_QING_SimpleHealing heal:
                Add(B("Healing"), Healing(heal));
                break;
            case HediffCompProperties_HealthRegen regen:
                Add(B("Needs"), Regen(regen));
                break;
            case HediffCompProperties_QING_Hovering hover:
                Add(B("Hover"),B("Move",Num(hover.hoverCellCost)));
                break;
            case HediffCompProperties_QING_WaterStriding water:
                Add(B("Water"),Lines(
                    water.waterDepthFilter.ToString() == "ShallowOnly" ? B("Shallow") : null,
                    B("Move",Num(water.waterCellCost)),water.ignoreSoakingWet ? B("Dry") : null));
                break;
            case QING_HediffCompProperties_HabitAccrual habit when habit.thresholds != null:
                if (habit.conditionCheckerId == "PawnLocation" && !habit.invertCondition &&
                    Param(habit.checkerParameters, "requireIndoors") == "true" && habit.decayMode == QING_HabitDecayMode.Reset)
                    Add(B("Habit"),Lines(B("Indoors",Time(habit.graceTicks)), StageTable(h, (stage, index) =>
                        habit.thresholds.FirstOrDefault(x => x != null && x.severity >= stage.minSeverity &&
                            (index + 1 == h.stages.Count || x.severity < h.stages[index + 1].minSeverity)) is { } threshold
                            ? B("FromTime",Time(threshold.minAccruedTicks)) : B("DefaultStage"))));
                else
                    Add(B("Habit"),Lines(Join(habit.thresholds.Where(x => x != null).Select(x => B("Hours",Num(x.minAccruedTicks/2500d)))),
                        B("Grace",B("Hours",Num(habit.graceTicks/2500d)))));
                break;
        }
    }
}
