using QING_Traits.Utilities;
using RimWorld;
using Verse;
using System.Linq;
using System.Collections.Generic;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{
    // 对机械师的社交惩罚
    // 【性能优化】复用检测器实例，避免每tick创建新对象导致GC压力
    public class ThoughtWorker_QING_QX_VsMechanitor : ThoughtWorker
    {
        // 【优化】复用机械师检测器实例，避免每次社交检查都创建新对象
        private static readonly PawnMechanitorChecker mechanitorChecker = new()
        {
            Mode = MechanitorCheckMode.IsMechanitor
        };

        protected override ThoughtState CurrentSocialStateInternal(Pawn pawn, Pawn other)
        {
            // 需要Biotech激活
            if (!ModDetectionUtility.IsBiotechActive)
            {
                return false;
            }

            // 检查双方是否互相认识
            if (!RelationsUtility.PawnsKnowEachOther(pawn, other))
            {
                return false;
            }

            // 【优化】使用复用的检测器实例，只创建新的Context（包含动态Pawn引用）
            var context = new ConditionCheckContext(other);
            if (mechanitorChecker.Check(context))
            {
                return ThoughtState.ActiveDefault;
            }

            return false;
        }
    }


    // 遇到机械体的心情惩罚
    // 基于附近机械体数量的三级心情惩罚（15格范围内）
    // 小于5个：-5心情，小于10个：-10心情，否则：-15心情
    // 【V2.0优化】使用QING_TraitCache泛型值缓存系统实现Pawn级独立缓存
    // 解决原版静态缓存导致多Pawn场景下数据不准确的问题
    public class ThoughtWorker_QING_QX_NearMechanoids : ThoughtWorker
    {
        // 【优化】复用机械体检测器实例（统一版），避免每tick创建新对象导致GC压力
        private static readonly PawnNearbyLivingThingChecker mechanoidChecker = new()
        {
            TargetKinds = LivingThingKind.Mechanoid,
            CheckMode = NearbyLivingThingCheckMode.CountTargets,
            DetectionRadius = 15f // 15格检测半径，GenRadial最大支持200，此值安全
        };

        // 缓存间隔常量（600刻约等于10秒）
        private const int MechanoidCacheInterval = 600;

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 基础检查：Biotech激活、拥有特性、是殖民者、在地图上
            if (!ModDetectionUtility.IsBiotechActive || 
                !QING_TraitCache.HasTrait(p, "QING_QX") ||
                !p.IsColonist ||
                p.Map == null)
            {
                return false;
            }

            // 【核心优化】使用QING_TraitCache泛型值缓存系统
            // 每个Pawn独立缓存机械体数量，解决原版静态缓存的共享数据问题
            // 缓存键包含Pawn的ThingID，确保每个Pawn有独立的缓存条目
            string cacheKey = $"QX_MechanoidCount_{p.ThingID}";
            int mechanoidCount = QING_TraitCache.GetCachedValue(cacheKey, () => 
            {
                // 缓存未命中时执行实际检测逻辑
                // Context必须每次新建，因为它持有对特定Pawn的引用
                var context = new ConditionCheckContext(p) { IncludeDetail = false };

                // 【优化】使用复用的检测器实例
                if (mechanoidChecker.Check(context))
                {
                    return context.GetExtraData<int>("mechanoidCount", 0);
                }
                return 0;
            }, MechanoidCacheInterval); // 600刻缓存间隔

            // 【空值保护】没有机械体时不触发任何减益，避免0<5误触发第一级心情惩罚
            if (mechanoidCount <= 0)
                return false;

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
    }
}
