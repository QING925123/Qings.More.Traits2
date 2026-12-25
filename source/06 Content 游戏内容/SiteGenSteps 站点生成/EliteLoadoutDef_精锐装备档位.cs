using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 精锐装备档位
    ///
    /// 设计意图：把「守卫穿什么」从 C# 里的写死常量搬到 Def 里，由威胁点数自动升级。
    /// 多个档位按 minThreatPoints 排序，哨所生成时取「门槛不超过当前子分数」的最高一档。
    ///
    /// 与旧的 QING_EliteEquipmentUtility 写死海军甲的区别：
    ///   - 低分任务不再出现「浑身精锐甲的精锐守卫」（配置里可以把最低档设成普通装备）
    ///   - 高分任务可以单独升级到骑士甲，无需新增一个 GenStep 子类
    ///
    /// 注意：apparel / weapons 直接引用 ThingDef，写错 defName 会在加载期红字报错，
    ///       比旧的 GetNamedSilentFail（静默返回 null，装备永远不会穿上）更容易发现。
    /// </summary>
    public class QING_EliteLoadoutDef : Def
    {
        /// <summary>
        /// 生效门槛：站点部件的子分数（威胁点数）达到该值时启用本档。
        /// </summary>
        public float minThreatPoints = 0f;

        /// <summary>
        /// 武器候选列表，按顺序尝试，只装备第一件（仅当守卫当前没有主武器时）。
        /// </summary>
        public List<ThingDef> weapons = new List<ThingDef>();

        /// <summary>
        /// 护甲列表（含头盔），逐件尝试穿戴。
        /// </summary>
        public List<ThingDef> apparel = new List<ThingDef>();

        /// <summary>
        /// 射击技能下限，0 表示不强化。
        /// </summary>
        public int shootingLevel = 0;

        /// <summary>
        /// 近战技能下限，0 表示不强化。
        /// </summary>
        public int meleeLevel = 0;

        /// <summary>
        /// 是否强制替换同层的旧防具（true 时旧装备会掉在地上）。
        /// </summary>
        public bool replaceSameLayerApparel = true;
    }
}
