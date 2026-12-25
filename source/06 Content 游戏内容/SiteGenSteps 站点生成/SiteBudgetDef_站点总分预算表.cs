using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 站点总分预算表（站点系统的「一张总表」）
    ///
    /// 设计意图：
    ///   把「一个任务站点」从「若干 SitePartDef 各自算各自」改造成「先有总预算，再按份额切分」。
    ///   公式：子分数 = 任务总分 P × 档位倍率 × (本部件 share / 所有 wantsThreatPoints 部件的 share 之和)
    ///
    /// 于是：
    ///   - 加一个档位 = 加一行 QING_SiteBudgetTier
    ///   - 加一个部件 = 加一行 QING_SiteBudgetPart
    ///   - 调平衡      = 改 share 或 pointsMultiplier，不用碰 C#
    ///
    /// 注意：只有 SitePartDef.wantsThreatPoints 为 true 的部件会参与份额分母，
    ///       这与原版 SiteMakerHelper.GenerateDefaultParams 的语义保持一致；
    ///       不想吃分数的部件（如监狱）把 share 写成 0 或让它 wantsThreatPoints=false 即可。
    /// </summary>
    public class QING_SiteBudgetDef : Def
    {
        /// <summary>
        /// 全局总分倍率：子分数总和 = 任务总分 P × 本倍率（档位未单独指定时使用）。
        /// 原版按 1.0 给分，本 Mod 历史上靠 QuestNode_Multiply 写死 2.0 来补偿；
        /// 现在这份补偿搬到这里，成为可配置的一行数据，且由档位决定强度梯度。
        /// </summary>
        public float pointsMultiplier = 2f;

        /// <summary>
        /// 档位列表。顺序即优先级，自动选档时取第一个命中的档位。
        /// </summary>
        public List<QING_SiteBudgetTier> tiers;
    }

    /// <summary>
    /// 档位：一个「阵地骨架」（哪些部件参与）+ 该档的总量倍率。
    /// </summary>
    public class QING_SiteBudgetTier
    {
        /// <summary>
        /// 档位显示名（只用于日志与调试，不参与表现层）。
        /// </summary>
        public string label;

        /// <summary>
        /// 自动选档（tierIndex &lt; 0）时的分数下限（含）。
        /// </summary>
        public float minPoints = 0f;

        /// <summary>
        /// 自动选档时的分数上限（不含）。小于 0 表示无上限。
        /// </summary>
        public float maxPoints = -1f;

        /// <summary>
        /// 本档专属倍率。小于 0 时回退到 QING_SiteBudgetDef.pointsMultiplier。
        /// 用它可以轻松做「同一套骨架，难度线性递增」的梯度。
        /// </summary>
        public float pointsMultiplier = -1f;

        /// <summary>
        /// 本档的部件组成与份额。
        /// </summary>
        public List<QING_SiteBudgetPart> parts = new List<QING_SiteBudgetPart>();
    }

    /// <summary>
    /// 部件份额：哪个 SitePartDef 参与，以及它占多少权重（权重会被自动归一化）。
    /// </summary>
    public class QING_SiteBudgetPart
    {
        /// <summary>
        /// 目标部件定义。为空时跳过（容忍配置失误，不炸任务生成）。
        /// </summary>
        public SitePartDef sitePartDef;

        /// <summary>
        /// 相对份额。同档内所有 wantsThreatPoints=true 部件的 share 之和会被归一化成 1.0，
        /// 所以写 0.6 / 0.4 与写 6 / 4 等价。
        /// </summary>
        public float share = 1f;
    }
}
