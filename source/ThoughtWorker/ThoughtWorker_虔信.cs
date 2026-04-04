using RimWorld;
using Verse;
using System.Linq;
using System.Collections.Generic;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{
    // 对机械师的社交惩罚
    // 参考HVT_Mechaphobe的实现方式，使用CurrentSocialStateInternal检测对方是否是机械师
    public class ThoughtWorker_QING_QX_VsMechanitor : ThoughtWorker
    {
        // 缓存检测器实例
        private static readonly PawnMechanitorChecker mechanitorChecker = new()
        {
            Mode = MechanitorCheckMode.IsMechanitor
        };

        protected override ThoughtState CurrentSocialStateInternal(Pawn pawn, Pawn other)
        {
            // 需要Biotech激活
            if (!ModsConfig.BiotechActive)
            {
                return false;
            }

            // 检查双方是否互相认识
            if (!RelationsUtility.PawnsKnowEachOther(pawn, other))
            {
                return false;
            }

            // 使用条件检测器框架检测对方是否是机械师
            var context = new ConditionCheckContext(other);
            if (mechanitorChecker.Check(context))
            {
                return ThoughtState.ActiveDefault;
            }

            return false;
        }
    }

    // 作为机械师的自我感受
    // 参考HVT_Mechaphobe的实现，检测p.mechanitor != null
    public class ThoughtWorker_QING_QX_IsMechanitor : ThoughtWorker
    {
        // 缓存检测器实例
        private static readonly PawnMechanitorChecker mechanitorChecker = new()
        {
            Mode = MechanitorCheckMode.IsMechanitor
        };

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 需要Biotech激活
            if (!ModsConfig.BiotechActive)
            {
                return ThoughtState.Inactive;
            }

            // 使用条件检测器框架检测是否是机械师
            var context = new ConditionCheckContext(p);
            if (mechanitorChecker.Check(context))
            {
                return ThoughtState.ActiveDefault;
            }

            return ThoughtState.Inactive;
        }
    }

    // 遇到机械体的心情惩罚
    // 基于殖民地机械体总数的三级心情惩罚
    // 小于5个：-5心情，小于10个：-10心情，否则：-15心情
    public class ThoughtWorker_QING_QX_NearMechanoids : ThoughtWorker
    {
        // 缓存检测器实例
        private static readonly PawnNearbyMechanoidChecker mechanoidChecker = new()
        {
            Mode = NearbyMechanoidCheckMode.CountNearbyMechanoids,
            DetectionRadius = 999f // 检测整个地图
        };

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 基础检查：Biotech激活、拥有特性、是殖民者、在地图上
            if (!ModsConfig.BiotechActive || 
                !p.story.traits.HasTrait(QING_TraitsDefOf.QING_QX) ||
                !p.IsColonist ||
                p.Map == null)
            {
                return false;
            }

            // 使用条件检测器框架检测机械体数量
            var context = new ConditionCheckContext(p);
            if (mechanoidChecker.Check(context))
            {
                // 从上下文获取机械体数量
                int mechanoidCount = context.GetExtraData<int>("mechanoidCount", 0);

                // 根据机械体数量返回不同阶段
                if (mechanoidCount < 5)
                {
                    return ThoughtState.ActiveAtStage(0);
                }
                else if (mechanoidCount < 10)
                {
                    return ThoughtState.ActiveAtStage(1);
                }
                else
                {
                    return ThoughtState.ActiveAtStage(2);
                }
            }

            return false;
        }
    }
}
