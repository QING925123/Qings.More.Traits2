#nullable enable
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits;

/// <summary>独立记录称号实际提供的能力。刷新时只处理差集，保留存档中的能力实例和冷却。</summary>
internal static class AdventurerAbilityUtility
{
    internal static bool Provides(Pawn pawn, AbilityDef skill) =>
        AdventurerUtility.Owns(pawn) && AdventurerUtility.Active(pawn) &&
        AdventurerUtility.Component(pawn)?.Current?.unlocked.Contains(skill) == true;

    internal static void Sync(Pawn pawn, List<AbilityDef> managed, AdventurerStage? stage)
    {
        if (pawn.abilities == null) return;
        for (int i = managed.Count - 1; i >= 0; i--)
        {
            var skill = managed[i];
            if (skill != null && stage?.unlocked.Contains(skill) == true) continue;
            managed.RemoveAt(i);
            if (skill != null && !TraitAbilityUtility.IsProvidedByActiveTraits(pawn, skill) &&
                !TraitAbilityUtility.IsProvidedByActiveGenes(pawn, skill) &&
                pawn.abilities.GetAbility(skill) != null) pawn.abilities.RemoveAbility(skill);
        }
        if (stage == null || pawn.Dead || pawn.Destroyed) return;
        foreach (var skill in stage.unlocked)
        {
            if (pawn.abilities.GetAbility(skill) == null)
            {
                pawn.abilities.GainAbility(skill);
                if (!managed.Contains(skill)) managed.Add(skill);
            }
            else if (!managed.Contains(skill) && (TraitAbilityUtility.IsProvidedByActiveTraits(pawn, skill) ||
                TraitAbilityUtility.IsProvidedByActiveGenes(pawn, skill)))
                managed.Add(skill);
        }
    }
}
