using RimWorld;
using Verse;

namespace QING_Traits
{
    // 组件属性类
    public class HediffCompProperties_TitanStrength : HediffCompProperties
    {
        /// <summary>与 stages 同序，按绝对穿透率加算。缺项不加成。</summary>
        public System.Collections.Generic.List<float> armorPenetrationOffsets = [];

        public HediffCompProperties_TitanStrength()
        {
            compClass = typeof(HediffComp_TitanStrength);
        }
    }
}