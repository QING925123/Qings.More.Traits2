using RimWorld;
using RimWorld.Planet;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 分身持续时间组件实现
    /// </summary>
    public class HediffComp_CloneDuration : HediffComp_Disappears
    {
        /// <summary>
        /// 当Hediff消失时调用
        /// </summary>
        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();

            Pawn pawn = this.Pawn;
            if (pawn == null) return;

            // 清理克隆体标记，避免内存泄漏
            CompAbilityEffect_SelfClone.ClonePawnIDs.Remove(pawn.thingIDNumber);

            // 销毁宿主Pawn
            if (pawn.Destroyed || pawn.Dead) return;

            // 1.7 远行队的 pawns 是 ThingOwner，而 ThingOwnerUtility.ShouldAutoRemoveDestroyedThings(Caravan)
            // 为 false：直接 Destroy 不会把它移出远行队成员表，抵达地图时会被
            // CaravanEnterMapUtility.Enter 重新 Spawn，变成永久分身。故先从远行队移出。
            Caravan caravan = pawn.GetCaravan();
            if (caravan != null)
            {
                CaravanInventoryUtility.MoveAllInventoryToSomeoneElse(pawn, caravan.PawnsListForReading);
                caravan.RemovePawn(pawn);
                if (caravan.PawnsListForReading.Count == 0)
                {
                    caravan.Destroy();
                }
            }

            // 远行队成员是世界 Pawn：销毁前先从世界 Pawn 表摘除，避免留下已销毁的条目
            if (pawn.IsWorldPawn())
            {
                Find.WorldPawns.RemovePawn(pawn);
            }

            pawn.Destroy(DestroyMode.Vanish);
        }
    }
}
