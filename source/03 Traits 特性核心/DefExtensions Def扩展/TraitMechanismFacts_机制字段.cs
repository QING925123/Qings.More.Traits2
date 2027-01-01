#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using RimWorld;
using Verse;

namespace QING_Traits;

/// <summary>只读 Def。数值槽按来源限定，缺少可选组件时保留作者提供的回退值。</summary>
internal static class TraitMechanismFacts
{
    private static readonly Regex Slot = new(@"\{([A-Za-z]+)\|([^{}]+)\}", RegexOptions.CultureInvariant);

    internal static void Compose(TraitDef def, TraitDegreeData data, TraitMechanismExtension? ext,
        ref string? intro, ref string? body)
    {
        var apps = def.GetModExtension<TraitHediffExtension>()?.hediffApplications;
        // 大部分面板只需常量文案或直接生成状态，跳过数值槽索引构建。
        if (intro?.Contains('|') == true || body?.Contains('|') == true)
            ResolveSlots(def, ref intro, ref body);
        if (ext?.replaceStatus == true) return;

        var rows = new List<string>();
        // StartingPawnUtility 对所有未受抑制的特性共同掷一次，数量受单组堆叠上限约束。
        if (data.possessions is { Count: > 0 })
        {
            var items = new List<string>();
            foreach (var item in data.possessions)
            {
                if (item?.key == null || item.key.stackLimit < 1) continue;
                int min = Math.Clamp(item.value.min, 1, item.key.stackLimit);
                int max = Math.Clamp(item.value.max, 1, item.key.stackLimit);
                items.Add($"{item.key.LabelCap} × {min}" + (max == min ? "" : $"–{max}"));
            }
            if (items.Count > 0)
                rows.Add("QING_Mech_Possessions".Translate(string.Join("QING_Mech_List".Translate().ToString(), items)).ToString());
        }
        if (data.randomDiseaseMtbDays > 0)
            rows.Add("QING_Mech_Disease".Translate(data.randomDiseaseMtbDays.ToString("0.##", CultureInfo.InvariantCulture)).ToString());
        if ((ext == null || ext.showBreaks) && data.theOnlyAllowedMentalBreaks is { Count: > 0 } breaks)
        {
            // 原版纵火等 MentalBreakDef 没有独立名称，取关联精神状态的本地化名称。
            var names = breaks.Select(b => string.IsNullOrWhiteSpace(b?.label) ? b?.mentalState?.label : b.label)
                .Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().ToList();
            if (names.Count > 0)
                rows.Add("QING_Mech_Breaks".Translate(string.Join("QING_Mech_List".Translate().ToString(), names)).ToString());
        }
        if (ext?.showStage == true && apps is { Count: 1 } && apps[0].hediffDef?.stages is { Count: 1 } stages)
        {
            var stage = stages[0];
            if (stage.capMods != null)
                foreach (var mod in stage.capMods)
                    rows.Add(mod.capacity.LabelCap.ToString() + "  " + mod.offset.ToString("+0.##%;-0.##%;0%", CultureInfo.InvariantCulture));
            if (stage.painFactor != 1f)
                rows.Add("QING_Mech_Pain".Translate(stage.painFactor.ToString("0.##%", CultureInfo.InvariantCulture)).ToString());
        }
        if (rows.Count > 0)
        {
            if (!string.IsNullOrEmpty(body)) rows.Add(body);
            body = string.Join("\n", rows);
        }
    }

