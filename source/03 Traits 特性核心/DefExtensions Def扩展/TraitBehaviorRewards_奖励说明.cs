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
    // 只翻译已核实的奖励类型，未知 Custom 和纯音画配置继续依赖原说明。
    private static string? Reward(TraitRewardConfig r)
    {
        string? target = r.target.ToString() switch
        {
            "Self" => B("Self"),
            "Attacker" => B("Attacker"),
            "Organizer" => B("Organizer"),
            "AllParticipants" when r.rewardType.ToString() is "Hediff" or "Mood" => B("Participants"),
            _ => null
        };
        var type = r.rewardType.ToString();
        var amount = Num(r.skillBoostAmount);
        var mood = r.thoughtDef.NullOrEmpty() ? null : DefDatabase<ThoughtDef>.GetNamedSilentFail(r.thoughtDef);
        var thought = mood?.stages?.FirstOrDefault(s => s?.label != null)?.label;
        string? value = type switch
        {
            "Hediff" or "HediffInRadius" when r.hediffDef?.label != null => Join([r.hediffDef.label,
                r.hediffSeverity > 0 && r.hediffSeverity != 1f ? B("Severity",Num(r.hediffSeverity)) : null,
                r.hediffDuration > 0 ? Time(r.hediffDuration) : null,
                r.hediffDurationPerDamage > 0 ? B("PerDmg",Time((int)r.hediffDurationPerDamage)) : null,
                r.hediffRandomBodyPart ? B("Part") : null,
                r.hediffRemoveOldHediff ? B("Replace") :
                    type != "Hediff" ? null :
                    r.hediffStackMode == HediffStackMode.Accumulate && r.hediffSeverity >= 0 ? B("Accumulate") :
                    r.hediffDuration > 0 ? B("RefreshDuration") : null]),
            "HediffRemove" when r.hediffDefToRemove?.label != null => B("Remove",r.hediffDefToRemove.label),
            "SpawnItem" when r.thingDef?.label != null => r.thingDef.label + " × " + Num(r.stackCount),
            "Heal" => Join([r.healPercentOfMax > 0 ? B("Heal",Percent(r.healPercentOfMax)) :
                B("Heal",Num(r.healAmount)), r.healTendWounds ? B("Tend") : null]),
            "Explosion" => Lines(B("Explosion", Num(r.explosionRadius),Num(r.explosionDamage)),
                Join([(r.explosionDamageType ?? DamageDefOf.Bomb)?.label,
                    r.explosionFireChance > 0 ? B("Ignition", Percent(r.explosionFireChance)) : null])),
            "Weather" when r.weatherDef != null => B("WeatherChange", r.weatherDef.LabelCap.ToString()),
            "NextStage" when r.nextStageHediffDef != null => B("NextEffect", r.nextStageHediffDef.LabelCap.ToString()),
            "GeneRandom" => B("Genes",Num(r.geneRandomCount)) +
                (r.geneExcludeAppearance ? B("NoAppearance") : ""),
            "TraitRandom" => Lines(B("Traits",Num(r.traitRandomCount)), PoolSummary(r)),
            "TraitReplace" when r.traitDef != null => B("Change",TraitName(r.traitDef)),
            "Inspiration" when r.inspirationDef?.label != null => B("InspireTry",Percent(r.inspirationChance),r.inspirationDef.label),
            "Incident" when Incident(r.incidentDef) is string incident => B("Incident",incident) +
                (r.incidentChance < 1 ? " · " + Percent(r.incidentChance) : ""),
            "Honor" => B("Honor",Num(r.honorPoints)),
            "Mood" or "MoodInRadius" when thought != null && !thought.Contains('{') =>
                Join([thought, mood?.stages is [var stage] && stage.baseMoodEffect != 0
                    ? B("MoodDelta",stage.baseMoodEffect.ToString("+0.##;-0.##;0",CultureInfo.InvariantCulture)) : null,
                    mood?.durationDays is > 0 and var days ? B("Days",Num(days)) : null]),
            "SkillBoost" => Join([r.targetSkills is { Count: > 0 } ? Join(r.targetSkills.Select(Label<SkillDef>)) : B("AllSkills"),
                r.skillIsExperience ? B("XP",amount) : B("Level",amount)]),
            "Divide" => Join([r.divideDestroyCorpse ? B("DestroyCorpse") : null,
                r.divideFaction.ToString() == "None" ? B("Factionless") : null,
                r.divideForceManhunter ? B("Manhunter") : null, Join((r.dividePawnKindOptions ?? []).Select(Label<PawnKindDef>), " / "), B("Divide", r.dividePawnCount.min == r.dividePawnCount.max ? Num(r.dividePawnCount.min) :
                Num(r.dividePawnCount.min) + "–" + Num(r.dividePawnCount.max))]),
            "CorpseRise" => r.corpseRiseMode.ToString() == "Resurrect" ?
                B("Rise",Time(r.corpseRiseDelayTicks)) :
                B(r.corpseRiseMode == CorpseRiseMode.Shambler ? "Shambler" : "Transform",Time(r.corpseRiseDelayTicks)),
            "AnomalyResearch" => B("Research",Num(r.anomalyResearchAmount)) +
                (r.knowledgeCategory == "Advanced" ? B("Advanced") : B("Basic")),
            "DevelopmentPoints" => B("Dev",Num(r.developmentPoints)),
            "FactionGoodwill" => B("Will",Num(r.factionGoodwillChange)),
            "PlantMatureAll" => B("Grow",Num(r.radius)),
            "AbilityCooldownRefresh" => B("Refresh"),
            "PsyfocusRestore" => B("Focus"),
            "WeaponUpgrade" => B("Upgrade", Num(r.weaponQualityLevels), (r.weaponMaxQuality ?? QualityCategory.Legendary).GetLabel()),
            "Custom" => r.customEffectId switch
            {
                "QING_ExtinguishExplosion" or "QING_SmokeExplosion" or "QING_EmpExplosion" =>
                    ("QING_RewardLabel_Custom_" + r.customEffectId[5..]).Translate(Num(r.radius > 0 ? r.radius : 3)).ToString(),
                "QING_GenerateRandomQuest" => B("Quest"),
                "QING_ConvertToRitualIdeo" => B("Convert"),
                "QING_GiveRandomInspiration" => B("Inspiration"),
                _ => null
            },
            _ => null
        };
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (type is "MoodInRadius" or "HediffInRadius")
            target = Join([Radius(r.targetRadius), r.affectAlliesOnly ? B("Allies") : null,
                r.affectEnemiesOnly ? B("Enemies") : null, B(r.affectIncludeSelf ? "Include" : "Other")]);
        if (type is "Explosion" or "Divide" or "Weather") target = null;
        var summary = Join([target, r.affectOrganicsOnly ? B("Organic") : null, value]);
        return type is "Hediff" or "HediffInRadius" && r.hediffDef != null
            ? Lines(summary, RewardDetails(r.hediffDef, r.hediffDuration <= 0 && r.hediffDurationPerDamage <= 0))
            : summary;
    }

    private static string? PoolSummary(TraitRewardConfig r)
    {
        if (r.traitRandomPoolKey.NullOrEmpty() ||
            DefDatabase<TraitPool.QING_PoolDef>.GetNamedSilentFail(r.traitRandomPoolKey) is not { } pool) return null;
        List<string?> excluded = [];
        foreach (var filter in pool.noneOf ?? [])
        {
            if (filter is TraitPool.TraitPoolFilter_DefName byName)
                foreach (var id in byName.defNames ?? [])
                    if (DefDatabase<TraitDef>.GetNamedSilentFail(id) is { } trait) excluded.Add(TraitName(trait));
            if (filter is TraitPool.TraitPoolFilter_Prefix byPrefix && byPrefix.prefixes?.Contains("QING_KB_") == true)
                excluded.Add(B("BlankTraits"));
        }
        return Lines(pool.label,excluded.Count > 0 ? B("Blocked",Join(excluded)) : null);
    }

    private static string? Incident(string id) => id switch
    {
        "VisitorGroup" => B("Visitors"),
        "RaidEnemy" => B("Raid"),
        "SolarFlare" => B("Flare"),
        "WandererJoin" => B("Join"),
        _ => Label<IncidentDef>(id)
    };

    private static string Radius(float radius) => B("Radius",Num(radius));
    private static string TraitName(TraitDef def) => def.degreeDatas?.FirstOrDefault()?.label?.StripTags() ?? def.label ?? "";
    private static string Rewards(List<TraitRewardConfig>? rewards) =>
        Join((rewards ?? []).Where(r => r != null).Select(Reward),"\n");
}
