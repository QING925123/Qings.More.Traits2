using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 附近动物检测模式
    /// </summary>
    public enum NearbyAnimalCheckMode
    {
        /// <summary>
        /// 检测附近是否有动物
        /// </summary>
        HasNearbyAnimal,

        /// <summary>
        /// 检测附近是否有野生动物
        /// </summary>
        HasNearbyWildAnimal,

        /// <summary>
        /// 检测附近是否有敌对动物
        /// </summary>
        HasNearbyHostileAnimal,

        /// <summary>
        /// 检测附近动物数量
        /// </summary>
        CountNearbyAnimals
    }

    /// <summary>
    /// 附近动物检测器
    /// 检测附近是否有动物（支持野生、敌对等过滤）
    /// </summary>
    public class PawnNearbyAnimalChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 检测器唯一标识符
        /// </summary>
        public override string CheckerId => "PawnNearbyAnimalChecker";

        /// <summary>
        /// 检测模式
        /// </summary>
        public NearbyAnimalCheckMode Mode { get; set; } = NearbyAnimalCheckMode.HasNearbyWildAnimal;

        /// <summary>
        /// 检测半径（格）
        /// </summary>
        public float DetectionRadius { get; set; } = 10f;

        /// <summary>
        /// 是否要求野生动物
        /// </summary>
        public bool RequireWild { get; set; } = true;

        /// <summary>
        /// 是否要求敌对
        /// </summary>
        public bool RequireHostile { get; set; } = false;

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

            switch (Mode)
            {
                case NearbyAnimalCheckMode.HasNearbyAnimal:
                    return CheckHasNearbyAnimal(context);

                case NearbyAnimalCheckMode.HasNearbyWildAnimal:
                    return CheckHasNearbyWildAnimal(context);

                case NearbyAnimalCheckMode.HasNearbyHostileAnimal:
                    return CheckHasNearbyHostileAnimal(context);

                case NearbyAnimalCheckMode.CountNearbyAnimals:
                    return CheckCountNearbyAnimals(context);

                default:
                    return false;
            }
        }

        /// <summary>
        /// 获取检测范围内的动物
        /// </summary>
        private IEnumerable<Pawn> GetNearbyAnimals(ConditionCheckContext context, bool wildOnly = false, bool hostileOnly = false)
        {
            foreach (Pawn pawn in GenRadial.RadialDistinctThingsAround(
                context.Pawn.PositionHeld,
                context.Pawn.MapHeld,
                DetectionRadius,
                true).OfType<Pawn>())
            {
                // 必须是动物
                if (!pawn.RaceProps.Animal)
                    continue;

                // 检查是否是野生动物
                if (wildOnly && pawn.Faction != null && !pawn.InAggroMentalState)
                    continue;

                // 检查是否敌对
                if (hostileOnly && !pawn.HostileTo(context.Pawn))
                    continue;

                yield return pawn;
            }
        }

        /// <summary>
        /// 检测附近是否有动物
        /// </summary>
        private bool CheckHasNearbyAnimal(ConditionCheckContext context)
        {
            var animals = GetNearbyAnimals(context);
            int count = animals.Count();

            if (count > 0)
            {
                context.ResultDetail = $"附近有 {count} 只动物";
                return true;
            }
            return false;
        }

        /// <summary>
        /// 检测附近是否有野生动物
        /// </summary>
        private bool CheckHasNearbyWildAnimal(ConditionCheckContext context)
        {
            var animals = GetNearbyAnimals(context, wildOnly: true);
            int count = animals.Count();

            if (count > 0)
            {
                context.ResultDetail = $"附近有 {count} 只野生动物";
                return true;
            }
            return false;
        }

        /// <summary>
        /// 检测附近是否有敌对动物
        /// </summary>
        private bool CheckHasNearbyHostileAnimal(ConditionCheckContext context)
        {
            var animals = GetNearbyAnimals(context, hostileOnly: true);
            int count = animals.Count();

            if (count > 0)
            {
                context.ResultDetail = $"附近有 {count} 只敌对动物";
                return true;
            }
            return false;
        }

        /// <summary>
        /// 检测附近动物数量
        /// </summary>
        private bool CheckCountNearbyAnimals(ConditionCheckContext context)
        {
            var animals = GetNearbyAnimals(context, wildOnly: RequireWild, hostileOnly: RequireHostile);
            int count = animals.Count();

            if (count < MinCount)
                return false;

            if (MaxCount > 0 && count > MaxCount)
                return false;

            context.ResultDetail = $"附近有 {count} 只动物（范围: {MinCount}-{MaxCount}）";
            return true;
        }
    }
}
