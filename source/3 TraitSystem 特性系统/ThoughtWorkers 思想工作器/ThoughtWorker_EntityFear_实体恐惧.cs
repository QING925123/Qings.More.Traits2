using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{
    /// <summary>
    /// 实体恐惧心情工作器
    /// 当拥有实体恐惧特性的角色附近有异象DLC实体时触发负面心情
    ///
    /// 设计说明：
    /// - 仿照 ThoughtWorker_AnimalFear 的结构
    /// - 使用 PawnNearbyLivingThingChecker 统一检测框架
    /// - 目标类型设为 LivingThingKind.Entity（异象DLC实体）
    /// - 检测模式使用 HasTarget（有实体在附近即触发）
    /// </summary>
    public class ThoughtWorker_EntityFear : ThoughtWorker
    {
        /// <summary>
        /// 检测当前状态
        /// 当附近有异象实体时返回激活的心情状态
        /// </summary>
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 基础检查：角色必须存在、已生成、在地图上
            if (p == null || !p.Spawned || p.Map == null)
            {
                return ThoughtState.Inactive;
            }

            // 使用统一生命体条件检测器框架检测附近是否有异象实体
            var context = new ConditionCheckContext(p);
            var checker = new PawnNearbyLivingThingChecker
            {
                TargetKinds = LivingThingKind.Entity,       // 目标：异象DLC实体
                CheckMode = NearbyLivingThingCheckMode.HasTarget,  // 模式：检测是否有目标
                DetectionRadius = 10f                         // 检测半径：10格
            };

            if (checker.Check(context))
            {
                return ThoughtState.ActiveAtStage(0);
            }

            return ThoughtState.Inactive;
        }
    }
}
