using RimWorld;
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

            // 清理克隆体标记，避免内存泄漏
            if (this.Pawn != null)
            {
                CompAbilityEffect_SelfClone.ClonePawnIDs.Remove(this.Pawn.thingIDNumber);
            }

            // 销毁宿主Pawn
            if (this.Pawn != null && !this.Pawn.Destroyed && !this.Pawn.Dead)
            {
                this.Pawn.Destroy(DestroyMode.Vanish);
            }
        }
    }
}
