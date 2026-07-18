using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 太空环境心情工作器
    /// 
    /// 功能说明：
    /// 检测Pawn是否在太空/轨道环境，并在满足条件时触发心情效果。
    /// 依赖 Odyssey DLC 的太空 biome 系统。
    /// 
    /// 判断依据：
    /// 1. Odyssey DLC 已激活
    /// 2. pawn.Map?.Biome?.inVacuum == true → 在真空环境（太空）
    /// 
    /// 设计意图：
    /// 通用太空环境检测，可通过 XML 的 requiredTraits 配置哪些特性触发此心情。
    /// 不强绑定到特定特性，提供灵活的配置能力。
    /// </summary>
    public class ThoughtWorker_SpaceEnvironment : ThoughtWorker
    {
        /// <summary>
        /// 检查当前状态，判断是否应该触发太空环境心情
        /// </summary>
        /// <param name="p">要检查的殖民者</param>
        /// <returns>心情状态（激活/未激活）</returns>
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 空值检查，防止 NullReferenceException
            if (p == null)
            {
                return ThoughtState.Inactive;
            }

            // Pawn必须已生成在地图上
            if (!p.Spawned)
            {
                return ThoughtState.Inactive;
            }

            // DLC依赖检查：只有 Odyssey 激活时才生效
            // Odyssey DLC引入了重力舰和轨道栖息地系统
            if (!ModsConfig.OdysseyActive)
            {
                return ThoughtState.Inactive;
            }

            // 获取Pawn所在的地图
            Map map = p.Map;
            if (map == null)
            {
                return ThoughtState.Inactive;
            }

            // 获取地图的 biome 定义
            BiomeDef biome = map.Biome;
            if (biome == null)
            {
                return ThoughtState.Inactive;
            }

            // 判断是否在太空环境：
            // Odyssey DLC的太空biome具有 inVacuum = true 标记
            // 表示真空环境（太空/轨道栖息地）
            if (biome.inVacuum)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            // 不在太空环境，不触发心情
            return ThoughtState.Inactive;
        }
    }
}