using RimWorld;
using Verse;
using System.Linq;

namespace QING_Traits
{
    public class ThoughtWorker_MidasDesire : ThoughtWorker
    {
        // 缓存弥达斯之心特性定义
        private static readonly TraitDef midasTraitDef;

        // 静态构造函数初始化缓存
        static ThoughtWorker_MidasDesire()
        {
            midasTraitDef = DefDatabase<TraitDef>.GetNamedSilentFail("QING_MDSZX");
        }

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 基础检查
            if (p == null || !p.IsColonist)
                return ThoughtState.Inactive;

            // 快速检查：如果弥达斯之心特性定义不存在，直接返回
            if (midasTraitDef == null)
                return ThoughtState.Inactive;

            // 检查是否有弥达斯之心的殖民者
            // 每次调用都重新检查，确保及时更新
            bool hasMidasColonist = PawnsFinder.AllMaps_FreeColonists
                .Any(pawn => pawn?.story?.traits?.HasTrait(midasTraitDef) == true);

            if (!hasMidasColonist)
                return ThoughtState.Inactive;

            // 计算黄金数量
            int goldCount = CalculatePureItemGold();

            // 返回带有当前黄金数量的思绪状态
            return ThoughtState.ActiveAtStage(GetStageIndex(goldCount), goldCount.ToString());
        }

        private int GetStageIndex(int goldCount)
        {
            if (goldCount < 200) return 0;
            if (goldCount < 500) return 1;
            if (goldCount < 1000) return 2;
            if (goldCount < 3000) return 3;
            return 4;
        }

        private int CalculatePureItemGold()
        {
            ThingDef goldDef = ThingDefOf.Gold;
            int total = 0;

            foreach (Map map in Find.Maps.Where(m => m.IsPlayerHome))
            {
                if (map?.listerThings == null) continue;

                total += map.listerThings.ThingsOfDef(goldDef)?
                    .Where(t => t?.Spawned == true || t?.IsInAnyStorage() == true)
                    .Sum(t => t.stackCount) ?? 0;
            }
            return total;
        }
    }
}
