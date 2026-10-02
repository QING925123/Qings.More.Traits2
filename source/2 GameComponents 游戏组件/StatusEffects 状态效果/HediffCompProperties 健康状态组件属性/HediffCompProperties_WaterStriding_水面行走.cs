using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 「水面行走」健康状态组件属性
    ///
    /// 功能：
    ///   让佩戴者在符合条件的水域上按指定代价移动，并可选免疫「湿身」心情。
    ///
    /// 实现原理（复用原版通道，不自己写寻路逻辑）：
    ///   原版 <c>Pawn.WaterCellCost</c>（int?）是官方为「水上移动」预留的通道：
    ///     Pawn.WaterCellCost → PathFinderCostTuning.For(Pawn).costWater
    ///                        → Pawn_PathFollower.GetPawnCellBaseCostOverride(Pawn, IntVec3)
    ///                        → PathGrid.CalculatedCostAt(..., baseCostOverride)
    ///   本组件通过 Harmony 注入该通道，因此天然保留原版的建筑代价、
    ///   紧急度倍率、450 上限等全部既有规则，不会像覆写返回值那样破坏寻路。
    ///
    /// ⚠ 关于「深水（不可通行水域）」：
    ///   原版寻路对深水有**三重封锁**，无法通过配置绕过：
    ///     1. PathGrid.CalculatedCostAt 在读取 baseCostOverride **之前**就 return 10000
    ///     2. PathGridJob.CellIsPassable 再次判定 pathGridDirect &gt;= 10000 则不可通行
    ///     3. PathGridJob 为 [BurstCompile] 结构体，Harmony 无法注入
    ///   唯一的深水通行途径是飞行寻路网格（PathGridDefOf.Flying），
    ///   但飞行网格会同时无视墙体、门等一切障碍，作为「水面行走」副作用过大，故不采用。
    ///   因此本组件的设计定位是「在水域上走得更快 / 不受湿身困扰」，而非「让深水可通行」。
    /// </summary>
    public class HediffCompProperties_QING_WaterStriding : HediffCompProperties
    {
        public HediffCompProperties_QING_WaterStriding()
        {
            compClass = typeof(HediffComp_QING_WaterStriding);
        }

        /// <summary>
        /// 水域格子的移动代价（数值越小走得越快）
        ///
        /// 参考原版基准：普通土地 pathCost = 13，浅水 = 30，深水 = 300
        ///   - 1  ：几乎以完全速度趟过水域（推荐，等同原版飞行/游泳单位）
        ///   - 10 ：略慢于陆地
        ///   - 0 或负数：无效配置，运行时会回退为 1 并输出警告
        /// </summary>
        public int waterCellCost = 1;

        /// <summary>
        /// 水域生效范围（AnyWater / ShallowOnly / DeepOnly）
        ///
        /// 说明：
        ///   - AnyWater   ：任意水域生效。**只有此模式能走原版 Pawn.WaterCellCost 通道**
        ///   - ShallowOnly：仅浅水生效，走逐格判定通道
        ///   - DeepOnly  ：仅深水生效。⚠ 因深水不可通行，实际只影响那些
        ///                 已通过其他方式（如飞行/传送）处于深水格子的单位
        /// </summary>
        public WaterDepthFilter waterDepthFilter = WaterDepthFilter.AnyWater;

        /// <summary>
        /// 是否免疫原版的「湿身」心情（ThoughtDefOf.SoakingWet）
        ///
        /// 语义：佩戴者在水域上移动时不会因为泡水而心情变差。
        /// 对应原版 Pawn_MindState.MindStateTickInterval 中由
        /// TerrainDef.traversedThought 自动添加的湿身记忆。
        /// </summary>
        public bool ignoreSoakingWet = true;
    }
}
