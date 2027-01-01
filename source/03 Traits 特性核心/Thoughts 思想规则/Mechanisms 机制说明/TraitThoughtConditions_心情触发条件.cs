#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using RimWorld;
using Verse;
using static QING_Traits.TraitThoughtFormatter;

namespace QING_Traits;

/// <summary>只解释已核对的类型和事件，不构造角色、不运行检测器、不改变记忆。</summary>
internal static class TraitThoughtConditions
{
    internal sealed record Entry(string Heading, string Hint, string Detail, string Origin, int Effects);
    internal static string T(string key, params string[] args) =>
        ("QING_Trigger_" + key).Translate(args.Select(x => (NamedArgument)x).ToArray()).ToString();

    // 按完整类型匹配。外部模组即使使用同名类，也不会套上原版的阶段阈值。
    private static readonly Dictionary<Type,string> workers = new()
    {
        [typeof(QING_Traits.ThoughtWorker_AnimalFear)] = "AnimalFear",
        [typeof(QING_Traits.ThoughtWorker_ApparelQualityMood)] = "ApparelQualityMood",
        [typeof(QING_Traits.ThoughtWorker_BJ_Proximity)] = "BJ_Proximity",
        [typeof(QING_Traits.ThoughtWorker_BookwormReading)] = "BookwormReading",
        [typeof(QING_Traits.ThoughtWorker_EntityFear)] = "EntityFear",
        [typeof(QING_Traits.ThoughtWorker_Environmentalist)] = "Environmentalist",
        [typeof(QING_Traits.ThoughtWorker_FallSensitive)] = "FallSensitive",
        [typeof(QING_Traits.ThoughtWorker_FollowingOtherMisfortune)] = "FollowingOtherMisfortune",
        [typeof(QING_Traits.ThoughtWorker_HighTemperatureSensitive)] = "HighTemperatureSensitive",
        [typeof(QING_Traits.ThoughtWorker_ListeningToHarp)] = "Music",
        [typeof(QING_Traits.ThoughtWorker_ListeningToHarpsichord)] = "Music",
        [typeof(QING_Traits.ThoughtWorker_ListeningToPiano)] = "Music",
        [typeof(QING_Traits.ThoughtWorker_LoneWolf)] = "LoneWolf",
        [typeof(QING_Traits.ThoughtWorker_LooksFirst)] = "LooksFirst",
        [typeof(QING_Traits.ThoughtWorker_LowTemperatureSensitive)] = "LowTemperatureSensitive",
        [typeof(QING_Traits.ThoughtWorker_MN_Company)] = "MN_Company",
        [typeof(QING_Traits.ThoughtWorker_MechanitorSensitive)] = "MechanitorSensitive",
        [typeof(QING_Traits.ThoughtWorker_MountainSensitive)] = "MountainSensitive",
        [typeof(QING_Traits.ThoughtWorker_NearbySeaSensitive)] = "NearbySeaSensitive",
        [typeof(QING_Traits.ThoughtWorker_QING_QX_NearMechanoids)] = "QING_QX_NearMechanoids",
        [typeof(QING_Traits.ThoughtWorker_RainLover)] = "RainLover",
        [typeof(QING_Traits.ThoughtWorker_SeaSensitive)] = "SeaSensitive",
        [typeof(QING_Traits.ThoughtWorker_SpaceEnvironment)] = "SpaceEnvironment",
        [typeof(QING_Traits.ThoughtWorker_SpringSensitive)] = "SpringSensitive",
        [typeof(QING_Traits.ThoughtWorker_SummerSensitive)] = "SummerSensitive",
        [typeof(QING_Traits.ThoughtWorker_TallTales)] = "TallTales",
        [typeof(QING_Traits.ThoughtWorker_WZZY_Silver)] = "WZZY_Silver",
        [typeof(QING_Traits.ThoughtWorker_WinterSensitive)] = "WinterSensitive",
        [typeof(QING_Traits.ThoughtWorker_ZJZ_Stuffy)] = "ZJZ_Stuffy",
        [typeof(RimWorld.ThoughtWorker_ApparelDamaged)] = "ApparelDamaged",
        [typeof(RimWorld.ThoughtWorker_Ascetic)] = "Ascetic",
        [typeof(RimWorld.ThoughtWorker_Aurora)] = "Aurora",
        [typeof(RimWorld.ThoughtWorker_BedroomJealous)] = "BedroomJealous",
        [typeof(RimWorld.ThoughtWorker_DeadlifeDust)] = "DeadlifeDust",
        [typeof(RimWorld.ThoughtWorker_DrugDesireSatisfied)] = "DrugDesireSatisfied",
        [typeof(RimWorld.ThoughtWorker_DrugDesireUnsatisfied)] = "DrugDesireUnsatisfied",
        [typeof(RimWorld.ThoughtWorker_Greedy)] = "Greedy",
        [typeof(RimWorld.ThoughtWorker_HasAddedBodyPart)] = "HasAddedBodyPart",
        [typeof(RimWorld.ThoughtWorker_Hediff)] = "Hediff",
        [typeof(RimWorld.ThoughtWorker_HumanLeatherApparel)] = "HumanLeatherApparel",
        [typeof(RimWorld.ThoughtWorker_InSunlight)] = "InSunlight",
        [typeof(RimWorld.ThoughtWorker_IsCarryingIncendiaryWeapon)] = "IsCarryingIncendiaryWeapon",
        [typeof(RimWorld.ThoughtWorker_IsCarryingRangedWeapon)] = "IsCarryingRangedWeapon",
        [typeof(RimWorld.ThoughtWorker_IsDayForNightOwl)] = "IsDayForNightOwl",
        [typeof(RimWorld.ThoughtWorker_IsIndoorsForUndergrounder)] = "IsIndoorsForUndergrounder",
        [typeof(RimWorld.ThoughtWorker_IsNightForNightOwl)] = "IsNightForNightOwl",
        [typeof(RimWorld.ThoughtWorker_IsOutdoorsForUndergrounder)] = "IsOutdoorsForUndergrounder",
        [typeof(RimWorld.ThoughtWorker_IsUndergroundForUndergrounder)] = "IsUndergroundForUndergrounder",
        [typeof(RimWorld.ThoughtWorker_LoveReading)] = "LoveReading",
        [typeof(RimWorld.ThoughtWorker_MasochistWearingBodyStrap)] = "MasochistWearingBodyStrap",
        [typeof(RimWorld.ThoughtWorker_MasochistWearingCollar)] = "MasochistWearingCollar",
        [typeof(RimWorld.ThoughtWorker_MentalState)] = "MentalState",
        [typeof(RimWorld.ThoughtWorker_NeedFood)] = "NeedFood",
        [typeof(RimWorld.ThoughtWorker_NudistNude)] = "NudistNude",
        [typeof(RimWorld.ThoughtWorker_Pain)] = "Pain",
        [typeof(RimWorld.ThoughtWorker_PrisonBarracksImpressiveness)] = "PrisonBarracksImpressiveness",
        [typeof(RimWorld.ThoughtWorker_PsychicEmanatorSoothe)] = "PsychicEmanatorSoothe",
        [typeof(RimWorld.ThoughtWorker_PyromaniacNearFlames)] = "PyromaniacNearFlames",
        [typeof(RimWorld.ThoughtWorker_Recluse)] = "Recluse",
        [typeof(RimWorld.ThoughtWorker_RotStink)] = "RotStink",
        [typeof(RimWorld.ThoughtWorker_SharedBed)] = "SharedBed",
        [typeof(RimWorld.ThoughtWorker_SkillBookPassion)] = "SkillBookPassion",
        [typeof(RimWorld.ThoughtWorker_ToxicFallout)] = "ToxicFallout",
        [typeof(RimWorld.ThoughtWorker_TravelAnticipation)] = "TravelAnticipation",
        [typeof(RimWorld.ThoughtWorker_VoidFascination)] = "VoidFascination",
    };

