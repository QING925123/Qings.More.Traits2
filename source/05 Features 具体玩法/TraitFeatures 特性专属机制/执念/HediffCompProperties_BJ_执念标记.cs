using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 病娇执念标记组件属性
    /// 用于配置执念健康状态的标记功能
    /// </summary>
    public class HediffCompProperties_BJ_执念标记 : HediffCompProperties
    {
        /// <summary>
        /// 构造函数：绑定组件类
        /// </summary>
        public HediffCompProperties_BJ_执念标记()
        {
            this.compClass = typeof(HediffComp_BJ_执念标记);
        }
    }
}
