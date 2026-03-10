using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits
{
    public class ThoughtWorker_AnimalFear : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 检查是否拥有动物恐惧特性
            if (p.story == null)
            {
                return ThoughtState.Inactive;
            }

            TraitDef traitDef = DefDatabase<TraitDef>.GetNamed("QING_DWKJ", false);
            if (traitDef == null)
            {
                return ThoughtState.Inactive;
            }

            if (!p.story.traits.HasTrait(traitDef))
            {
                return ThoughtState.Inactive;
            }

            // 检查附近是否有野生动物
            if (!NearWildAnimal(p))
            {
                return ThoughtState.Inactive;
            }

            return ThoughtState.ActiveAtStage(0);
        }

        private bool NearWildAnimal(Pawn pawn)
        {
            if (!pawn.SpawnedOrAnyParentSpawned)
            {
                return false;
            }

            // 检查10格范围内的所有生物
            foreach (Pawn otherPawn in GenRadial.RadialDistinctThingsAround(pawn.PositionHeld, pawn.MapHeld, 10f, true).OfType<Pawn>().Distinct<Pawn>())
            {
                // 检查是否是野生动物
                if (otherPawn.RaceProps.Animal && (otherPawn.Faction == null || otherPawn.InAggroMentalState))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
