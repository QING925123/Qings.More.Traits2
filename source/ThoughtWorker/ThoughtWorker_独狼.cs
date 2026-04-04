using RimWorld;
using Verse;
using System.Collections.Generic;
using System.Linq;

namespace QING_Traits
{
    // 独狼特性的情境心情逻辑（强化版）
    public class ThoughtWorker_LoneWolf : ThoughtWorker
    {
        private const float IsolationRadius = 15f; // 15格检测半径

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 1. 检查特性
            if (!p.story.traits.HasTrait(TraitDef.Named("QING_DL")))
                return ThoughtState.Inactive;

            // 2. 检查是否独处
            if (p.Map == null) return ThoughtState.Inactive;

            var otherColonists = p.Map.mapPawns.FreeColonistsSpawned
                .Where(col => col != p && col.Position.DistanceTo(p.Position) <= IsolationRadius)
                .ToList();

            bool isAlone = otherColonists.Count == 0;

            return ThoughtState.ActiveAtStage(isAlone ? 0 : 1);
        }
    }
}