    // 事件只登记动因。数值、记忆长度与叠加上限一律读取补丁后的定义。
    private static readonly HashSet<string> events =
    [
        "HarvestedOrgan_Bloodlust",
        "WitnessedDeathBloodlust",
        "KilledHumanlikeBloodlust",
        "AteHumanlikeMeatDirectCannibal",
        "AteHumanlikeMeatAsIngredientCannibal",
        "PyroUsed",
        "QING_T_WarmColony",
        "QING_T_YLGQ_ThreatExcitement",
        "QING_Thought_RecentlyInjured",
        "QING_WZZY_TradeJoy",
        "QING_DS_TauntJoy",
        "QING_SSZY_AteGood",
        "QING_SSZY_AteBad",
        "QING_RSZY_AteBad",
        "QING_RSZY_AteGood",
        "QING_T_SDZ_Fed",
        "QING_T_SDZ_Craving",
        "QING_Thought_DKQH_HuiXiang",
        "QING_Thought_QuestSuccess",
        "QING_Thought_QuestFailure",
        "QING_StarFall",
        "QING_StarAwake",
        "QING_LTBS_KilledEntity",
        "QING_WEZY_Loss",
        "QING_WEZY_Reunion",
        "QING_WEZY_Heard",
        "QING_WEZY_Groomed",
        "QING_WEZY_AtGrave",
        "QING_WEZY_Tended",
        "QING_WEZY_Rescued",
        "QING_WEZY_Trained",
        "QING_WEZY_Accident",
        "QING_WEZY_Attack",
        "QING_WEZY_Killed",
        "QING_Tsundere_Pleased",
        "QING_Tsundere_Regret",
        "QING_Tsundere_Flustered",
        "QING_Tsundere_Quiet",
        "QING_Tsundere_Relief",
        "QING_WEZY_Kindred",
        "QING_WEZY_Fear",
        "QING_WEZY_Taste",
        "QING_WEZY_Expert",
        "QING_WEZY_Story",
        "QING_WEZY_NotCat",
        "QING_Tsundere_Misread",
        "QING_Tsundere_Understood",
        "QING_Tsundere_Kind",
        "QING_DS_Taunted",
        "QING_Th_Betrayed",
    ];

