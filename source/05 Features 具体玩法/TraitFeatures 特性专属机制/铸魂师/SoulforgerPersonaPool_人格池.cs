#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits;

/// <summary>只持有 Def 级只读数据。角色、武器和存档引用由共鸣状态独立管理。</summary>
internal static class SoulforgerPersonaPool
{
    internal sealed record Entry(WeaponTraitDef Persona, HediffStage Stage);
    private static readonly List<Entry> Entries = Build();

    private static List<Entry> Build()
    {
        List<Entry> entries = [];
        foreach (var def in DefDatabase<WeaponTraitDef>.AllDefsListForReading)
        {
            if (def.weaponCategory != WeaponCategoryDefOf.BladeLink) continue;
            var stage = Adapt(def);
            if (stage != null) entries.Add(new(def, stage));
            else if (Prefs.DevMode)
                Log.Message($"[QING] 铸魂师跳过 {def.defName}（需要绑定、专属逻辑或无法安全复用）");
        }
        if (Prefs.DevMode) Log.Message($"[QING] 铸魂师可用人格 {entries.Count} 个");
        return entries;
    }

    // 仅接受可以完整表达的效果。武器本身的市价和命名信息不属于临时人格。
    private static HediffStage? Adapt(WeaponTraitDef d)
    {
        if (d.neverBond || d.defName is "NeedKill" or "Jealous" or "NeverBond" ||
            !d.canGenerateAlone || !float.IsFinite(d.commonality) || d.commonality <= 0 ||
            d.GetType() != typeof(WeaponTraitDef) || !d.modExtensions.NullOrEmpty() ||
            d.workerClass != typeof(WeaponTraitWorker) && d.workerClass != typeof(WeaponTraitWorker_PsyfocusOnKill) ||
            d.abilityProps != null || d.damageDefOverride != null || !d.extraDamages.NullOrEmpty() ||
            !d.statOffsets.NullOrEmpty() || !d.statFactors.NullOrEmpty() || d.ignoresAccuracyMaluses ||
            d.forcedColor != null || d.additionalStoppingPower != 0 ||
            d.burstShotSpeedMultiplier != 1 || d.burstShotCountMultiplier != 1) return null;

        if (d.killThought != null && (d.killThought.thoughtClass != typeof(Thought_WeaponTrait) ||
            d.killThought.stages is not [ { } ])) return null;
        if (d.bondedThought is { } thought &&
            (thought.thoughtClass != typeof(Thought_Situational) ||
             thought.workerClass != typeof(ThoughtWorker_WeaponTraitBonded) ||
             thought.stages is not [ { baseMoodEffect: not 0 } ])) return null;

        // 单阶段、无组件的纯数值状态可借用其只读阶段。不要给原版同名状态做增删。
        int count = (d.equippedHediffs?.Count ?? 0) + (d.bondedHediffs?.Count ?? 0);
        if (count != 0)
        {
            if (count != 1 || !d.equippedStatOffsets.NullOrEmpty()) return null;
            var h = d.equippedHediffs is { Count: 1 } ? d.equippedHediffs[0] : d.bondedHediffs?[0];
            if (h == null || h.hediffClass != typeof(Hediff) || !h.comps.NullOrEmpty() ||
                !h.modExtensions.NullOrEmpty() || h.stages is not [ { } stage ] ||
                stage.GetType() != typeof(HediffStage)) return null;
            return Passive(stage) ? stage : null;
        }
        if (d.equippedStatOffsets.NullOrEmpty() && d.killThought == null && d.bondedThought == null &&
            d.workerClass != typeof(WeaponTraitWorker_PsyfocusOnKill)) return null;
        return new HediffStage { statOffsets = d.equippedStatOffsets };
    }

    // 仅在建池时比较原版默认值，拒绝带定时事件、致死、额外需求等副作用的阶段。
    private static bool Passive(HediffStage stage)
    {
        var empty = new HediffStage();
        bool effect = false;
        foreach (var field in typeof(HediffStage).GetFields(System.Reflection.BindingFlags.Instance |
                                                            System.Reflection.BindingFlags.Public))
        {
            var value = field.GetValue(stage);
            if (Equals(value, field.GetValue(empty)) || value is System.Collections.ICollection { Count: 0 }) continue;
            if (field.Name is not (nameof(HediffStage.statOffsets) or nameof(HediffStage.statFactors)
                or nameof(HediffStage.painFactor) or nameof(HediffStage.capMods)
                or nameof(HediffStage.hungerRateFactorOffset))) return false;
            effect = true;
        }
        return effect;
    }

    internal static Entry? Choose(Pawn pawn, ThingWithComps weapon)
    {
        var existing = weapon.TryGetComp<CompBladelinkWeapon>()?.TraitsListForReading;
        Entry? best = null;
        double lowest = double.PositiveInfinity;
        foreach (var candidate in Entries)
        {
            var d = candidate.Persona;
            if (Conflicts(d, existing)) continue;
            double score = Score(pawn.thingIDNumber, weapon.thingIDNumber, d.defName, d.commonality);
            if (score < lowest || score == lowest && string.CompareOrdinal(d.defName, best?.Persona.defName) < 0)
                (best, lowest) = (candidate, score);
        }
        return best;
    }

    private static bool Conflicts(WeaponTraitDef d, List<WeaponTraitDef>? existing)
    {
        if (existing == null) return false;
        foreach (var other in existing)
            if (other != null && d.Overlaps(other)) return true;
        return false;
    }

    // 每个候选拥有独立的指数分数，取最小值等价于按权重抽样。
    // 固定种子和字符顺序，不消耗 Rand，不依赖字符串哈希或 Def 加载顺序。
    internal static double Score(int pawnId, int weaponId, string name, float weight)
    {
        unchecked
        {
            ulong h = 0x51494e475a485301UL ^ ((ulong)(uint)pawnId << 32 | (uint)weaponId);
            foreach (char c in name) h = (h ^ c) * 1099511628211UL;
            h = (h ^ (h >> 30)) * 0xbf58476d1ce4e5b9UL;
            h = (h ^ (h >> 27)) * 0x94d049bb133111ebUL;
            h ^= h >> 31;
            return -Math.Log(((h >> 12) + 0.5) / 4503599627370496.0) / weight;
        }
    }
}
