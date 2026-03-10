using RimWorld;
using Verse;

namespace QING_Traits
{
    // 虚天同契特性思考工作者
    // 当附近有QING_XTTQ特性的角色时，激活心情效果
    public class ThoughtWorker_XuTianTongQi : ThoughtWorker
    {
        // 常量：最大生效距离（25格）
        private const float MaxDistance = 25f;

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 1. 检查角色是否有效（在地图上、存活、非动物）
            if (!p.Spawned || p.Map == null || p.Dead || !p.RaceProps.Humanlike)
                return ThoughtState.Inactive;

            // 2. 遍历地图上所有角色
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
                    otherPawn.story?.traits?.HasTrait(TraitDef.Named("QING_XTTQ")) != true)
                {
                    continue; // 跳过不合格角色
                }

                // 3. 计算距离（25格内才生效）
                float distance = p.Position.DistanceTo(otherPawn.Position);
                if (distance <= MaxDistance)
                {
                    // 4. 只要找到一个符合条件的角色，就激活思想（不重复叠加）
                    return ThoughtState.ActiveAtStage(0);
                    // 注意：这里直接返回，确保多个 QING_XTTQ 角色不会叠加效果
                }
            }

            // 5. 没找到符合条件的角色，不激活思想
            return ThoughtState.Inactive;
        }
    }
}
