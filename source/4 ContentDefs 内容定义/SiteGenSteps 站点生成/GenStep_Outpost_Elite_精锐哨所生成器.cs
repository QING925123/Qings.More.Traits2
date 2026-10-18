using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 精锐哨所生成器（分数驱动版）
    ///
    /// 相对旧版的两点变化：
    ///   1. 哨所边长不再由 XML 三档硬写（16 / 20 / 24），而是由本部件的子分数经
    ///      QING_SiteBudgetUtility.OutpostSizeFrom 连续换算 —— 档位之间不再有断层；
    ///   2. 守卫装备不再是「一律海军甲 + 电荷步枪」，而是按子分数挑一档
    ///      QING_EliteLoadoutDef（低分轻甲、高分骑士甲），配置全在 XML。
    ///
    /// 注意：GenStep 实例由 GenStepDef 持有并被所有站点复用，
    ///       直接改 this.size 会污染后续站点，因此必须 try/finally 还原。
    /// </summary>
    public class QING_GenStep_Outpost_Elite : GenStep_Outpost
    {
        public override void Generate(Map map, GenStepParams parms)
        {
            // 本部件从预算表拿到的子分数；没有站点参数时（理论上不会发生）退化为 0
            float threatPoints = parms.sitePart?.parms?.threatPoints ?? 0f;

            int scaledSize = QING_SiteBudgetUtility.OutpostSizeFrom(threatPoints);
            int originalSize = size;
            try
            {
                size = scaledSize;
                base.Generate(map, parms);
            }
            finally
            {
                // 无论如何都还原，避免污染其他任务站点
                size = originalSize;
            }

            QING_EliteLoadoutDef loadout = QING_SiteBudgetUtility.ResolveLoadout(threatPoints);
            if (loadout == null)
            {
                // 没配置任何装备档位时不加装，保持原版哨所守卫
                return;
            }

            int count = 0;
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
            {
                if (pawn == null || !pawn.Spawned)
                {
                    continue;
                }
                if (pawn.RaceProps == null || !pawn.RaceProps.Humanlike)
                {
                    continue;
                }
                if (pawn.Faction == null || !pawn.Faction.HostileTo(Faction.OfPlayer))
                {
                    continue;
                }

                QING_EliteEquipmentUtility.GiveEliteEquipment(pawn, loadout);
                count++;
            }

            if (Qing_Mod.Settings?.ShowDebugLog == true)
            {
                LogUtil.Message($"[QING特性任务] 精锐哨所：边长 {scaledSize}，分数 {threatPoints:0} → 装备档位「{loadout.label}」，已装备 {count} 名守卫。");
            }
        }
    }
}
