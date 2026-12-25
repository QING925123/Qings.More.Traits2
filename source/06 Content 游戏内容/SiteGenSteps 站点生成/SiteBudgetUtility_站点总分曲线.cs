using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 站点总分曲线工具
    ///
    /// 职责：只做「分数 → 规模」的换算，不碰任何生成流程。
    /// 所有魔法数字集中在这里，方便一次调平衡；调用方只管把分数递进来。
    /// </summary>
    internal static class QING_SiteBudgetUtility
    {
        // ── 炮塔 ──────────────────────────────────────────────
        /// <summary>
        /// 换算单座炮塔所需的子分数。
        /// 原版 SitePartWorker_Turrets 用 45（= Turret_MiniTurret 的 combatPower），
        /// 那样会在约 495 点就顶到原版上限 11，分数再涨毫无意义。
        /// 这里取 85，让中低分段保有数量梯度，高分端由 MaxTurrets 兜底。
        /// </summary>
        public const float ThreatPointsPerTurret = 85f;

        /// <summary>炮塔数量下限（保底有防空能力）</summary>
        public const int MinTurrets = 2;

        /// <summary>炮塔数量上限（防止高分任务堆到卡帧）</summary>
        public const int MaxTurrets = 18;

        // ── 哨所 ──────────────────────────────────────────────
        /// <summary>哨所边长基准值（原版 GenStep_Outpost.size 默认 16）</summary>
        public const int OutpostBaseSize = 14;

        /// <summary>每多少威胁点数让哨所边长 +1</summary>
        public const float OutpostSizeThreatPointsPerStep = 150f;

        /// <summary>哨所边长下限 / 上限</summary>
        public const int OutpostMinSize = 16;
        public const int OutpostMaxSize = 36;

        /// <summary>
        /// 把「站点部件的子分数」换算成炮塔数量。
        /// 原版是 clamp(round(points/45), 2, 11)，这里放宽上限，
        /// 让高分任务真的能靠分数换来更多炮塔，而不是早早顶格。
        /// </summary>
        public static int TurretCountFrom(float threatPoints)
        {
            if (threatPoints <= 0f)
            {
                return MinTurrets;
            }
            return Mathf.Clamp(Mathf.RoundToInt(threatPoints / ThreatPointsPerTurret), MinTurrets, MaxTurrets);
        }

        /// <summary>
        /// 把「哨所子分数」换算成哨所边长。
        /// 用连续曲线代替过去三档硬写的 16 / 20 / 24，档位之间不再有断层。
        /// </summary>
        public static int OutpostSizeFrom(float threatPoints)
        {
            if (threatPoints <= 0f)
            {
                return OutpostMinSize;
            }
            int steps = Mathf.RoundToInt(threatPoints / OutpostSizeThreatPointsPerStep);
            return Mathf.Clamp(OutpostBaseSize + steps, OutpostMinSize, OutpostMaxSize);
        }

        /// <summary>
        /// 解析档位：tierIndex &gt;= 0 时用显式档位（任务自己声明「我是哪一档」）；
        /// tierIndex &lt; 0 时按总分自动落到 [minPoints, maxPoints) 命中的第一档。
        /// 全部未命中时兜底返回最后一档，保证任务仍能生成。
        /// </summary>
        public static QING_SiteBudgetTier ResolveTier(QING_SiteBudgetDef budget, int tierIndex, float points)
        {
            if (budget?.tiers == null || budget.tiers.Count == 0)
            {
                return null;
            }

            if (tierIndex >= 0 && tierIndex < budget.tiers.Count)
            {
                return budget.tiers[tierIndex];
            }

            for (int i = 0; i < budget.tiers.Count; i++)
            {
                QING_SiteBudgetTier tier = budget.tiers[i];
                if (tier == null)
                {
                    continue;
                }
                if (points < tier.minPoints)
                {
                    continue;
                }
                // maxPoints < 0 表示无上限，0 视为无上限（避免配置时忘记写 -1 造成整档失效）
                if (tier.maxPoints > 0f && points >= tier.maxPoints)
                {
                    continue;
                }
                return tier;
            }

            return budget.tiers[budget.tiers.Count - 1];
        }

        /// <summary>
        /// 解析本档实际使用的总分倍率：档位未指定（&lt; 0）时用预算表全局值。
        /// </summary>
        public static float ResolvePointsMultiplier(QING_SiteBudgetDef budget, QING_SiteBudgetTier tier)
        {
            if (tier != null && tier.pointsMultiplier >= 0f)
            {
                return tier.pointsMultiplier;
            }
            return budget?.pointsMultiplier ?? 1f;
        }

        /// <summary>
        /// 按站点子分数挑一档精锐装备；一个都没有配置时返回 null（表示不加装）。
        /// </summary>
        public static QING_EliteLoadoutDef ResolveLoadout(float threatPoints)
        {
            // 直接线性扫一遍（档位通常只有个位数条），不做缓存，
            // 避免热重载或运行中增删 Def 后读到过期快照。
            QING_EliteLoadoutDef best = null;
            List<QING_EliteLoadoutDef> all = DefDatabase<QING_EliteLoadoutDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                QING_EliteLoadoutDef candidate = all[i];
                if (candidate == null || threatPoints < candidate.minThreatPoints)
                {
                    continue;
                }
                if (best == null || candidate.minThreatPoints > best.minThreatPoints)
                {
                    best = candidate;
                }
            }
            return best;
        }
    }
}
