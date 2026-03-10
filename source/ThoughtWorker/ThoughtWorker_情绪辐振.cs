using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits
{
    public class ThoughtWorker_QXFZ : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 1. 情绪辐振者自身不受影响
            if (p.story?.traits?.HasTrait(TraitDef.Named("QING_QXFZ")) == true)
                return ThoughtState.Inactive;

            // 2. 从缓存获取状态
            var manager = Qing_TraitManager.Manager;
            if (manager == null) return ThoughtState.Inactive;

            int stage = manager.GetQXFZStage(p.Map);
            return stage >= 0 ? ThoughtState.ActiveAtStage(stage) : ThoughtState.Inactive;
        }

        public override string PostProcessDescription(Pawn pawn, string description)
        {
            var manager = Qing_TraitManager.Manager;
            if (manager == null || pawn.Map == null) return description;

            string radiatingPawnName = manager.GetQXFZNamer(pawn.Map);
            return description.Formatted(radiatingPawnName, pawn.LabelShort);
        }
    }
}
