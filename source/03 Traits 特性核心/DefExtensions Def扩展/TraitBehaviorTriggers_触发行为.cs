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
    private void Trigger(HediffDef h,HediffCompProperties c)
    {
        switch (c)
        {
            case HediffCompProperties_QING_PeriodicEffect p when p.effectConfigs != null:
                Periodic(h,p);
                break;
            case HediffCompProperties_QING_EventCounter meter when meter.maxCount > 0:
                var key = "QING_Mech_" + meter.counterType;
                var name = key.CanTranslate() ? key.Translate().ToString() : h.label;
                Add(B("Goal",Num(meter.maxCount),name),
                    Lines(Rewards(meter.rewards),meter.removeOnTrigger ? B("Once") :
                    B("Loop")),h,c);
                break;
            case HediffCompProperties_DamageTrigger d:
                Add(B("Hit"),Lines(B("AfterDamage"),
                    Join([d.minDamageThreshold > 0 ? B("Min",Num(d.minDamageThreshold)) : null,
                          d.maxDamageThreshold > 0 ? B("Max",Num(d.maxDamageThreshold)) : null,
                          Cool(d.cooldownTicks)]),
                    d.allowedDamageTypes is { Count: > 0 } ? B("Allowed", Join(d.allowedDamageTypes.Select(x => x?.label))) : null,
                    d.blockedDamageTypes is { Count: > 0 } ? B("Blocked", Join(d.blockedDamageTypes.Select(x => x?.label))) : null,
                    d.maxTriggerCount > 0 ? B("Times",Num(d.maxTriggerCount)) : null,
                    d.minDamageThreshold <= 0 && d.maxDamageThreshold <= 0 ? B("AnyHit") : null),h,c,guide: "Hit");
                Add(B("HitEffect"),Rewards(d.rewards),h,guide: "Hit");

                break;
            case HediffCompProperties_DeathEffectManager death:
                if (death.rewards is not { Count: > 0 }) break;
                bool rise = death.rewards.Any(x => x?.rewardType == TraitRewardType.CorpseRise);
                Add(B(rise ? "DeathRise" : "Death"),Lines(B("DeathWhen"), Rewards(death.rewards),
                    death.deferCleanupUntilCorpseRise ? B("Deferred") : null,
                    death.removeSelfOnTrigger ? B("Remove", h.LabelCap.ToString()) : null,
                    death.removeSourceTraitOnTrigger ? B("Consume") : null,
                    !death.deferCleanupUntilCorpseRise && death.removeSourceTraitOnTrigger &&
                    death.rewards.Any(x => x is {rewardType: TraitRewardType.CorpseRise,
                        corpseRiseMode: CorpseRiseMode.Resurrect, corpseRiseDelayTicks: > 0}) ? B("RiseCost") : null), h, c, guide: "Death", danger: true);
                break;
        }
    }

    // 随机项按间隔共用计时器，先抽取再检查所选项的条件。权重只代表抽中率。
    private void Periodic(HediffDef h,HediffCompProperties_QING_PeriodicEffect p)
    {
        var configs = p.effectConfigs;
        for (int i=0; i<configs.Count; i++)
        {
            var entry = configs[i];
            if (entry == null || entry.intervalTicks <= 0) continue;
            var options = entry.useRandomSelection
                ? configs.Where(x => x != null && x.useRandomSelection && x.intervalTicks == entry.intervalTicks).ToList()
                : [entry];
            if (options[0] != entry) continue;
            var total = options.Sum(x => x.weight);
            List<string> lines = [];
            if (options.Count > 1) lines.Add(B("Choose"));
            foreach (var opt in options)
            {
                var result = Rewards(opt.rewards);
                if (result.Length == 0) continue;
                string? condition = opt.pawnCondition.ToString() switch
                {
                    "ColonistOnly" => B("Colonist"),
                    "PlayerFactionOnly" => B("Player"), _ => null
                };
                var weight = options.Count > 1 && options.All(x => x.weight > 0) ? Percent(opt.weight/total) : null;
                lines.Add(Lines(Join([condition,opt.warningLeadTicks > 0 ?
                    B("Warning",Time(opt.warningLeadTicks)) : null]),Join([weight,result])));
            }
            if (lines.Count == (options.Count > 1 ? 1 : 0)) continue;
            string period = entry.intervalTicks == 60000 ? B("Daily") :
                B("Cycle",Time(entry.intervalTicks));
            if (options.Count > 1)
                period += " · " + B("Options",Num(options.Count));
            Add(period,Join(lines,"\n"),h,p,i);
        }
    }

    private void Events(TraitDef def)
    {
        if (def.GetModExtension<TraitRitualEffectExtension>() is { enableRitualEffects:true, ritualEffects: {} rituals } re)
            foreach (var x in rituals)
                if (x != null) Add(B("Ritual"),Lines(
                    x.requireOrganizer || re.requireOrganizerOnly ? B("OrgOnly") : null,
                    x.minQuality >= 0 ? B("Quality",Percent(x.minQuality)) : null,
                    Rewards(x.rewards),Cool(x.GetEffectiveCooldown(re.globalCooldownTicks))));
        if (def.GetModExtension<TraitSacrificeEffectExtension>() is { enableSacrificeEffects:true, sacrificeEffects: {} sacrifices } se)
            foreach (var x in sacrifices)
                if (x != null) Add(B("Sacrifice"),Lines(Rewards(x.rewards),Cool(x.GetEffectiveCooldown(se.globalCooldownTicks))));
        if (def.GetModExtension<TraitTitleEffectExtension>() is { enableTitleEffects:true, titleEffects: {} titles } te)
            foreach (var x in titles)
                if (x != null) Add(x.triggerOn == TitleChangeType.Demotion ? B("Down") :
                    B("Up"),Lines(Rewards(x.rewards),Cool(x.GetEffectiveCooldown(te.globalCooldownTicks))));
        var attack = def.GetModExtension<CompProperties_TraitAttackEffect>()?.hediffEffects;
        if (attack == null) return;
        List<string> hits = [];
        foreach (var x in attack)
        {
            if (x == null) continue;
            string? result = x.hitCountThreshold > 0
                ? Join([B("SameTarget"), x.triggerLightningStrike ? B("Strike") : null,
                    Label<DamageDef>(x.triggerDamageDef) ?? DamageDefOf.Bomb.label,
                    x.triggerExplosionRadius > 0 ? Radius(x.triggerExplosionRadius) : B("Single")])
                : x.effectType.ToString() switch
            {
                "HediffEffect" => Label<HediffDef>(x.hediffDefName),
                "DropEquipment" => B("Drop"),
                "DropRandomEquipment" => B("RandomDrop"),
                "IgniteFire" => B("Ignite"),
                "Knockback" => Join([B("Push",Num(x.knockbackDistance)),
                    x.knockbackStunTicks > 0 ? B("Stun",Time(x.knockbackStunTicks)) : null]),
                "LifeSteal" => Join([B("Leech"), x.lifeStealMode.ToString() != "DamagePercent" ? Num(x.lifeStealFlatAmount) : null,
                    x.lifeStealMode.ToString() != "FlatAmount" ? B("Portion",Percent(x.lifeStealDamagePercent)) : null,
                    x.lifeStealMaxPerHit > 0 ? B("Cap",Num(x.lifeStealMaxPerHit)) : null,
                    x.lifeStealHemogenFlatAmount > 0 ? B("Hemogen",Num(x.lifeStealHemogenFlatAmount)) : null]),
                _ => null
            };
            if (result.NullOrEmpty()) continue;
            string? detail = x.hitCountThreshold <= 0 && x.effectType.ToString() == "HediffEffect" &&
                !x.hediffDefName.NullOrEmpty() && DefDatabase<HediffDef>.GetNamedSilentFail(x.hediffDefName) is { } status
                ? RewardDetails(status, true) : null;
            hits.Add(Lines(Join([x.meleeOnly ? B("Melee") : x.rangedOnly ? B("Ranged") : null,
                x.enemiesOnly ? B("Enemies") : null,
                x.targetRaceDefs is {Count:>0} ? Join(x.targetRaceDefs.Select(Label<ThingDef>)) : null,
                x.ideoFilter.ToString() == "Different" ? B("Different") : null,
                x.randomBodyPart ? B("Part") : null,
                result, x.initialSeverity > 0 && x.initialSeverity < 1 ? B("Severity",Num(x.initialSeverity)) : null,
                x.isDisease || x.checkImmunity ? B("CheckImmune") : null, x.chance < 1 ? Percent(x.chance) : null, Cool(x.cooldownTicks),
                x.hitCountThreshold > 0 ? B("Threshold",Num(x.hitCountThreshold),Num(x.triggerDamage)) : null]), detail));
        }
        if (hits.Count > 1)
        {
            var groups = attack.Where(x => x != null).Select(x => x.chanceGroup).Distinct().ToList();
            if (groups.Count == 1) hits.Add(groups[0].NullOrEmpty() ?
                B("Separate") : B("Shared"));
        }
        Add(B("Attack"),Join(hits,"\n"),guide: "Attack");
    }
}
