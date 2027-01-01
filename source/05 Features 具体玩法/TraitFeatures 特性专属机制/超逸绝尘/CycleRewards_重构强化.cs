#nullable enable
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits;

// 键写入存档，顺序可变。数值以实际偏移量保存，显示与结算共用同一份配置。
internal sealed record CycleReward(string Key, float Amount, int Limit, bool Percent = true)
{
    internal static readonly CycleReward[] Pool =
    [
        new("MeleeDamageFactor", .1875f, 4),
        new("QING_RangedWeaponDamageFactor", .15f, 4),
        new("MeleeHitChance", 2.25f, 3, false),
        new("MeleeDodgeChance", 2.25f, 3, false),
        new("ShootingAccuracyPawn", 2.25f, 3, false),
        new("AimingDelayFactor", -.1125f, 3),
        new("IncomingDamageFactor", -.075f, 3),
        new("InjuryHealingFactor", .375f, 4),
        new("PainShockThreshold", .1125f, 3),
        new("ImmunityGainSpeed", .1875f, 3),
        new("Hunger", -.15f, 3),
        new("RestFallRateFactor", -.15f, 3),
        new("MentalBreakThreshold", -.0375f, 3),
        new("Armor", .1125f, 4),
        new("WorkSpeedGlobal", .15f, 4),
        new("GlobalLearningFactor", .225f, 4),
        new("MoveSpeed", .3f, 4, false),
        new("Manipulation", .075f, 3),
        new("Consciousness", .075f, 3),
        new("QING_SkillForgetRateFactor", -.225f, 3),
        new("CarryingCapacity", 18.75f, 4, false)
    ];

    internal string Describe(int count = 1)
    {
        float value = Amount * count * (Percent ? 100 : 1);
        return ("QING_Cycle_" + Key).Translate().ToString() + " " +
            value.ToString("+0.##;-0.##;0") + (Percent ? "%" : "");
    }

    // 每封待选信占用三个候选各一次额度，结算后释放另外两项。允许乱序读信。
    internal static List<string> Roll(List<CycleRound> rounds, bool externalSkillDecay)
    {
        var available = Pool.Where(r => rounds.Count(x => x.Choice == null
            ? x.Options.Contains(r.Key) : x.Choice == r.Key) < r.Limit).ToList();
        // Vanilla Skills Expanded 接管遗忘逻辑，本模组对应的属性不再生效。
        if (externalSkillDecay) available.RemoveAll(r => r.Key == "QING_SkillForgetRateFactor");
        available.Shuffle();
        return available.Take(3).Select(r => r.Key).ToList();
    }

    internal static IEnumerable<(CycleReward reward, int count)> Totals(List<CycleRound> rounds)
    {
        foreach (var reward in Pool)
        {
            int count = rounds.Count(x => x.Choice == reward.Key);
            if (count > 0) yield return (reward, count);
        }
    }

    internal static HediffStage Build(List<CycleRound> rounds)
    {
        var stage = new HediffStage { statOffsets = [] };
        void Offset(string key, float value) =>
            stage.statOffsets.Add(new StatModifier { stat = DefDatabase<StatDef>.GetNamed(key), value = value });
        foreach (var (reward, count) in Totals(rounds))
        {
            float value = reward.Amount * count;
            switch (reward.Key)
            {
                case "Hunger": stage.hungerRateFactorOffset = value; break;
                case "Manipulation":
                case "Consciousness":
                    stage.capMods.Add(new PawnCapacityModifier {
                        capacity = DefDatabase<PawnCapacityDef>.GetNamed(reward.Key), offset = value });
                    break;
                case "Armor":
                    Offset("ArmorRating_Sharp", value);
                    Offset("ArmorRating_Blunt", value);
                    break;
                default: Offset(reward.Key, value); break;
            }
        }
        return stage;
    }
}

internal sealed class CycleRound : IExposable
{
    public string Module = "";
    public List<string> Options = [];
    public string? Choice;

    public void ExposeData()
    {
        Scribe_Values.Look(ref Module, "module", "");
        Scribe_Collections.Look(ref Options, "options", LookMode.Value);
        Scribe_Values.Look(ref Choice, "choice");
    }
}
