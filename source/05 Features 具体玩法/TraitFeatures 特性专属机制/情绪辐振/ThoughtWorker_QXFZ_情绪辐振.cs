using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits
{
    public class ThoughtWorker_QXFZ : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // ✅ 防御性修复：直接检查traits，避免缓存延迟导致的误判
            // Bug原因：QING_TraitCache.HasTrait() 使用120Tick缓存，
            // 当Pawn刚获得特性时缓存未更新，会导致错误地认为该Pawn没有特性
            bool hasQXFTrait = false;
            if (p?.story?.traits?.allTraits != null)
            {
                var traits = p.story.traits.allTraits;
                for (int i = 0; i < traits.Count; i++)
                {
                    if (traits[i] is { Suppressed: false } trait && trait.def?.defName == "QING_QXFZ")
                    {
                        hasQXFTrait = true;
                        break;
                    }
                }
            }

            // 规则①：情绪辐振者自身不受影响
            if (hasQXFTrait)
                return ThoughtState.Inactive;

            // 规则②：只对友方殖民者生效
            if (p.Faction != Faction.OfPlayer)
                return ThoughtState.Inactive;

            // 从缓存获取当前地图的情绪辐振阶段（取所有拥有者的最低心情）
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
