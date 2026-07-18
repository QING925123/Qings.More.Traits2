using Verse;
using RimWorld;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 太空环境检测器（Odyssey DLC联动）
    /// 
    /// 检测Pawn当前是否处于太空/轨道环境。
    /// Odyssey DLC引入的重力舰（gravship）和轨道栖息地场景使用 BiomeDef.inVacuum=true 标记太空环境。
    /// 
    /// 判断依据：
    /// 1. pawn.Map?.Biome?.inVacuum == true → 在真空环境（太空）
    /// 2. pawn.Map?.Biome?.defName == "Space" 或 "Orbit" → 在太空/轨道biome
    /// 
    /// 应用场景：
    /// - 太空适应者特性：在轨道时获得正面buff
    /// - 行星束缚者特性：在地表时获得正面buff，太空时负面
    /// - 重力舰旅者特性：随重力舰移动时触发效果
    /// </summary>
    public class PawnSpaceHabitatChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 检测模式
        /// </summary>
        public enum SpaceCheckMode
        {
            /// <summary>
            /// 检测是否在太空环境（真空/轨道）
            /// </summary>
            InSpace,

            /// <summary>
            /// 检测是否在地表环境（非太空）
            /// </summary>
            OnSurface
        }

        /// <summary>
        /// 检测模式（默认检测是否在太空）
        /// </summary>
        public SpaceCheckMode Mode { get; set; } = SpaceCheckMode.InSpace;

        /// <summary>
        /// 是否严格匹配特定biome（可选）
        /// 设置后将只匹配指定的biomeDefName，而非通用的真空判断
        /// </summary>
        public string SpecificBiomeDefName { get; set; } = null;

        public override string CheckerId => "PawnSpaceHabitat";

        public override string Label => "太空环境检测";

        public override string Description => "检测Pawn是否在太空/轨道环境（Odyssey DLC）";

        public override CheckFrequency Frequency => CheckFrequency.Custom;

        /// <summary>
        /// 自定义检测间隔：每秒检测一次（60 ticks = 1秒）
        /// 太空环境是持续状态，需要快速响应环境切换
        /// </summary>
        public override int CustomInterval => 60;

        /// <summary>
        /// 冷却时间：无冷却（持续状态检测）
        /// 太空环境切换需要即时响应，不应有延迟
        /// </summary>
        public override int CooldownTicks => 0;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            // DLC依赖检查：只有Odyssey激活时才生效
            // Odyssey DLC引入了重力舰和轨道栖息地系统
            if (!ModsConfig.OdysseyActive)
            {
                context.ResultDetail = "Odyssey DLC未激活，无法检测太空环境";
                return false;
            }

            if (context.Pawn?.Map == null)
            {
                context.ResultDetail = "Pawn不在任何地图上";
                return false;
            }

            // ✅ v3性能优化：优先使用Map级别缓存
            // 从GameComponent的缓存读取，避免每个Pawn都重复计算biome属性
            bool isInSpace;
            string biomeName;
            Map map = context.Pawn.Map;

            // 尝试从缓存读取
            bool cachedResult = GameComponent_HediffExtension.GetMapSpaceStatus(map);
            BiomeDef biome = map.Biome;

            if (biome == null)
            {
                context.ResultDetail = "地图没有biome定义";
                return false;
            }

            // 如果设置了特定biome匹配，需要精确匹配（无法用通用缓存）
            if (!string.IsNullOrEmpty(SpecificBiomeDefName))
            {
                isInSpace = biome.defName == SpecificBiomeDefName;
                biomeName = biome.defName;
            }
            else
            {
                // 通用判断：优先使用缓存结果
                isInSpace = cachedResult;
                biomeName = biome.defName;
            }

            switch (Mode)
            {
                case SpaceCheckMode.InSpace:
                    if (isInSpace)
                    {
                        context.ResultDetail = $"Pawn在太空环境（biome: {biomeName})";
                        return true;
                    }
                    context.ResultDetail = $"Pawn在地表环境（biome: {biomeName})";
                    return false;

                case SpaceCheckMode.OnSurface:
                    if (!isInSpace)
                    {
                        context.ResultDetail = $"Pawn在地表环境（biome: {biomeName})";
                        return true;
                    }
                    context.ResultDetail = $"Pawn在太空环境（biome: {biomeName})";
                    return false;

                default:
                    return false;
            }
        }

        /// <summary>
        /// 判断biome是否为太空环境
        /// Odyssey DLC的太空biome具有以下特征：
        /// 1. inVacuum = true（真空环境标记）
        /// 2. defName = "Space" 或 "Orbit"
        /// </summary>
        private bool IsSpaceBiome(BiomeDef biome)
        {
            // 如果设置了特定biome匹配，只匹配该biome
            if (!string.IsNullOrEmpty(SpecificBiomeDefName))
            {
                return biome.defName == SpecificBiomeDefName;
            }

            // 通用判断：真空环境即为太空
            if (biome.inVacuum)
            {
                return true;
            }

            // 兼容判断：检查defName是否为Space/Orbit
            string defName = biome.defName?.ToLowerInvariant();
            return defName == "space" || defName == "orbit";
        }
    }
}