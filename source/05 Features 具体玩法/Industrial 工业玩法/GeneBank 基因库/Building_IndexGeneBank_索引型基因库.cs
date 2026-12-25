using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 基因库（索引型）建筑类
    /// 继承普通 <see cref="Building"/>，容器与升级逻辑全部在
    /// <see cref="Comp_QING_IndexGeneBank"/> 组件中实现（与原版基因库架构一致）。
    /// 本类唯一职责：让建筑名称在 2 级及以后携带等级后缀（Label / LabelShort 等均走 LabelNoCount）。
    /// </summary>
    public class Building_QING_IndexGeneBank : Building
    {
        /// <summary>升级组件（找不到时按 1 级处理，保证任何情况下名称都不会空引用）</summary>
        public Comp_QING_IndexGeneBank UpgradeComp =>
            this.TryGetComp<Comp_QING_IndexGeneBank>();

        /// <summary>
        /// 重写不带数量标签：
        /// 1 级显示「基因库（索引型）」，2 级起显示「基因库（索引型）·2级」……满级「·5级」。
        /// Thing.Label / LabelShort / 信息卡标题等所有名称展示最终都汇聚到这里。
        /// </summary>
        public override string LabelNoCount
        {
            get
            {
                string baseLabel = base.LabelNoCount;
                int lv = UpgradeComp?.Level ?? 1;
                if (lv <= 1)
                {
                    return baseLabel;
                }
                return baseLabel + " " + "QING_IndexGeneBank_LevelSuffix".Translate(lv);
            }
        }
    }
}
