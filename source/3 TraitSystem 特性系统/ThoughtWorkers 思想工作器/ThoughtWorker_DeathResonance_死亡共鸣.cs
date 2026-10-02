
using Verse;
using RimWorld;

namespace QING_Traits
{
    public class ThoughtWorker_DeathResonance : ThoughtWorker
    {
        // 获取当前思维状态
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 检查pawn是否具有死亡共鸣特性
            if (!p.story.traits.HasTrait(TraitDef.Named("QING_SWGM")))
                return ThoughtState.Inactive;

            // 获取地图上所有人类尸体
            var corpses = p.Map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse);
            int humanCorpseCount = 0;

            foreach (Thing thing in corpses)
            {
                Corpse corpse = thing as Corpse;
                // 只计算人类尸体
                if (corpse?.InnerPawn?.RaceProps?.Humanlike ?? false)
                {
                    humanCorpseCount++;
                }
            }

            // 根据尸体数量返回对应阶段
            if (humanCorpseCount >= 15)
                return ThoughtState.ActiveAtStage(3);  // 15+尸体
            else if (humanCorpseCount >= 10)
                return ThoughtState.ActiveAtStage(2);  // 10-14尸体
            else if (humanCorpseCount >= 5)
                return ThoughtState.ActiveAtStage(1);  // 5-9尸体
            else if (humanCorpseCount >= 1)
                return ThoughtState.ActiveAtStage(0);  // 1-4尸体

            return ThoughtState.Inactive;  // 没有尸体
        }
    }
}
