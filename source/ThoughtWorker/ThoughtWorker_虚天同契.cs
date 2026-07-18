using QING_Traits.Utilities;
using RimWorld;
using Verse;

namespace QING_Traits
{
    // 虚天同契特性思考工作者
    // 当附近有QING_XTTQ特性的角色时，激活心情效果
    // 注意：此特性需要异象DLC
    public class ThoughtWorker_XuTianTongQi : ThoughtWorker
    {
        // 常量：最大生效距离（25格）
        private const float MaxDistance = 25f;

        // 缓存特性定义，避免重复查找
        private static TraitDef cachedXTTQTrait = null;
        private static bool hasCheckedTrait = false;

        // 获取QING_XTTQ特性定义（安全方式，处理DLC不存在的情况）
        private static TraitDef GetXTTQTrait()
        {
            if (!hasCheckedTrait)
            {
                hasCheckedTrait = true;
                // 检查异象DLC是否加载
                if (ModDetectionUtility.IsAnomalyActive)
                {
                    cachedXTTQTrait = DefDatabase<TraitDef>.GetNamedSilentFail("QING_XTTQ");
                }
            }
            return cachedXTTQTrait;
        }

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 1. 检查角色是否有效（在地图上、存活、非动物）
            if (!p.Spawned || p.Map == null || p.Dead || !p.RaceProps.Humanlike)
                return ThoughtState.Inactive;

            // 2. 获取特性定义（如果DLC未加载则返回Inactive）
            TraitDef xttqTrait = GetXTTQTrait();
            if (xttqTrait == null)
                return ThoughtState.Inactive;

            // 3. 遍历地图上所有角色
            foreach (Pawn otherPawn in p.Map.mapPawns.AllPawnsSpawned)
            {
                // 检查条件：
                // - 不是自己
                // - 是人类
                // - 不是死人
                // - 带有特性 QING_XTTQ
                if (otherPawn == p ||
                    !otherPawn.RaceProps.Humanlike ||
                    otherPawn.Dead ||
                    otherPawn.story?.traits?.HasTrait(xttqTrait) != true)
                {
                    continue; // 跳过不合格角色
                }

                // 4. 计算距离（25格内才生效）
                float distance = p.Position.DistanceTo(otherPawn.Position);
                if (distance <= MaxDistance)
                {
                    // 5. 只要找到一个符合条件的角色，就激活思想（不重复叠加）
                    return ThoughtState.ActiveAtStage(0);
                    // 注意：这里直接返回，确保多个 QING_XTTQ 角色不会叠加效果
                }
            }

            // 6. 没找到符合条件的角色，不激活思想
            return ThoughtState.Inactive;
        }
    }
}
