using RimWorld;
using Verse;
using System.Linq;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{
    public class ThoughtWorker_MidasDesire : ThoughtWorker
    {
        // 缓存弥达斯之心特性定义
        private static readonly TraitDef midasTraitDef;

        // 缓存物品检测器实例
        private static readonly ColonyItemChecker goldChecker = new()
        {
            Mode = ColonyItemCheckMode.HasItem,
            ItemDefName = "Gold",
            CheckPlayerHomeOnly = true,
            CheckSpawnedOnly = false
        };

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

            // 使用条件检测器框架获取黄金数量
            var context = new ConditionCheckContext(p);
            goldChecker.Check(context);

            // 从上下文获取黄金数量
            int goldCount = context.GetExtraData<int>("itemCount", 0);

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
    }
}