    // 没有 requiredTraits 的记忆需要从发放者反查。记仇的持有者是评价者，其余是被评价者。
    internal static string? Owner(string name) => name switch
    {
        "QING_WEZY_Kindred" or "QING_WEZY_Fear" or "QING_WEZY_Taste" or "QING_WEZY_Expert" or
        "QING_WEZY_Story" or "QING_WEZY_NotCat" => "QING_WEZY",
        "QING_Tsundere_Misread" or "QING_Tsundere_Understood" or "QING_Tsundere_Kind" => "QING_AJ",
        "QING_DS_Taunted" => "QING_DS",
        "QING_Th_Betrayed" => "QING_JC",
        _ => null
    };

    private static string Clean(string text) =>
        Regex.Replace(text, @"\{[^{}]*\}|\[[A-Z_]+\]", "…").Trim();

    private static string Room(int index)
    {
        var stages = RoomStatDefOf.Impressiveness?.scoreStages;
        if (stages == null || index < 0 || index >= stages.Count || stages[index] == null) return T("Unknown");
        var item = stages[index];
        string? next = index + 1 < stages.Count ? stages[index + 1]?.minScore.ToString("0.##") : null;
        string low = item.minScore.ToString("0.##");
        string range = next == null ? T("AtLeast",low) : index == 0 ? T("Below",next) : T("Interval",low,next);
        return item.label + " · " + range;
    }

