#nullable enable
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits;

internal sealed partial class TraitBehaviorResolver
{
    // 与能力扩展使用同一份能力定义。展示基础时长，不取角色当前冷却或执行能力。
    internal static string SkillText(AbilityDef ability)
    {
        if (ability is not QING_AbilityDef q || q.defName is not
            ("QING_Ability_BattleSpiritActivation" or "QING_Ability_ConcentrateCalm") ||
            q.GetModExtension<QING_AbilityExtension_Hediff>() is not {applyToCaster:true, hediff: { } h} ||
            q.durationTimeTicks <= 0 || q.cooldownTicksRange.min != q.cooldownTicksRange.max)
            return ability.description;
        var limit = h.comps?.OfType<HediffCompProperties_DamageLimiter>().FirstOrDefault();
        var mental = q.GetModExtension<QING_AbilityExtension_MentalBreak>();
        return Lines(StageEffects(h),
            q.defName == "QING_Ability_ConcentrateCalm" ? B("StunRule") : null,
            limit?.minDamagePerHit > 0 ? Join([B("Floor",Num(limit.minDamagePerHit)),
                limit.separateChargesForMinLimit && limit.totalChargesForMin < 0 ? B("Unlimited") : null]) : null,
            mental is {applyToCaster:true, mentalStateDef:{ } state} ? B("SelfMental",state.LabelCap.ToString()) : null,
            Join([B("Duration",Time(q.durationTimeTicks)), Cool(q.cooldownTicksRange.min)]));
    }

    private static string StageTable(HediffDef h, System.Func<HediffStage,int,string> threshold) =>
        Join((h.stages ?? []).Select((stage,i) => stage == null ? null :
            Lines(Join([threshold(stage,i),stage.label]),StageLine(stage))), "\n");

    private static string DynamicStages(HediffDef source, QING_HediffCompProperties_DynamicTrigger d)
    {
        if (source.stages is not { Count: > 0 } stages ||
            stages.Count != (d.multiStageMode ? d.stageCount : 2))
            return d.multiStageMode ? B("Stages", Num(d.stageCount)) : "";
        List<string> lines = [];
        for (int i = 0; i < stages.Count; i++)
        {
            if (stages[i] is not { } stage) continue;
            string title = d.multiStageMode ? B("StageNumber", Num(i + 1)) :
                B(i == 0 ? "DefaultStage" : "TriggeredStage");
            lines.Add(Lines(Join([title, stage.label]), StageLine(stage)));
        }
        return Lines(Join(lines, "\n"), d.effectDurationTicks > 0 ? B("Window", Time(d.effectDurationTicks)) : null);
    }

    private static string Healing(HediffCompProperties_QING_SimpleHealing h) =>
        Lines(h.healWounds ? B(h.healWoundsSequential ? "OneWound" : "AllWounds",
                Time(h.healWoundsInterval), Num(h.healWoundsAmount)) : null,
            h.healWounds && h.tendWounds ? B("TendAt", Percent(h.tendQuality)) : null,
            h.tendOnDamage ? B("TendHit", Percent(h.tendOnDamageQuality)) : null,
            h.regrowParts ? B("Regrow",Time(h.regrowPartsInterval)) : null);

    private static string Regen(HediffCompProperties_HealthRegen p) =>
        Join((p.regenValues ?? []).Where(x => x is { enabled: true } &&
            x.valueType is "Food" or "Rest" or "Comfort" or "Mood" or "Joy" or "Beauty")
            .Select(x => Label<NeedDef>(x.valueType) is string name
                ? name + " · " + B("Rate", Time(p.checkInterval), Num(x.regenAmount * p.regenRate * p.checkInterval / 60f))
                : null), "\n");

    // 奖励只展开一层。避免效果互相授予时递归，也不把奖励状态当成角色当前持有的状态。
    private static string RewardDetails(HediffDef h, bool defaultDuration)
    {
        if (!string.Equals(h.modContentPack?.PackageIdPlayerFacing, "Qing.More.Traits2", System.StringComparison.OrdinalIgnoreCase) &&
            !h.defName.StartsWith("QING_", System.StringComparison.Ordinal)) return "";
        var details = new TraitBehaviorResolver();
        List<string?> lines = [StageEffects(h)];
        foreach (var c in h.comps ?? [])
        {
            if (c is HediffCompProperties_Disappears gone && defaultDuration &&
                gone.disappearsAfterTicks.min > 0 && gone.disappearsAfterTicks.min == gone.disappearsAfterTicks.max)
                lines.Add(B("Duration", Time(gone.disappearsAfterTicks.min)));
            if (c is HediffCompProperties_QING_SimpleHealing or HediffCompProperties_HealthRegen
                or HediffCompProperties_AutoRepair or CompProperties_QING_PsychicRegen)
                details.Special(h, c);
            if (c is HediffCompProperties_Shield sh)
                lines.Add(ShieldStats(sh));
        }
        lines.AddRange(details.items.Select(x => Lines(x.Name, x.Text)));
        return Join(lines, "\n");
    }

    private static string ShieldStats(HediffCompProperties_Shield sh) =>
        Lines(B("ShieldStats",Num(sh.energyMax),Num(sh.energyGainPerSecond)),
            B("Absorption",Num(sh.damageAbsorbFactor)), B("Overflow"),
            B("ShieldWait",Time(sh.TicksToBeginRecharge),Time(sh.BrokenCooldownTicks)));

    private void LevelEffects(HediffDef h)
    {
        Add(h.LabelCap.ToString(),Lines(B("CountCap",Num(h.maxSeverity)),
            StageTable(h,(stage, _) => B("CountFrom",Num(stage.minSeverity)))));
        foreach (var c in h.comps ?? [])
        {
            if (c is HediffCompProperties_QING_LevelTimer t && t.ticksPerLevel.min > 0 &&
                t.ticksPerLevel.min == t.ticksPerLevel.max && t.decayDelayTicks.max == 0)
                Add(B("Decay"),Join([B("LoseOne",Time(t.ticksPerLevel.min)),t.resetTimerOnLevelUp ? B("ResetGain") : null]));
            if (c is HediffCompProperties_QING_LevelTrigger effects)
                foreach (var trigger in effects.triggers ?? [])
                    if (trigger != null)
                        Add(B("Reach",h.LabelCap.ToString(),Num(trigger.level)),
                            Lines(Rewards(trigger.rewards),trigger.triggerOnce ? B("OncePerStatus") : null));
        }
    }

    private static string LimitEffects(HediffCompProperties_DamageLimiter l, HediffDef h) =>
        Lines(l.reflectDamageSeverityPerDamage > 0 && Label<HediffDef>(l.reflectDamageHediffToAttacker) is string reflected
                ? B("Reflect",reflected,Num(l.reflectDamageSeverityPerDamage)) : null,
            l.giveHediffToSelfSeverityPerTrigger > 0 && Label<HediffDef>(l.giveHediffToSelfOnTrigger) is string gain
                ? B("OnLimit",gain,Num(l.giveHediffToSelfSeverityPerTrigger)) : null,
            l.removeParentHediffOnExpire ? B("RemoveOnEnd", h.LabelCap.ToString()) : null,
            Rewards(l.expireRewards) is { Length: > 0 } end ? B("OnEnd", end) : null);
}
