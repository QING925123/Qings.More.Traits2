using System;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 反射子弹组件属性：定义反射子弹的各项可配置参数
    /// 
    /// 使用方式：
    /// 作为HediffWithComps的comp挂载，当Pawn身上存在带此comp的hediff时，
    /// 射向该Pawn的常规射弹有几率被反弹回攻击者。
    /// </summary>
    public class HediffCompProperties_ProjectileReflection : HediffCompProperties
    {
        // ========== 可配置参数 ==========

        /// <summary>反射几率（0.0 ~ 1.0），默认0.5表示50%几率反弹</summary>
        public float reflectionChance = 0.5f;

        /// <summary>反弹散射因子：反弹方向随机偏移的程度，值越大散射越严重，默认0.25</summary>
        public float reflectionScatterFactor = 0.25f;

        /// <summary>反弹伤害倍率：反弹后的弹丸伤害乘以该系数，默认1.0表示原伤害</summary>
        public float reflectionDamageMultiplier = 1.0f;

        /// <summary>找不到有效攻击者时的反弹距离（格），默认60</summary>
        public float reflectionFallbackDistance = 60f;

        /// <summary>找不到攻击者时的反弹散布半径（格），默认0.5</summary>
        public float reflectionFallbackMissRadius = 0.5f;

        // ========== 构造函数 ==========

        /// <summary>
        /// 构造函数：设置compClass为HediffComp_ProjectileReflection
        /// </summary>
        public HediffCompProperties_ProjectileReflection()
        {
            this.compClass = typeof(HediffComp_ProjectileReflection);
        }
    }
}
