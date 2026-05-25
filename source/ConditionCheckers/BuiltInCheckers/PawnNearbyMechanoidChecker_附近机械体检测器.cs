using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 附近机械体检测模式
    /// </summary>
    public enum NearbyMechanoidCheckMode
    {
        /// <summary>
        /// 检测附近是否有机械体
        /// </summary>
        HasNearbyMechanoid,

        /// <summary>
        /// 检测附近是否有敌对机械体
        /// </summary>
        HasNearbyHostileMechanoid,

        /// <summary>
        /// 检测附近是否有友方机械体
        /// </summary>
        HasNearbyFriendlyMechanoid,

        /// <summary>
        /// 检测附近机械体数量
        /// </summary>
        CountNearbyMechanoids
    }

    /// <summary>
    /// 附近机械体检测器
    /// 检测附近是否有机械体（支持敌对、友方过滤）
    /// </summary>
    public class PawnNearbyMechanoidChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 检测器唯一标识符
        /// </summary>
        public override string CheckerId => "PawnNearbyMechanoidChecker";

        /// <summary>
        /// 检测模式
        /// </summary>
        public NearbyMechanoidCheckMode Mode { get; set; } = NearbyMechanoidCheckMode.HasNearbyMechanoid;

        /// <summary>
        /// 检测半径（格）
        /// </summary>
        public float DetectionRadius { get; set; } = 15f;

        /// <summary>
        /// 是否要求敌对
        /// </summary>
        public bool RequireHostile { get; set; } = false;

        /// <summary>
        /// 是否要求友方
        /// </summary>
        public bool RequireFriendly { get; set; } = false;

        /// <summary>
        /// 最小数量
        /// </summary>
        public int MinCount { get; set; } = 1;

        /// <summary>
        /// 最大数量（-1表示无限制）
        /// </summary>
        public int MaxCount { get; set; } = -1;

        /// <summary>
        /// 执行检测
        /// </summary>
        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.Map == null)
                return false;

            return Mode switch
            {
                NearbyMechanoidCheckMode.HasNearbyMechanoid => CheckHasNearbyMechanoid(context),
                NearbyMechanoidCheckMode.HasNearbyHostileMechanoid => CheckHasNearbyHostileMechanoid(context),
                NearbyMechanoidCheckMode.HasNearbyFriendlyMechanoid => CheckHasNearbyFriendlyMechanoid(context),
                NearbyMechanoidCheckMode.CountNearbyMechanoids => CheckCountNearbyMechanoids(context),
                _ => false,
            };
        }

        /// <summary>
        /// 获取检测范围内的机械体
        /// 性能优化：使用GenRadial.RadialDistinctThingsAround进行空间范围查询
        /// 相比手动遍历所有Pawn再过滤距离，该方法利用内部空间索引，性能提升显著
        /// </summary>
        private IEnumerable<Pawn> GetNearbyMechanoids(ConditionCheckContext context, bool hostileOnly = false, bool friendlyOnly = false)
        {
            // 使用GenRadial进行高效的范围查询（利用空间索引）
            foreach (var thing in GenRadial.RadialDistinctThingsAround(
                context.Pawn.PositionHeld,
                context.Pawn.MapHeld,
                DetectionRadius,
                true))  // useCenterAsTargetIfPossible=true提升性能
            {
                if (thing is not Pawn pawn)
                    continue;

                // 必须是机械体
                if (!pawn.RaceProps.IsMechanoid)
                    continue;

                // 检查是否敌对
                if (hostileOnly && !pawn.HostileTo(context.Pawn))
                    continue;

                // 检查是否友方
                if (friendlyOnly && (pawn.HostileTo(context.Pawn) || pawn.Faction != context.Pawn.Faction))
                    continue;

                yield return pawn;
            }
        }

        /// <summary>
        /// 检测附近是否有机械体
        /// </summary>
        private bool CheckHasNearbyMechanoid(ConditionCheckContext context)
        {
            var mechanoids = GetNearbyMechanoids(context);
            int count = mechanoids.Count();

            if (count > 0)
            {
                context.ResultDetail = $"附近有 {count} 个机械体";
                return true;
            }
            return false;
        }

        /// <summary>
        /// 检测附近是否有敌对机械体
        /// </summary>
        private bool CheckHasNearbyHostileMechanoid(ConditionCheckContext context)
        {
            var mechanoids = GetNearbyMechanoids(context, hostileOnly: true);
            int count = mechanoids.Count();

            if (count > 0)
            {
                context.ResultDetail = $"附近有 {count} 个敌对机械体";
                return true;
            }
            return false;
        }

        /// <summary>
        /// 检测附近是否有友方机械体
        /// </summary>
        private bool CheckHasNearbyFriendlyMechanoid(ConditionCheckContext context)
        {
            var mechanoids = GetNearbyMechanoids(context, friendlyOnly: true);
            int count = mechanoids.Count();

            if (count > 0)
            {
                context.ResultDetail = $"附近有 {count} 个友方机械体";
                return true;
            }
            return false;
        }

        /// <summary>
        /// 检测附近机械体数量
        /// </summary>
        private bool CheckCountNearbyMechanoids(ConditionCheckContext context)
        {
            var mechanoids = GetNearbyMechanoids(context, hostileOnly: RequireHostile, friendlyOnly: RequireFriendly);
            int count = mechanoids.Count();

            // 将机械体数量存储到上下文中，供调用方使用
            context.SetExtraData("mechanoidCount", count);

            if (count < MinCount)
                return false;

            if (MaxCount > 0 && count > MaxCount)
                return false;

            context.ResultDetail = $"附近有 {count} 个机械体（范围: {MinCount}-{MaxCount}）";
            return true;
        }
    }
}
