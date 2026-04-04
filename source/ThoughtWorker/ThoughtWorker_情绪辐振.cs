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

            // 2. 只对友方殖民者生效
            if (p.Faction != Faction.OfPlayer)
                return ThoughtState.Inactive;

            // 3. 从缓存获取状态
            int stage = Qing_TraitManager.GetQXFZStage(p.Map);
            return stage >= 0 ? ThoughtState.ActiveAtStage(stage) : ThoughtState.Inactive;
        }

        public override string PostProcessDescription(Pawn pawn, string description)
        {
            // 安全检查：确保游戏已经完全初始化
            if (pawn.Map == null || Current.ProgramState != ProgramState.Playing)
                return description;

            string radiatingPawnName = Qing_TraitManager.GetQXFZNamer(pawn.Map);
            return description.Formatted(radiatingPawnName, pawn.LabelShort);
        }
    }
}
