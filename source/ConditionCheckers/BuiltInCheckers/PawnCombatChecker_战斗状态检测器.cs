using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 战斗状态检测模式
    /// </summary>
    public enum CombatCheckMode
    {
        /// <summary>
        /// 检测是否在战斗中（有敌人在附近）
        /// </summary>
        InCombat,

        /// <summary>
        /// 检测附近是否有敌方目标
        /// </summary>
        HasEnemyTargets,

        /// <summary>
        /// 检测附近是否有友方目标
        /// </summary>
        HasAllyTargets,

        /// <summary>
        /// 检测是否被攻击
        /// </summary>
        IsUnderAttack
    }

    /// <summary>
    /// 战斗状态检测器
    /// 基于原版懦夫特性的战斗判定机制
    /// </summary>
    public class PawnCombatChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 检测器唯一标识符
        /// </summary>
        public override string CheckerId => "PawnCombatChecker";

        /// <summary>
        /// 检测模式
        /// </summary>
        public CombatCheckMode Mode { get; set; } = CombatCheckMode.InCombat;

        /// <summary>
        /// 战斗检测半径（格）
        /// </summary>
        public float CombatRadius { get; set; } = 15f;

        /// <summary>
        /// 是否需要视线
        /// </summary>
        public bool RequireLineOfSight { get; set; } = true;

        /// <summary>
        /// 最小敌人数量
        /// </summary>
        public int MinEnemyCount { get; set; } = 1;

        /// <summary>
        /// 执行检测
        /// </summary>
        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.Map == null)
                return false;

            switch (Mode)
            {
                case CombatCheckMode.InCombat:
                    return CheckInCombat(context);

                case CombatCheckMode.HasEnemyTargets:
                    return CheckHasEnemyTargets(context);

                case CombatCheckMode.HasAllyTargets:
                    return CheckHasAllyTargets(context);

                case CombatCheckMode.IsUnderAttack:
                    return CheckIsUnderAttack(context);

                default:
                    return false;
            }
        }

        /// <summary>
        /// 检测是否在战斗中（基于原版懦夫机制）
        /// </summary>
        private bool CheckInCombat(ConditionCheckContext context)
        {
            var attackTargetsCache = context.Pawn.Map.attackTargetsCache;
            if (attackTargetsCache == null)
                return false;

            var potentialTargets = attackTargetsCache.GetPotentialTargetsFor(context.Pawn);
            if (potentialTargets == null)
                return false;

            int validTargetCount = 0;
            float radiusSquared = CombatRadius * CombatRadius;

            foreach (var target in potentialTargets)
            {
                Thing targetThing = target.Thing;
                if (targetThing == null || targetThing.DestroyedOrNull())
                    continue;

                // 检查目标是否是角色
                Pawn targetPawn = targetThing as Pawn;
                if (targetPawn != null)
                {
                    // 角色必须是活的
                    if (targetPawn.Dead || targetPawn.Downed)
                        continue;
                }

                // 检查距离
                if (targetThing.Position.DistanceToSquared(context.Pawn.Position) >= radiusSquared)
                    continue;

                // 检查视线
                if (RequireLineOfSight && !GenSight.LineOfSight(targetThing.Position, context.Pawn.Position, context.Pawn.Map))
                    continue;

                validTargetCount++;
            }

            if (validTargetCount >= MinEnemyCount)
            {
                context.ResultDetail = $"在战斗中，附近有 {validTargetCount} 个有效目标";
                return true;
            }

            return false;
        }

        /// <summary>
        /// 检测是否有敌方目标
        /// </summary>
        private bool CheckHasEnemyTargets(ConditionCheckContext context)
        {
            if (context.Pawn.Map?.mapPawns == null)
                return false;

            float radiusSquared = CombatRadius * CombatRadius;
            int enemyCount = 0;

            foreach (var pawn in context.Pawn.Map.mapPawns.AllPawnsSpawned)
            {
                if (pawn == context.Pawn)
                    continue;

                if (!pawn.HostileTo(context.Pawn))
                    continue;

                if (pawn.Dead || pawn.Downed)
                    continue;

                if (context.Pawn.Position.DistanceToSquared(pawn.Position) >= radiusSquared)
                    continue;

                if (RequireLineOfSight && !GenSight.LineOfSight(pawn.Position, context.Pawn.Position, context.Pawn.Map))
                    continue;

                enemyCount++;
            }

            if (enemyCount >= MinEnemyCount)
            {
                context.ResultDetail = $"附近有 {enemyCount} 个敌方目标";
                return true;
            }

            return false;
        }

        /// <summary>
        /// 检测是否有友方目标
        /// </summary>
        private bool CheckHasAllyTargets(ConditionCheckContext context)
        {
            if (context.Pawn.Map?.mapPawns == null)
                return false;

            float radiusSquared = CombatRadius * CombatRadius;
            int allyCount = 0;

            foreach (var pawn in context.Pawn.Map.mapPawns.AllPawnsSpawned)
            {
                if (pawn == context.Pawn)
                    continue;

                if (pawn.HostileTo(context.Pawn))
                    continue;

                if (pawn.Dead || pawn.Downed)
                    continue;

                if (context.Pawn.Position.DistanceToSquared(pawn.Position) >= radiusSquared)
                    continue;

                allyCount++;
            }

            if (allyCount > 0)
            {
                context.ResultDetail = $"附近有 {allyCount} 个友方目标";
                return true;
            }

            return false;
        }

        /// <summary>
        /// 检测是否被攻击
        /// </summary>
        private bool CheckIsUnderAttack(ConditionCheckContext context)
        {
            // 检查最近是否受到伤害
            // 通过检查角色的battleLog来判断
            if (context.Pawn.records?.GetValue(RecordDefOf.DamageTaken) > 0)
            {
                // 简化判断：如果角色有受到伤害记录，认为可能被攻击
                context.ResultDetail = "角色可能正在被攻击";
                return true;
            }

            return false;
        }
    }
}
