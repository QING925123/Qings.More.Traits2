using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 分身持续时间组件属性
    /// </summary>
    public class HediffCompProperties_CloneDuration : HediffCompProperties_Disappears
    {
        public HediffCompProperties_CloneDuration()
        {
            this.compClass = typeof(HediffComp_CloneDuration);
        }
    }
}