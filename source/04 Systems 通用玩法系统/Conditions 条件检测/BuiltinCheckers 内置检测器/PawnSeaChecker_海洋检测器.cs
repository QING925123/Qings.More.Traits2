using System.Collections.Generic;
using Verse;
using RimWorld;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn海洋检测器
    /// 检测地图是否有足够的海洋或角色附近是否有海洋
    /// 整合自 EnvironmentDetector_环境检测工具
    /// </summary>
    public class PawnSeaChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 检测模式
        /// </summary>
        public enum SeaCheckMode
        {
            /// <summary>
            /// 检测地图是否有足够的海洋
            /// </summary>
            MapHasSea,

            /// <summary>
            /// 检测角色附近是否有海洋
            /// </summary>
            NearbySea
        }

        /// <summary>
        /// 海洋地形定义集合
        /// </summary>
        private static readonly HashSet<TerrainDef> SeaTerrain =
        [
            TerrainDefOf.WaterMovingChestDeep,
            TerrainDefOf.WaterMovingShallow,
            TerrainDefOf.WaterOceanDeep,
            TerrainDefOf.WaterOceanShallow,
        ];

        /// <summary>
        /// 检测模式
        /// </summary>
        public SeaCheckMode Mode { get; set; } = SeaCheckMode.NearbySea;

        /// <summary>
        /// 需要的海洋 tiles 数量（仅 MapHasSea 模式有效）
        /// </summary>
        public int RequiredSeaTiles { get; set; } = 40;

        /// <summary>
        /// 检测半径（仅 NearbySea 模式有效）
        /// </summary>
        public int DetectionRadius { get; set; } = 5;

        public override string CheckerId => "PawnSea";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.Map == null)
                return false;

            return Mode switch
            {
                SeaCheckMode.MapHasSea => CheckMapHasSea(context),
                SeaCheckMode.NearbySea => CheckNearbySea(context),
                _ => false,
            };
        }

        /// <summary>
        /// 检测地图是否有足够的海洋
        /// </summary>
        private bool CheckMapHasSea(ConditionCheckContext context)
            => MapEnvironmentCache.Check(context.Pawn.Map, true, RequiredSeaTiles, ScanMap);

        private static int ScanMap(Map map, int required)
        {
            int count = 0;
            foreach (var terrain in map.terrainGrid.topGrid)
            {
                if (SeaTerrain.Contains(terrain) && ++count >= required) break;
            }
            return count;
        }

        /// <summary>
        /// 检测角色附近是否有海洋
        /// </summary>
        private bool CheckNearbySea(ConditionCheckContext context)
        {
            var map = context.Pawn.Map;
            var center = context.Pawn.Position;
            int cells = GenRadial.NumCellsInRadius(DetectionRadius);
            for (int i = 0; i < cells; i++)
            {
                IntVec3 cell = center + GenRadial.RadialPattern[i];
                if (cell.InBounds(map))
                {
                    var terrain = map.terrainGrid.TerrainAt(cell);
                    if (SeaTerrain.Contains(terrain))
                    {
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
