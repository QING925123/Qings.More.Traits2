using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 伤害触发器配置属性（已统一至通用奖励系统）
    /// 保留：伤害阈值/黑白名单/触发次数/冷却 等条件字段
    /// 效果统一使用 rewards (List(TraitRewardConfig))
    /// </summary>
    public class HediffCompProperties_DamageTrigger : HediffCompProperties
    {
        // ====== 触发条件 ======
        /// <summary>最小伤害阈值，0=不限制（受击即触发）[0]</summary>
        public float minDamageThreshold = 0f;
        /// <summary>最大伤害阈值，0=无限制 [0]</summary>
        public float maxDamageThreshold = 0f;
        public List<DamageDef> allowedDamageTypes;
        public List<DamageDef> blockedDamageTypes;
        public int maxTriggerCount = 0;
        public int cooldownTicks = 0;

        // ====== 触发效果（统一通用奖励） ======
        /// <summary>命中条件后执行的奖励列表，支持所有 TraitRewardType</summary>
        public List<TraitRewardConfig> rewards = [];

        public HediffCompProperties_DamageTrigger()
        {
            compClass = typeof(HediffComp_DamageTrigger);
        }
    }
}
