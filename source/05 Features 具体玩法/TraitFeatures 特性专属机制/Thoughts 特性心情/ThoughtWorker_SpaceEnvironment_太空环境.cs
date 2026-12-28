using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 根据小人所在地图的太空环境触发心情，适用特性由 requiredTraits 指定。
    /// </summary>
    public class ThoughtWorker_SpaceEnvironment : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            return p?.Spawned == true && GameComponent_HediffExtension.GetMapSpaceStatus(p.Map)
                ? ThoughtState.ActiveAtStage(0)
                : ThoughtState.Inactive;
        }
    }
}