    // 保留原始下标，空阶段和零值不允许导致后续阈值前移。
    private static string Stage(ThoughtDef t, int i, string key, string[] tiers)
    {
        if (key == "Greedy") return i == 0 ? T("NoRoom") : Room(i-1);
        if (key is "Ascetic" or "PrisonBarracksImpressiveness") return Room(i);
        if (key == "HasAddedBodyPart") return i+1 == t.stages.Count ? T("AtLeast",(i+1).ToString()) : (i+1).ToString();
        if (key == "HumanLeatherApparel" && t.stages.Count == 4 && i == 3) return T("AtLeast","4");
        if (key == "Hediff" && t.hediff?.stages is { } stages && i < stages.Count && stages[i] is { } s)
        {
            if (stages.Count == 2 && t.stages.Count == 2 &&
                t.hediff.defName is "QING_Hediff_Coward" or "QING_Hediff_MoonShadowVeil" or "QING_Hediff_CrownOfDawn" or "QING_Hediff_RainyShower" &&
                t.hediff.comps?.OfType<QING_HediffCompProperties_DynamicTrigger>().FirstOrDefault() is { multiStageMode:false } d &&
                d.conditionCheckerIds.NullOrEmpty() && TraitBehaviorResolver.Check(d.conditionCheckerId,d.checkerParameters) is string test)
                return T((i == 1) ^ d.invertCondition ? "Match" : "Miss",test);
            string min = s.minSeverity.ToString("0.####");
            string range = i+1 < stages.Count && i+1 < t.stages.Count && stages[i+1] != null ?
                T("Interval",min,stages[i+1].minSeverity.ToString("0.####")) : T("AtLeast",min);
            return (s.label.NullOrEmpty() ? "" : s.label + " · ") + range;
        }
        if (tiers.Length > i+1) return tiers[i+1];
        return T("Stage",(i+1).ToString());
    }

    private static string Memory(ThoughtDef t, bool opinion)
    {
        List<string> parts = [];
        if (t.durationDays > 0)
            parts.Add(t.durationDays < 1 ? T("Hour",(t.durationDays * 24).ToString("0.##")) :
                T("Day",t.durationDays.ToString("0.##")));
        // 嗜读者的 GainMemoryOnce 在旧记忆存在时直接返回，定义中的三层上限不会被用到。
        if (t.defName is "QING_T_SDZ_Fed" or "QING_T_SDZ_Craving") parts.Add(T("Once"));
        else if (t.stackLimit > 0 && TraitThoughtIndex.Sources(t).Count == 0 && !t.defName.StartsWith("QING_WEZY_",StringComparison.Ordinal) && !(opinion && t.stackLimit == t.stackLimitForSameOtherPawn)) parts.Add(T("Stack",t.stackLimit.ToString()));
        if (opinion && t.stackLimitForSameOtherPawn > 0) parts.Add(T("Same",t.stackLimitForSameOtherPawn.ToString()));
        if (t.defName == "QING_Th_Betrayed") parts.Add(T("Betrayed"));
        if (t.defName.StartsWith("QING_WEZY_",StringComparison.Ordinal) && events.Contains(t.defName))
            parts.Add(T("Refresh"));
        return string.Join(" · ",parts);
    }

    // 苦修的十档是独立 Def，按实际应用参数合并。条件被外部修改时退回单独的健康状态。
    internal static bool Scar(TraitDef trait, ThoughtDef t, out int rank, out string line)
    {
        rank = 0;
        line = "";
        if (trait.defName != "QING_KXZ" || t.workerClass != typeof(ThoughtWorker_Hediff) ||
            t.hediff == null || t.stages.Count != 1 || t.stages[0] is not { } stage ||
            stage.baseMoodEffect == 0 || t.effectMultiplyingStat != null) return false;
        var app = trait.GetModExtension<TraitHediffExtension>()?.hediffApplications?.FirstOrDefault(a=>a?.hediffDef == t.hediff);
        if (app?.conditionCheckers is not ["PawnBodyPart_HasOldInjury"]) return false;
        string? P(string k) => app.checkerParameters?.FirstOrDefault(x=>x?.key==k)?.value;
        if (P("permanentOnly") != "true" || P("countDistinctParts") != "false" ||
            !int.TryParse(P("minCount"),out rank) || P("maxCount") != null && P("maxCount") != P("minCount")) return false;
        line = T(P("maxCount") == null ? "ScarMore" : "ScarN",rank.ToString()) + " · " + stage.label + "  " + Value(stage.baseMoodEffect);
        return true;
    }

