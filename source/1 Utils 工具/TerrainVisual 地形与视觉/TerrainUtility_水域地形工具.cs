using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 水域深度过滤类型
    /// 用于描述某个机制应当在「哪种水深」的地形上生效
    ///
    /// 判定依据（对齐原版 TerrainDefs 定义）：
    ///   - 浅水：WaterShallowBase（可通行，pathCost 30）、WaterMovingShallow、WaterOceanShallow 等
    ///   - 深水：WaterDeepBase（**不可通行** Impassable，pathCost 300）、WaterOceanDeep 等
    /// 因此「深水」在本模组中统一以 <see cref="Traversability.Impassable"/> 作为识别特征
    /// </summary>
    public enum WaterDepthFilter
    {
        /// <summary>
        /// 任意水地形（浅水 + 深水）
        /// 注意：这是唯一能走原版 Pawn.WaterCellCost 通道的模式（该通道是 Pawn 级，无法逐格区分水深）
        /// </summary>
        AnyWater = 0,

        /// <summary>
        /// 仅浅水（可通行水域）
        /// </summary>
        ShallowOnly = 1,

        /// <summary>
        /// 仅深水（不可通行水域）
        /// </summary>
        DeepOnly = 2
    }

    /// <summary>
    /// 水域地形判定工具类
    ///
    /// 设计意图：
    ///   本项目原先在 PawnTerrainChecker、PawnSeaChecker 等多处各自维护「什么是水」的判断，
    ///   一旦某处修改规则就会造成逻辑漂移。本工具类作为**唯一水域判定源**，
    ///   供条件检测器（PawnTerrainChecker）与水面行走机制（HediffComp_QING_WaterStriding）共用。
    ///
    /// 性能说明：
    ///   所有方法均为纯函数、零堆分配，可安全用于寻路热路径。
    ///   其中 IsWater / IsDeepWater 内部会调用 TerrainDef.HasTag（字符串比较），
    ///   调用频率极高时应尽量复用同一个 TerrainDef 引用（本类方法均只查询一次）。
    /// </summary>
    internal static class QING_TerrainUtility
    {
        #region 地形判定

        /// <summary>
        /// 是否为水地形（浅水 + 深水均为 true）
        /// 等价于原版 TerrainDef.IsWater（内部为 HasTag("Water")）
        /// </summary>
        public static bool IsWater(TerrainDef terrain)
        {
            return terrain != null && terrain.IsWater;
        }

        /// <summary>
        /// 是否为「深水」地形（不可通行水域）
        /// 原版 WaterDeepBase 定义为 Impassable，深水正是以「不可通行」为特征
        /// </summary>
        public static bool IsDeepWater(TerrainDef terrain)
        {
            return terrain != null
                && terrain.IsWater
                && terrain.passability == Traversability.Impassable;
        }

        /// <summary>
        /// 是否为「浅水」地形（可通行水域）
        /// </summary>
        public static bool IsShallowWater(TerrainDef terrain)
        {
            return terrain != null
                && terrain.IsWater
                && terrain.passability != Traversability.Impassable;
        }

        /// <summary>
        /// 判断指定地形是否符合给定的水域深度过滤条件
        /// 非水地形一律返回 false
        /// </summary>
        /// <param name="terrain">待判定的地形</param>
        /// <param name="filter">水域深度过滤条件</param>
        public static bool MatchesWaterFilter(TerrainDef terrain, WaterDepthFilter filter)
        {
            if (terrain == null || !terrain.IsWater)
                return false;

            return filter switch
            {
                WaterDepthFilter.ShallowOnly => terrain.passability != Traversability.Impassable,
                WaterDepthFilter.DeepOnly => terrain.passability == Traversability.Impassable,
                // AnyWater 及未识别的枚举值：任意水域都算通过
                _ => true
            };
        }

        /// <summary>
        /// 判断地图上指定格子是否符合给定的水域深度过滤条件
        /// </summary>
        /// <param name="map">所在地图，为 null 时返回 false</param>
        /// <param name="cell">待判定的格子</param>
        /// <param name="filter">水域深度过滤条件</param>
        public static bool IsWaterAt(Map map, IntVec3 cell, WaterDepthFilter filter)
        {
            if (map == null || !cell.InBounds(map))
                return false;

            return MatchesWaterFilter(cell.GetTerrain(map), filter);
        }

        #endregion
    }
}
