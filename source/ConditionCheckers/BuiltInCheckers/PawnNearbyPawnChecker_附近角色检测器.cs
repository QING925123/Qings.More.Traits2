using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 附近角色检测模式
    /// </summary>
    public enum NearbyPawnCheckMode
    {
        /// <summary>
        /// 检测附近是否有符合条件的角色
        /// </summary>
        HasNearbyPawn,

        /// <summary>
        /// 检测附近符合条件的角色数量
        /// </summary>
        CountNearbyPawns,

        /// <summary>
        /// 检测附近是否有特定特性的角色
        /// </summary>
        HasNearbyPawnWithTrait,

        /// <summary>
        /// 检测附近是否有敌对角色
        /// </summary>
        HasNearbyHostile,

        /// <summary>
        /// 检测附近是否有友方角色
        /// </summary>
        HasNearbyAlly
    }

    /// <summary>
    /// 附近角色检测器
    /// 检测附近是否有符合条件的角色（支持特性、派系、种族过滤）
    /// </summary>
    public class PawnNearbyPawnChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 检测器唯一标识符
        /// </summary>
        public override string CheckerId => "PawnNearbyPawnChecker";

        /// <summary>
        /// 检测模式
        /// </summary>
        public NearbyPawnCheckMode Mode { get; set; } = NearbyPawnCheckMode.HasNearbyPawn;

        /// <summary>
        /// 检测半径（格）
        /// </summary>
        public float DetectionRadius { get; set; } = 10f;

        /// <summary>
        /// 需要的特性Def名称列表
        /// </summary>
        public List<string> RequiredTraitDefNames { get; set; } = [];

        /// <summary>
        /// 是否要求是人类
        /// </summary>
        public bool RequireHumanlike { get; set; } = true;

        /// <summary>
        /// 是否要求存活
        /// </summary>
        public bool RequireAlive { get; set; } = true;

        /// <summary>
        /// 是否排除自己
        /// </summary>
        public bool ExcludeSelf { get; set; } = true;

        /// <summary>
        /// 最小数量（用于CountNearbyPawns模式）
        /// </summary>
        public int MinCount { get; set; } = 1;

        /// <summary>
        /// 最大数量（用于CountNearbyPawns模式，-1表示无限制）
        /// </summary>
        public int MaxCount { get; set; } = -1;

        /// <summary>
        /// 是否检测正在执行特定工作的角色
        /// </summary>
        public JobDef RequiredJobDef { get; set; } = null;

        /// <summary>
        /// 执行检测
        /// </summary>
        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.Map == null)
                return false;

            // 获取检测范围内的所有角色
            var nearbyPawns = GetNearbyPawns(context);

            return Mode switch
            {
                NearbyPawnCheckMode.HasNearbyPawn => CheckHasNearbyPawn(context, nearbyPawns),
                NearbyPawnCheckMode.CountNearbyPawns => CheckCountNearbyPawns(context, nearbyPawns),
                NearbyPawnCheckMode.HasNearbyPawnWithTrait => CheckHasNearbyPawnWithTrait(context, nearbyPawns),
                NearbyPawnCheckMode.HasNearbyHostile => CheckHasNearbyHostile(context, nearbyPawns),
                NearbyPawnCheckMode.HasNearbyAlly => CheckHasNearbyAlly(context, nearbyPawns),
                _ => false,
            };
        }

        /// <summary>
        /// 获取检测范围内的角色
        /// 性能优化：使用GenRadial.RadialDistinctThingsAround进行空间范围查询
        /// 相比手动遍历所有Pawn再过滤距离，该方法利用内部空间索引，性能提升显著
        /// </summary>
        private IEnumerable<Pawn> GetNearbyPawns(ConditionCheckContext context)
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

                // 排除自己
                if (ExcludeSelf && pawn == context.Pawn)
                    continue;

                // 检查是否是人类
                if (RequireHumanlike && !pawn.RaceProps.Humanlike)
                    continue;

                // 检查是否存活
                if (RequireAlive && pawn.Dead)
                    continue;

                // 检查是否在执行特定工作
                if (RequiredJobDef != null)
                {
                    if (pawn.CurJob?.def != RequiredJobDef)
                        continue;
                }

                yield return pawn;
            }
        }

        /// <summary>
        /// 检测是否有附近角色
        /// </summary>
        private bool CheckHasNearbyPawn(ConditionCheckContext context, IEnumerable<Pawn> nearbyPawns)
        {
            int count = nearbyPawns.Count();
            if (count > 0)
            {
                context.ResultDetail = $"附近有 {count} 个角色";
                return true;
            }
            return false;
        }

        /// <summary>
        /// 检测附近角色数量
        /// </summary>
        private bool CheckCountNearbyPawns(ConditionCheckContext context, IEnumerable<Pawn> nearbyPawns)
        {
            int count = nearbyPawns.Count();

            if (count < MinCount)
                return false;

            if (MaxCount > 0 && count > MaxCount)
                return false;

            context.ResultDetail = $"附近有 {count} 个角色（范围: {MinCount}-{MaxCount}）";
            return true;
        }

        /// <summary>
        /// 检测是否有特定特性的角色
        /// </summary>
        private bool CheckHasNearbyPawnWithTrait(ConditionCheckContext context, IEnumerable<Pawn> nearbyPawns)
        {
            if (RequiredTraitDefNames == null || RequiredTraitDefNames.Count == 0)
                return false;

            // 获取所有需要的特性定义
            var traitDefs = new List<TraitDef>();
            foreach (var traitDefName in RequiredTraitDefNames)
            {
                var traitDef = DefDatabase<TraitDef>.GetNamedSilentFail(traitDefName);
                if (traitDef != null)
                    traitDefs.Add(traitDef);
            }

            if (traitDefs.Count == 0)
                return false;

            foreach (var pawn in nearbyPawns)
            {
                if (pawn.story?.traits == null)
                    continue;

                foreach (var traitDef in traitDefs)
                {
                    if (pawn.story.traits.HasTrait(traitDef))
                    {
                        context.ResultDetail = $"附近有拥有特性 {traitDef.LabelCap} 的角色";
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// 检测是否有敌对角色
        /// </summary>
        private bool CheckHasNearbyHostile(ConditionCheckContext context, IEnumerable<Pawn> nearbyPawns)
        {
            foreach (var pawn in nearbyPawns)
            {
                if (pawn.HostileTo(context.Pawn))
                {
                    context.ResultDetail = $"附近有敌对角色: {pawn.LabelShort}";
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 检测是否有友方角色
        /// </summary>
        private bool CheckHasNearbyAlly(ConditionCheckContext context, IEnumerable<Pawn> nearbyPawns)
        {
            foreach (var pawn in nearbyPawns)
            {
                if (!pawn.HostileTo(context.Pawn) && pawn.Faction == context.Pawn.Faction)
                {
                    context.ResultDetail = $"附近有友方角色: {pawn.LabelShort}";
                    return true;
                }
            }
            return false;
        }
    }
}
