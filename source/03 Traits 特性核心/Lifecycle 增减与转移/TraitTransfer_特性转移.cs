using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits;

/// <summary>转移时只复制定义和等级。原版 GainTrait 没有成功返回值，必须核对新实例。</summary>
internal static class TraitTransfer
{
    internal static TraitDegreeData Degree(TraitDef def, int degree) =>
        def?.degreeDatas?.Find(d => d != null && d.degree == degree);

    internal static bool CanGain(Pawn pawn, TraitDef def, int degree)
    {
        var list = pawn?.story?.traits?.allTraits;
        if (list == null || TraitAvailability.IsInternal(def) || Degree(def, degree) == null) return false;
        foreach (var other in list)
            if (other?.def != null && (other.def == def || def.ConflictsWith(other.def)))
                return false;
        return true;
    }

    internal static Trait TryGain(Pawn pawn, TraitDef def, int degree)
    {
        if (!CanGain(pawn, def, degree)) return null;
        var candidate = new Trait(def, degree);
        pawn.story.traits.GainTrait(candidate);
        return pawn.story.traits.allTraits.Exists(t => ReferenceEquals(t, candidate)) ? candidate : null;
    }
}

/// <summary>
/// 一组技能变化。道具可封存理论值，临时来源只保存 Apply 返回的实际变化。
/// 直接读取基础等级，避免把基因、装备或健康状态提供的资质写入永久等级。
/// </summary>
internal sealed class TraitSkillChanges : IExposable
{
    internal Dictionary<SkillDef, int> levels = [];
    internal List<SkillDef> passions = [];
    private List<SkillDef> keys;
    private List<int> values;

    public TraitSkillChanges() { }

    public void ExposeData()
    {
        Scribe_Collections.Look(ref levels, "levels", LookMode.Def, LookMode.Value, ref keys, ref values);
        Scribe_Collections.Look(ref passions, "passions", LookMode.Def);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            levels ??= [];
            passions ??= [];
        }
    }

    internal static TraitSkillChanges From(TraitDef def, TraitDegreeData data, bool includeLevels = true)
    {
        var changes = new TraitSkillChanges();
        if (includeLevels && data?.skillGains != null)
            foreach (var gain in data.skillGains)
                if (gain.skill != null)
                    changes.levels[gain.skill] = changes.levels.GetValueOrDefault(gain.skill) + gain.amount;
        if (def?.forcedPassions != null)
            foreach (var skill in def.forcedPassions)
                if (skill != null) changes.passions.Add(skill);
        return changes;
    }

    internal TraitSkillChanges Apply(Pawn pawn)
    {
        var applied = new TraitSkillChanges();
        if (pawn?.skills == null) return applied;
        foreach (var (def, amount) in levels)
        {
            if (def == null || pawn.skills.GetSkill(def) is not { } skill) continue;
            int before = skill.levelInt;
            skill.Level = before + amount;
            if (skill.levelInt != before) applied.levels[def] = skill.levelInt - before;
        }
        foreach (var def in passions)
        {
            if (def == null || pawn.skills.GetSkill(def) is not { } skill || skill.passion >= Passion.Major)
                continue;
            skill.passion++;
            applied.passions.Add(def);
        }
        return applied;
    }

    internal void Undo(Pawn pawn, bool includeLevels = true)
    {
        if (pawn?.skills == null) return;
        if (includeLevels)
            foreach (var (def, amount) in levels)
                if (def != null && pawn.skills.GetSkill(def) is { } skill)
                    skill.Level = skill.levelInt - amount;
        foreach (var def in passions)
            if (def != null && pawn.skills.GetSkill(def) is { } skill && skill.passion > Passion.None)
                skill.passion--;
    }
}
