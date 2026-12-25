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

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.Map == null)
                return false;

            return Mode switch
            {
                MountainCheckMode.MapHasMountain => CheckMapHasMountain(context),
                MountainCheckMode.NearbyMountain => CheckNearbyMountain(context),
                _ => false,
            };
        }

        /// <summary>
        /// 检测地图是否有足够的山脉
        /// </summary>
        private bool CheckMapHasMountain(ConditionCheckContext context)
            => MapEnvironmentCache.Check(context.Pawn.Map, false, RequiredMountainTiles, ScanMap);

        private static int ScanMap(Map map, int required)
        {
            int count = 0;
            foreach (var cell in map.AllCells)
            {
                if (map.roofGrid.RoofAt(cell) == RoofDefOf.RoofRockThick && ++count >= required) break;
            }
            return count;
        }

        /// <summary>
        /// 检测角色附近是否有山脉
        /// </summary>
        private bool CheckNearbyMountain(ConditionCheckContext context)
        {
            var map = context.Pawn.Map;
            var center = context.Pawn.Position;
            int cells = GenRadial.NumCellsInRadius(DetectionRadius);
            for (int i = 0; i < cells; i++)
            {
                IntVec3 cell = center + GenRadial.RadialPattern[i];
                if (cell.InBounds(map))
                {
                    if (map.roofGrid.RoofAt(cell) == RoofDefOf.RoofRockThick)
                    {
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
