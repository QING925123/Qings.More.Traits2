using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 「水面行走」运行期组件
    ///
    /// 职责：
    ///   1. 向 Harmony 补丁（<see cref="Patches.Patch_水面行走"/>) 暴露只读的生效参数
    ///   2. 对非法配置（waterCellCost &lt;= 0）做一次性回退与警告
    ///
    /// 注意：本组件**不实现** ISelfManagedHediffComp 接口。
    /// 因为寻路代价是即时读取的，一旦宿主 Hediff 被框架移除，
    /// 佩戴者就应立刻恢复正常寻路行为，无需框架额外保留生命周期。
    /// </summary>
    public class HediffComp_QING_WaterStriding : HediffComp
    {
        /// <summary>组件属性（快捷访问）</summary>
        public HediffCompProperties_QING_WaterStriding Props =>
            (HediffCompProperties_QING_WaterStriding)props;

        /// <summary>
        /// 生效的水格移动代价
        /// 保证 &gt;= 1：原版 PathGrid.CalculatedCostAt 对 0 / 负数有特殊语义
        /// （costWater &lt;= 0 时会额外叠加感知代价），故此处做下限保护
        /// </summary>
        public int WaterCellCost => Mathf.Max(1, Props.waterCellCost);

        /// <summary>水域生效范围</summary>
        public WaterDepthFilter WaterDepthFilter => Props.waterDepthFilter;

        /// <summary>是否免疫「湿身」心情</summary>
        public bool IgnoreSoakingWet => Props.ignoreSoakingWet;

        /// <summary>
        /// 是否走原版 Pawn.WaterCellCost 通道
        ///
        /// 原版 Pawn.WaterCellCost 是 **Pawn 级**属性（不分格子），
        /// 因此只有「任意水域生效」的组件才能安全注入该通道；
        /// 需要区分深浅水的配置改由逐格补丁处理。
        /// </summary>
        public bool UsesVanillaWaterCellCostChannel =>
            Props.waterDepthFilter == WaterDepthFilter.AnyWater;

        /// <summary>
        /// 组件挂载到 Hediff 后检查配置合法性
        /// </summary>
        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);

            if (Props.waterCellCost <= 0)
            {
                LogUtil.Warning(
                    "水面行走",
                    $"waterCellCost 配置为 {Props.waterCellCost}（无效值），已自动回退为 1。" +
                    $"请检查 XML 配置。宿主：{Pawn?.LabelShort ?? "未知"}");
            }
        }
    }
}
