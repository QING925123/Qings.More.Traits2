using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 按总分构建站点部件
    ///
    /// 替代原版的 QuestNode_GetSitePartDefsByTagsAndFaction + QuestNode_GetDefaultSitePartsParams 两步：
    ///   原版做法：按 tag 随机挑 SitePartDef → 把总分「等分」给所有 wantsThreatPoints 部件。
    ///   本节点：  读一张 QING_SiteBudgetDef 预算表 → 按档位取骨架 → 按 share 加权切分总分 →
    ///             逐个调 SitePartDef.Worker.GenerateDefaultParams 产出 SitePartParams。
    ///
    /// 关键点：这里产出的 List&lt;SitePartDefWithParams&gt; 会直接交给 QuestNode_GenerateSite，
    /// 而它的下游 QuestGen_Sites.GenerateSite → SiteMaker.MakeSite 是原样消费、不会重算分数，
    /// 所以整个链路没有任何 Harmony 补丁。
    /// </summary>
    public class QING_QuestNode_BuildSiteBudget : QuestNode
    {
        /// <summary>
        /// 预算表 defName。留空则使用 QING_SiteBudget_Main。
        /// </summary>
        [NoTranslate]
        public SlateRef<string> budgetDefName = "QING_SiteBudget_Main";

        /// <summary>
        /// 显式档位下标；小于 0 表示按总分自动选档。
        /// </summary>
        public int tierIndex = -1;

        /// <summary>
        /// 目标地块（与 QuestNode_GenerateSite 的 tile 保持一致）。
        /// </summary>
        public SlateRef<PlanetTile> tile;

        /// <summary>
        /// 站点所属派系（决定派系颜色、守卫兵种池等）。
        /// </summary>
        public SlateRef<Faction> faction;

        /// <summary>
        /// 读取总分的 Slate 变量名，默认 "points"。
        /// </summary>
        [NoTranslate]
        public SlateRef<string> pointsKey = "points";

        /// <summary>
        /// 产出结果写回的 Slate 变量名，默认 "sitePartsParams"（与 QuestNode_GenerateSite 对接）。
        /// </summary>
        [NoTranslate]
        public SlateRef<string> storeAs = "sitePartsParams";

        protected override bool TestRunInt(Slate slate)
        {
            // 预算表是纯配置，判定阶段不做拦截：真正缺配置时 RunInt 会打日志并让任务安全失败。
            return true;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;

            string defName = budgetDefName.GetValue(slate);
            if (string.IsNullOrEmpty(defName))
            {
                defName = "QING_SiteBudget_Main";
            }

            QING_SiteBudgetDef budget = DefDatabase<QING_SiteBudgetDef>.GetNamedSilentFail(defName);
            if (budget == null)
            {
                LogUtil.Error($"[QING特性任务] 找不到站点总分预算表「{defName}」，任务站点将无法生成。");
                return;
            }

            float points = slate.Get(pointsKey.GetValue(slate), 0f);
            QING_SiteBudgetTier tier = QING_SiteBudgetUtility.ResolveTier(budget, tierIndex, points);
            if (tier == null || tier.parts == null || tier.parts.Count == 0)
            {
                LogUtil.Error($"[QING特性任务] 预算表「{defName}」的档位配置为空（tierIndex={tierIndex} points={points}）。");
                return;
            }

            PlanetTile tileValue = tile.GetValue(slate);
            Faction factionValue = faction.GetValue(slate);

            // 档位总量 = 任务总分 × 本档倍率；share 在「想分分数」的部件之间归一化
            float totalPoints = points * QING_SiteBudgetUtility.ResolvePointsMultiplier(budget, tier);
            float shareSum = 0f;
            for (int i = 0; i < tier.parts.Count; i++)
            {
                QING_SiteBudgetPart part = tier.parts[i];
                if (part?.sitePartDef != null && part.sitePartDef.wantsThreatPoints)
                {
                    shareSum += Math.Max(0f, part.share);
                }
            }

            List<SitePartDefWithParams> result = new List<SitePartDefWithParams>(tier.parts.Count);
            for (int i = 0; i < tier.parts.Count; i++)
            {
                QING_SiteBudgetPart part = tier.parts[i];
                if (part?.sitePartDef == null)
                {
                    LogUtil.Error($"[QING特性任务] 预算表「{defName}」第 {i} 行的 sitePartDef 为空，已跳过。");
                    continue;
                }

                // 只有 wantsThreatPoints 的部件吃分数，其余（如监狱）保持 0，与原版语义一致
                float subPoints = 0f;
                if (part.sitePartDef.wantsThreatPoints && shareSum > 0f)
                {
                    subPoints = totalPoints * Math.Max(0f, part.share) / shareSum;
                }

                SitePartParams parms;
                try
                {
                    parms = part.sitePartDef.Worker.GenerateDefaultParams(subPoints, tileValue, factionValue);
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"[QING特性任务] 部件「{part.sitePartDef.defName}」参数生成失败：{ex}");
                    continue;
                }

                if (parms == null)
                {
                    continue;
                }

                result.Add(new SitePartDefWithParams(part.sitePartDef, parms));
            }

            if (result.Count == 0)
            {
                LogUtil.Error($"[QING特性任务] 预算表「{defName}」没有产出任何有效部件，任务站点将无法生成。");
                return;
            }

            string storeKey = storeAs.GetValue(slate);
            if (string.IsNullOrEmpty(storeKey))
            {
                storeKey = "sitePartsParams";
            }
            slate.Set(storeKey, result);
            slate.Set("sitePartCount", result.Count);

            if (Qing_Mod.Settings?.ShowDebugLog == true)
            {
                LogUtil.Message($"[QING特性任务] 站点总分结算：档位「{tier.label}」总分 {points:0} → {totalPoints:0}，产出 {result.Count} 个部件。");
            }
        }
    }
}
