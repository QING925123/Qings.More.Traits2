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
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 基础检查
            if (p == null || !p.Spawned || p.Map == null)
            {
                return ThoughtState.Inactive;
            }

            // 使用统一生命体条件检测器框架检测附近是否有野生动物
            var context = new ConditionCheckContext(p);
            var checker = new PawnNearbyLivingThingChecker
            {
                TargetKinds = LivingThingKind.Animal,
                CheckMode = NearbyLivingThingCheckMode.HasWildTarget,
                DetectionRadius = 10f
            };
            if (checker.Check(context))
            {
                return ThoughtState.ActiveAtStage(0);
            }

            return ThoughtState.Inactive;
        }
    }
}
