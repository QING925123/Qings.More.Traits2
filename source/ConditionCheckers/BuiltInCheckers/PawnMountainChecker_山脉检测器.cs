using Verse;
using RimWorld;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn山脉检测器
    /// 检测地图是否有足够的山脉或角色附近是否有山脉
    /// 整合自 EnvironmentDetector_环境检测工具
    /// </summary>
    public class PawnMountainChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 检测模式
        /// </summary>
        public enum MountainCheckMode
        {
            /// <summary>
            /// 检测地图是否有足够的山脉
            /// </summary>
            MapHasMountain,

            /// <summary>
            /// 检测角色附近是否有山脉
            /// </summary>
            NearbyMountain
        }

        /// <summary>
        /// 检测模式
        /// </summary>
        public MountainCheckMode Mode { get; set; } = MountainCheckMode.NearbyMountain;

        /// <summary>
        /// 需要的山脉 tiles 数量（仅 MapHasMountain 模式有效）
        /// </summary>
        public int RequiredMountainTiles { get; set; } = 100;

        /// <summary>
        /// 检测半径（仅 NearbyMountain 模式有效）
        /// </summary>
        public int DetectionRadius { get; set; } = 5;

        public override string CheckerId => "PawnMountain";

        public override string Label => "山脉检测";

        public override string Description => "检测地图或角色附近是否有山脉";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.Map == null)
                return false;

            switch (Mode)
            {
                case MountainCheckMode.MapHasMountain:
                    return CheckMapHasMountain(context);

                case MountainCheckMode.NearbyMountain:
                    return CheckNearbyMountain(context);

                default:
                    return false;
            }
        }

        /// <summary>
        /// 检测地图是否有足够的山脉
        /// </summary>
        private bool CheckMapHasMountain(ConditionCheckContext context)
        {
            int mountainTiles = 0;
            foreach (var cell in context.Pawn.Map.AllCells)
            {
                if (context.Pawn.Map.roofGrid.RoofAt(cell) == RoofDefOf.RoofRockThick)
                {
                    mountainTiles++;
                    if (mountainTiles >= RequiredMountainTiles)
                    {
                        context.ResultDetail = $"地图山脉tiles数量: {mountainTiles}";
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// 检测角色附近是否有山脉
        /// </summary>
        private bool CheckNearbyMountain(ConditionCheckContext context)
        {
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(context.Pawn.Position, DetectionRadius, true))
            {
                if (cell.InBounds(context.Pawn.Map))
                {
                    if (context.Pawn.Map.roofGrid.RoofAt(cell) == RoofDefOf.RoofRockThick)
                    {
                        context.ResultDetail = "角色附近有山脉";
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
