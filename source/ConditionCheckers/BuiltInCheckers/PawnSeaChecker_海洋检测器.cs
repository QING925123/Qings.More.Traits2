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
        private static readonly HashSet<TerrainDef> SeaTerrain = new()
        {
            TerrainDefOf.WaterMovingChestDeep,
            TerrainDefOf.WaterMovingShallow,
            TerrainDefOf.WaterOceanDeep,
            TerrainDefOf.WaterOceanShallow,
        };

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

        public override string Label => "海洋检测";

        public override string Description => "检测地图或角色附近是否有海洋";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.Map == null)
                return false;

            switch (Mode)
            {
                case SeaCheckMode.MapHasSea:
                    return CheckMapHasSea(context);

                case SeaCheckMode.NearbySea:
                    return CheckNearbySea(context);

                default:
                    return false;
            }
        }

        /// <summary>
        /// 检测地图是否有足够的海洋
        /// </summary>
        private bool CheckMapHasSea(ConditionCheckContext context)
        {
            int seaTiles = 0;
            foreach (var terrain in context.Pawn.Map.terrainGrid.topGrid)
            {
                if (SeaTerrain.Contains(terrain))
                {
                    seaTiles++;
                    if (seaTiles >= RequiredSeaTiles)
                    {
                        context.ResultDetail = $"地图海洋tiles数量: {seaTiles}";
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// 检测角色附近是否有海洋
        /// </summary>
        private bool CheckNearbySea(ConditionCheckContext context)
        {
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(context.Pawn.Position, DetectionRadius, true))
            {
                if (cell.InBounds(context.Pawn.Map))
                {
                    var terrain = context.Pawn.Map.terrainGrid.TerrainAt(cell);
                    if (SeaTerrain.Contains(terrain))
                    {
                        context.ResultDetail = "角色附近有海洋";
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
