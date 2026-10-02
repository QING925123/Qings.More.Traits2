using System;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 精锐哨所生成器
    /// 继承原版 GenStep_Outpost 生成哨所建筑与守卫，生成完成后为所有敌对人类守卫
    /// 装备精锐护甲与武器（走公共工具 QING_EliteEquipmentUtility），实现"穿甲"效果
    /// </summary>
    public class QING_GenStep_Outpost_Elite : GenStep_Outpost
    {
        public override void Generate(Map map, GenStepParams parms)
        {
            base.Generate(map, parms);

            // 为所有已生成的敌对守卫补发精锐装备
            int count = 0;
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
            {
                if (pawn == null || !pawn.Spawned) continue;
                if (pawn.RaceProps == null || !pawn.RaceProps.Humanlike) continue;
                if (pawn.Faction == null || !pawn.Faction.HostileTo(Faction.OfPlayer)) continue;

                QING_EliteEquipmentUtility.GiveEliteEquipment(pawn);
                count++;
            }

            if (Qing_Mod.Settings?.ShowDebugLog == true)
            {
                LogUtil.Message($"[QING特性任务] 精锐哨所：已为 {count} 名敌对守卫装备精锐武器与装甲。");
            }
        }
    }
}
