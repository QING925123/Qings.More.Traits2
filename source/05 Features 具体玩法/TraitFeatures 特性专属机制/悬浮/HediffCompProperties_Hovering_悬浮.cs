using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 「悬浮」健康状态组件属性
    ///
    /// 功能：
    ///   让佩戴者在**所有可通行地形**上无视地形的移动消耗，
    ///   相当于把「格子基础代价」直接顶替成配置值。
    ///
    /// 实现原理（复用原版通道，不覆写寻路结果）：
    ///   原版 <c>Pawn_PathFollower.GetPawnCellBaseCostOverride(Pawn, IntVec3)</c>
    ///   是官方为「格子基础代价覆盖」预留的通道，其返回值会被
    ///   <c>PathGrid.CalculatedCostAt(c, ..., baseCostOverride)</c> 消费：
    ///
    ///     if (baseCostOverride.HasValue) num = baseCostOverride.Value;
    ///     else if (!def.flying)          num = terrainDef.pathCost;
    ///
    ///   也就是说，注入该通道**只顶替地形 pathCost 这一项**，
    ///   下游的建筑代价、地形 tag 移速修正、积雪/沙尘、双门惩罚、
    ///   450 上限、工作紧急度倍率等规则全部原样保留。
    ///
    /// ⚠ 与 Alpha Genes 的 AG_Hover（VEF 实现）的差异：
    ///   VEF 的做法是在 <c>CostToMoveIntoCell</c> 上写 Postfix 并**直接覆写 __result**，
    ///   这会连带丢掉上述全部下游规则（悬停单位会永远以最高速移动、
    ///   无视紧急度倍率、建筑代价归零）。本组件不采用该写法。
    ///
    /// ⚠ 硬锁保留：
    ///   原版 PathGrid.CalculatedCostAt 在读取 baseCostOverride **之前**，
    ///   就会对 <c>Impassable</c> 地形（墙体 / 深水 / 山体）直接 return 10000。
    ///   因此「悬浮」不能让单位穿墙或跨过深水 —— 与 AG_Hover 的行为一致。
    /// </summary>
    public class HediffCompProperties_QING_Hovering : HediffCompProperties
    {
        public HediffCompProperties_QING_Hovering()
        {
            compClass = typeof(HediffComp_QING_Hovering);
        }

        /// <summary>
        /// 地形格子被顶替后的移动代价（数值越小走得越快）
        ///
        /// 参考原版基准：普通土地 pathCost = 13、浅水 = 30、沼泽/泥地更高
        ///   - 1  ：完全无视地形消耗（推荐，等同于「脚踏实地但不受地形拖累」）
        ///   - 13 ：与普通土地持平（只在沼泽/雪原等地形上体现收益）
        ///   - 0 或负数：无效配置，运行时会回退为 1 并输出警告
        ///     （原版 PathGrid.CalculatedCostAt 对 <= 0 的水域代价有特殊语义，故做下限保护）
        /// </summary>
        public int hoverCellCost = 1;
    }
}