    private static void ResolveSlots(TraitDef def, ref string? intro, ref string? body)
    {
        var apps = def.GetModExtension<TraitHediffExtension>()?.hediffApplications;
        var values = new Dictionary<string, string>();
        void Put(string key, double number) => values.TryAdd(key, number.ToString("0.###", CultureInfo.InvariantCulture));
        void Reward(TraitRewardConfig? reward)
        {
            if (reward == null) return;
            Put("inspiration", reward.inspirationChance * 100f);
            Put("moodDays", reward.moodDurationDays);
            Put("minSpawn", reward.dividePawnCount.min);
            Put("maxSpawn", reward.dividePawnCount.max);
            Put("stack", reward.stackCount);
            Put("skill", reward.skillBoostAmount);
            Put("research", reward.anomalyResearchAmount);
            Put("goodwill", reward.factionGoodwillChange);
            Put("growthRadius", reward.radius);
            Put("blast", reward.explosionDamage);
            Put("blastRadius", reward.explosionRadius);
            Put("radius", reward.targetRadius);
            Put("heal", reward.healAmount);
            Put("healPercent", reward.healPercentOfMax * 100f);
            Put("honor", reward.honorPoints);
            Put("chance", reward.incidentChance * 100f);
            Put("rise", reward.corpseRiseDelayTicks / 60d);
            Put("duration", reward.hediffDuration / 60d);
            Put("hours", reward.hediffDuration / 2500d);
        }

        var attack = def.GetModExtension<CompProperties_TraitAttackEffect>()?.hediffEffects?.FirstOrDefault();
        if (attack != null)
        {
            Put("hitChance", attack.chance * 100f);
            Put("steal", attack.lifeStealDamagePercent * 100f);
            Put("flat", attack.lifeStealFlatAmount);
            Put("ceiling", attack.lifeStealMaxPerHit);
            Put("hits", attack.hitCountThreshold);
            Put("push", attack.knockbackDistance);
            Put("stun", attack.knockbackStunTicks / 60d);
            Put("strike", attack.triggerDamage);
            Put("hitCooldown", attack.cooldownTicks / 60d);
        }
        var mood = def.GetModExtension<ModExtension_TraitMoodModifier>();
        if (mood != null)
        {
            if (mood.perThoughtEntries is { Count: > 0 } list && list.All(item => item.multiplier == list[0].multiplier))
                Put("selectedMood", list[0].multiplier);
            Put("mood", mood.multiplier);
            Put("memory", mood.durationMultiplier);
        }
        Reward(def.GetModExtension<TraitRitualEffectExtension>()?.ritualEffects?.FirstOrDefault()?.rewards?.FirstOrDefault());
        var sacrifice = def.GetModExtension<TraitSacrificeEffectExtension>()?.sacrificeEffects?.FirstOrDefault()?.rewards;
        Reward(sacrifice?.FirstOrDefault());
        if (sacrifice is { Count: > 1 }) Put("secondResearch", sacrifice[1].anomalyResearchAmount);
        Reward(def.GetModExtension<TraitTitleEffectExtension>()?.titleEffects?.FirstOrDefault()?.rewards?.FirstOrDefault());
        if (apps != null)
        foreach (var app in apps)
        {
            var source = app?.hediffDef;
            if (source?.comps == null) continue;
            foreach (var prop in source.comps)
            {
                switch (prop)
                {
                    case HediffCompProperties_QING_EventCounter counter:
                        Put("goal", counter.maxCount);
                        Reward(counter.rewards?.FirstOrDefault());
                        break;
                    case HediffCompProperties_DeathEffectManager death:
                        Reward(death.rewards?.FirstOrDefault());
                        break;
                    case HediffCompProperties_QING_PeriodicEffect periodic:
                        if (periodic.effectConfigs?.FirstOrDefault() is { } cycle)
                        {
                            Put("days", cycle.intervalTicks / 60000d);
                            Reward(cycle.rewards?.FirstOrDefault());
                        }
                        break;
                    case HediffCompProperties_DamageLimiter limit:
                        Put("cap", limit.maxDamagePerHit);
                        Put("floor", limit.minDamagePerHit);
                        Put("charges", limit.totalCharges);
                        Put("cooldown", limit.cooldownTicks / 60000d);
                        Put("recovery", limit.chargeRecoveryIntervalTicks / 2500d);
                        break;
                    case HediffCompProperties_DamageTrigger trigger:
                        Put("triggerCount", trigger.maxTriggerCount);
                        Put("threshold", trigger.minDamageThreshold);
                        Put("upper", trigger.maxDamageThreshold);
                        Put("seconds", trigger.cooldownTicks / 60d);
                        Reward(trigger.rewards?.FirstOrDefault());
                        break;
                    case CompProperties_QING_PsychicRegen psy:
                        Put("focus", psy.psyfocusGainPerInterval * 100f);
                        Put("focusBelow", psy.regenThreshold * 100f);
                        Put("focusSeconds", Math.Round(psy.regenIntervalTicks / 60d, 1));
                        break;
                    case QING_HediffCompProperties_DynamicTrigger dynamicEffect when dynamicEffect.checkerParameters != null:
                        foreach (var parameter in dynamicEffect.checkerParameters)
                            if (parameter.key is "minMood" or "startHour" or "endHour" or "detectionRadius"
                                && double.TryParse(parameter.value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
                                Put(parameter.key, number);
                        break;
                    case HediffCompProperties_AutoRepair repair:
                        Put("repair", repair.repairPerDay * 100f);
                        break;
                    case HediffCompProperties_QING_RangeCounter range when range.entries?.FirstOrDefault() is { } entry:
                        Put("range", entry.radius);
                        break;
                    case HediffCompProperties_Shield shield:
                        Put("energy", shield.energyMax);
                        Put("charge", shield.energyGainPerSecond);
                        Put("restart", shield.brokenCooldownSeconds);
                        break;
                }
            }
        }

        string? Resolve(string? text) => string.IsNullOrEmpty(text) ? text : Slot.Replace(text, m =>
            values.TryGetValue(m.Groups[1].Value, out var value) ? value : m.Groups[2].Value);
        intro = Resolve(intro);
        body = Resolve(body);
    }
}
