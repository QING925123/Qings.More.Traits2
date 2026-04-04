using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{
    public class ThoughtWorker_AnimalFear : ThoughtWorker
    {
        // 缓存检测器实例
        private static readonly PawnNearbyAnimalChecker animalChecker = new()
        {
            Mode = NearbyAnimalCheckMode.HasNearbyWildAnimal,
            DetectionRadius = 10f
        };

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

            // 使用条件检测器框架检测附近是否有野生动物
            var context = new ConditionCheckContext(p);
            if (animalChecker.Check(context))
            {
                return ThoughtState.ActiveAtStage(0);
            }

            return ThoughtState.Inactive;
        }
    }
}
