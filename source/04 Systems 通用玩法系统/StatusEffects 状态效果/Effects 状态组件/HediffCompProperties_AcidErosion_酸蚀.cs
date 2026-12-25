using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 酸蚀状态的属性配置类
    /// 定义酸蚀状态的各种参数和数值
    /// </summary>
    public class HediffCompProperties_AcidErosion : HediffCompProperties
    {
        /// <summary>
        /// 构造函数，指定对应的组件类
        /// </summary>
        public HediffCompProperties_AcidErosion()
        {
            this.compClass = typeof(HediffComp_AcidErosion);
        }

        /// <summary>
        /// 每秒增加的严重程度值
        /// 默认0.018，约55秒达到最大严重程度
        /// </summary>
        public float severityPerSecond = 0.018f;

        /// <summary>
        /// 每次攻击时增加的原始烧伤严重程度
        /// 默认0.006，用于叠加原版烧伤效果
        /// </summary>
        public float vanillaSeverityPerAttack = 0.006f;

        /// <summary>
        /// 基于严重程度的伤害倍率
        /// 默认2.2，严重程度越高，伤害增加越快
        /// </summary>
        public float damageMultiplierPerSeverity = 2.2f;

        /// <summary>
        /// 基础伤害值
        /// 默认1.8，每秒造成的初始伤害
        /// </summary>
        public float baseDamage = 1.8f;

        /// <summary>
        /// 酸蚀自然消退的每秒严重程度降低值
        /// 默认0.01，约100秒完全消退
        /// 设置为0表示不会自然消退
        /// </summary>
        public float severityDecayPerSecond = 0.01f;

        /// <summary>
        /// 开始自然消退前的延迟时间（ticks）
        /// 默认300（5秒）
        /// 设置为0表示立即开始消退
        /// </summary>
        public int decayStartDelayTicks = 300;

        /// <summary>
        /// 是否破坏装备
        /// 默认true，酸蚀会破坏目标穿戴的装备
        /// </summary>
        public bool destroyApparel = true;

        /// <summary>
        /// 装备破坏的基础速度
        /// 默认0.02，表示每秒破坏装备最大生命值的2%
        /// </summary>
        public float apparelDegradeBaseRate = 0.02f;

        /// <summary>
        /// 基于严重程度的装备破坏倍率
        /// 默认2.0，严重程度越高，装备破坏速度越快
        /// </summary>
        public float apparelDegradeSeverityMultiplier = 2.0f;

        /// <summary>
        /// 组织损伤的最低严重程度阈值
        /// 默认0.3，当酸蚀严重程度低于此值时不会造成组织损伤
        /// </summary>
        public float tissueDamageMinSeverity = 0.3f;

        /// <summary>
        /// 组织损伤的基础概率系数
        /// 默认0.5，影响组织损伤的发生概率
        /// </summary>
        public float tissueDamageBaseChance = 0.5f;

        /// <summary>
        /// 肢体失去的概率
        /// 默认0.5，当组织严重受损时，肢体失去的概率
        /// </summary>
        public float bodyPartLossChance = 0.5f;

        /// <summary>
        /// 组织损伤检查的间隔时间（ticks）
        /// 默认1800（30秒），每30秒检查一次组织损伤
        /// </summary>
        public int tissueDamageCheckInterval = 1800;
    }
}
