using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 索引型基因库「单次升级」配置
    /// 列表中的第 1 项 = 从 1 级升到 2 级，第 N 项 = 从 N 级升到 N+1 级
    /// 全部数值均可在 XML 中配置
    /// </summary>
    public class QING_IndexGeneBankUpgrade
    {
        /// <summary>升级到该等级后的基因包容量上限</summary>
        public int capacity = 24;

        /// <summary>施工所需工时（ticks，60ticks=1秒；以建造速度100%的小人为基准）</summary>
        public int workTicks = 2000;

        /// <summary>执行施工所需的最低建造技能等级（搬料不受此限制）</summary>
        public int constructionSkill = 6;

        /// <summary>升级所需材料清单（每种 ThingDef 的需求量）</summary>
        public List<ThingDefCountClass> cost = new List<ThingDefCountClass>();
    }

    /// <summary>
    /// 索引型基因库组件属性
    /// 继承原版 <see cref="CompProperties_GenepackContainer"/>，
    /// 使本建筑在 Def 层就是一个合法的「基因包容器」，
    /// 能被原版基因组装器、搬运工、交易系统等一切基于 CompGenepackContainer 的逻辑直接识别。
    /// </summary>
    public class CompProperties_QING_IndexGeneBank : CompProperties_GenepackContainer
    {
        /// <summary>1 级（刚建成、未升级）时的基础容量</summary>
        public int baseCapacity = 32;

        /// <summary>
        /// 1 级时的基础电力消耗（W）。
        /// 每升一级电力消耗翻倍：实际消耗 = basePowerConsumption × 2^(当前等级-1)
        /// </summary>
        public float basePowerConsumption = 400f;

        /// <summary>
        /// 逐级升级配置列表（项目数 = 可升级次数）
        /// 例如配置 4 项，则建筑最高为 5 级
        /// </summary>
        public List<QING_IndexGeneBankUpgrade> upgrades = new List<QING_IndexGeneBankUpgrade>();

        public CompProperties_QING_IndexGeneBank()
        {
            // 指定自定义的组件实现类（它继承 CompGenepackContainer）
            compClass = typeof(Comp_QING_IndexGeneBank);
        }

        /// <summary>最高等级（1 级基础 + 升级配置项数）</summary>
        public int MaxLevel => 1 + (upgrades?.Count ?? 0);

        /// <summary>满级时的容量（用于 XML 中 maxCapacity 兜底值的对照）</summary>
        public int MaxCapacity
        {
            get
            {
                if (upgrades == null || upgrades.Count == 0)
                {
                    return baseCapacity;
                }
                return upgrades[upgrades.Count - 1].capacity;
            }
        }
    }
}