    internal static Entry? Describe(ThoughtDef t, bool opinion)
    {
        var effects = t.stages.Select((s,i) => (s,i,v:opinion ? s?.baseOpinionOffset ?? 0 : s?.baseMoodEffect ?? 0))
            .Where(x => x.s != null && x.v != 0).ToArray();
        if (effects.Length == 0) return null;
        var sources = TraitThoughtIndex.Sources(t);
        var key = t.workerClass == null ? null : workers.GetValueOrDefault(t.workerClass);
        string[] tiers = [];
        string reason, origin;
        if (sources.Count > 0)
        {
            reason = T("After",string.Join(L("Or"),sources.Select(Title)));
            origin = "Transition";
        }
        else if (events.Contains(t.defName))
        {
            reason = T(t.defName);
            origin = "Event";
        }
        else if (t.defName is "QING_T_QJBN_SleptInBarracks" or "QING_T_QJBN_SleptInBedroom")
        {
            reason = T("Unverified");
            origin = "Unverified";
        }
        else if (key == "Hediff" && t.hediff != null)
        {
            reason = T("Health",t.hediff.label ?? t.hediff.defName);
            origin = "Hediff";
        }
        else if (key == "MentalState" && t.mentalState != null)
        {
            reason = T("Mental",t.mentalState.label ?? t.mentalState.defName);
            origin = "Mental";
        }
        else if (key != null && key is not ("MentalState" or "Hediff"))
        {
            tiers = T(key).Split('|');
            reason = tiers[0];
            origin = "Worker";
        }
        else
        {
            reason = T("Unknown");
            origin = "Unknown";
        }

        // 阶段数据按启用模组的最终定义读取。未知的额外阶段保留编号，不外推阈值。
        string Label(ThoughtStage s) => Clean(s.label ?? s.labelSocial ?? t.label ?? L("Unnamed"));
        bool multi = effects.Length > 1;
        var first = effects[0];
        string heading = Label(first.s!) + "  " + Value(first.v);
        List<string> detail = [];
        if (multi)
        {
            var low = effects.Min(x=>x.v);
            var high = effects.Max(x=>x.v);
            string title = origin is "Unknown" or "Unverified" ? Title(t) : reason;
            heading = T("Counted",title,effects.Length.ToString()) + "  " +
                (low == high ? Value(low) : T("Range",Value(low),Value(high)));
            if (origin is not ("Unknown" or "Unverified")) reason = "";
            foreach (var (s,i,v) in effects)
            {
                string condition = Stage(t,i,key ?? "",tiers);
                detail.Add(Value(v) + "  " + condition + " · " + Label(s!));
                if (key == "Recluse" && i == 1) detail.Add(T("NeutralRecluse"));
                if (key == "WZZY_Silver" && i == 0 && t.stages.Count > 1 && t.stages[1]?.baseMoodEffect == 0)
                    detail.Add(T("NoEffect") + "  " + tiers[2]);
            }
        }
        else if (tiers.Length > 1 || key is "Greedy" or "Ascetic" or "PrisonBarracksImpressiveness" or "HasAddedBodyPart" ||
            key == "Hediff" && t.hediff?.stages?.Count > 1)
            reason += " · " + Stage(t,first.i,key!,tiers);
        if (origin == "Unknown" && !first.s!.description.NullOrEmpty())
            detail.Add(Clean(first.s.description));
        if (t.durationDays > 0)
        {
            string memory = Memory(t,opinion);
            if (multi || memory.Length > 40) detail.Add(memory);
            else reason += "\n" + memory;
        }
        if (t.effectMultiplyingStat != null) reason += "\n" + T("Factor",t.effectMultiplyingStat.label);
        return new(heading,reason.Trim(),string.Join("\n",detail),origin,effects.Length);
    }
}
