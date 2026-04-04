using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 金属怪形检测模式
    /// </summary>
    public enum MetalhorrorCheckMode
    {
        /// <summary>
        /// 检测自己是否感染金属怪形
        /// </summary>
        SelfInfected,

        /// <summary>
        /// 检测自己是否未感染金属怪形
        /// </summary>
        SelfNotInfected,

        /// <summary>
        /// 检测附近是否有人感染金属怪形
        /// </summary>
        NearbyInfected,

        /// <summary>
        /// 检测附近感染金属怪形的人数
        /// </summary>
        CountNearbyInfected
    }

    /// <summary>
    /// 金属怪形检测器
    /// 检测金属怪形感染状态（需要Anomaly DLC）
    /// </summary>
    public class PawnMetalhorrorChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 检测器唯一标识符
        /// </summary>
        public override string CheckerId => "PawnMetalhorrorChecker";

        /// <summary>
        /// 检测模式
        /// </summary>
        public MetalhorrorCheckMode Mode { get; set; } = MetalhorrorCheckMode.SelfInfected;

        /// <summary>
        /// 是否需要Anomaly DLC（如果DLC未激活则返回false）
        /// </summary>
        public bool RequireAnomaly { get; set; } = true;

        /// <summary>
        /// 附近检测半径（格）
        /// </summary>
        public float NearbyRadius { get; set; } = 25f;

        /// <summary>
        /// 最小感染人数（用于CountNearbyInfected模式）
        /// </summary>
        public int MinInfectedCount { get; set; } = 1;

        /// <summary>
        /// 执行检测
        /// </summary>
        protected override bool DoCheck(ConditionCheckContext context)
        {
            // 检查Anomaly DLC是否激活
            if (RequireAnomaly && !ModsConfig.AnomalyActive)
                return false;

            if (context.Pawn == null)
                return false;

            switch (Mode)
            {
                case MetalhorrorCheckMode.SelfInfected:
                    return CheckSelfInfected(context);

                case MetalhorrorCheckMode.SelfNotInfected:
                    return CheckSelfNotInfected(context);

                case MetalhorrorCheckMode.NearbyInfected:
                    return CheckNearbyInfected(context);

                case MetalhorrorCheckMode.CountNearbyInfected:
                    return CheckCountNearbyInfected(context);

                default:
                    return false;
            }
        }

        /// <summary>
        /// 检测自己是否感染金属怪形
        /// </summary>
        private bool CheckSelfInfected(ConditionCheckContext context)
        {
            if (MetalhorrorUtility.IsInfected(context.Pawn))
            {
                context.ResultDetail = "角色已感染金属怪形";
                return true;
            }
            return false;
        }

        /// <summary>
        /// 检测自己是否未感染金属怪形
        /// </summary>
        private bool CheckSelfNotInfected(ConditionCheckContext context)
        {
            if (!MetalhorrorUtility.IsInfected(context.Pawn))
            {
                context.ResultDetail = "角色未感染金属怪形";
                return true;
            }
            return false;
        }

        /// <summary>
        /// 检测附近是否有人感染金属怪形
        /// </summary>
        private bool CheckNearbyInfected(ConditionCheckContext context)
        {
            if (context.Pawn.Map == null)
                return false;

            foreach (var otherPawn in context.Pawn.Map.mapPawns.AllPawnsSpawned)
            {
                if (otherPawn == context.Pawn)
                    continue;

                if (otherPawn.Dead)
                    continue;

                if (!context.Pawn.Position.InHorDistOf(otherPawn.Position, NearbyRadius))
                    continue;

                if (MetalhorrorUtility.IsInfected(otherPawn))
                {
                    context.ResultDetail = $"附近有感染金属怪形的角色: {otherPawn.LabelShort}";
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 检测附近感染金属怪形的人数
        /// </summary>
        private bool CheckCountNearbyInfected(ConditionCheckContext context)
        {
            if (context.Pawn.Map == null)
                return false;

            int infectedCount = 0;

            foreach (var otherPawn in context.Pawn.Map.mapPawns.AllPawnsSpawned)
            {
                if (otherPawn == context.Pawn)
                    continue;

                if (otherPawn.Dead)
                    continue;

                if (!context.Pawn.Position.InHorDistOf(otherPawn.Position, NearbyRadius))
                    continue;

                if (MetalhorrorUtility.IsInfected(otherPawn))
                {
                    infectedCount++;
                }
            }

            if (infectedCount >= MinInfectedCount)
            {
                context.ResultDetail = $"附近有 {infectedCount} 人感染金属怪形";
                return true;
            }

            return false;
        }
    }
}
