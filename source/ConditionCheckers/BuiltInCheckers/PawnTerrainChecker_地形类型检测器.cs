using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 地形类型检测模式
    /// 定义地形检测的各种维度
    /// </summary>
    public enum TerrainCheckMode
    {
        /// <summary>
        /// 站在特定地形上（精确匹配）
        /// </summary>
        OnSpecificTerrain,

        /// <summary>
        /// 站在潮湿地形上（水、土壤、泥泞等）
        /// </summary>
        OnWetTerrain,

        /// <summary>
        /// 站在可燃地形上（草地、灌木等）
        /// </summary>
        OnFlammableTerrain,

        /// <summary>
        /// 站在粗糙地形上（有移速惩罚的地形）
        /// </summary>
        OnRoughTerrain,

        /// <summary>
        /// 地形肥沃度检测（用于农业相关特性）
        /// </summary>
        TerrainFertilityCheck,

        /// <summary>
        /// 站在水面上（深水区域）
        /// </summary>
        OnWater,

        /// <summary>
        /// 站在特殊地形上（如桥梁、道路等）
        /// </summary>
        OnSpecialTerrain,

        /// <summary>
        /// 站在浅水地形上（可通行水域）
        /// 注意：新枚举值一律追加在末尾，避免插入中间导致既有存档的枚举数值漂移
        /// </summary>
        OnShallowWater,

        /// <summary>
        /// 站在深水地形上（不可通行水域）
        /// </summary>
        OnDeepWater
    }

    /// <summary>
    /// Pawn地形类型检测器
    /// 检测Pawn所站立位置的地形类型和属性
    /// 参考 Geneva Checklist 的 CrimeChecker_DampCell 和 CrimeChecker_Flammable 实现
    /// 可用于特性系统（如"两栖动物" - 在水中获得加成）和环境相关苦难点
    /// </summary>
    public class PawnTerrainChecker : ConditionCheckerBase
    {
        #region 配置属性

        /// <summary>
        /// 检测模式
        /// 决定检测的具体维度
        /// </summary>
        public TerrainCheckMode Mode { get; set; } = TerrainCheckMode.OnSpecificTerrain;

        /// <summary>
        /// 目标地形Def列表（用于 OnSpecificTerrain 模式）
        /// Pawn站在其中任意一个地形上即触发检测通过
        /// </summary>
        public List<TerrainDef> TargetTerrains { get; set; }

        /// <summary>
        /// 目标地形Def名称列表（备用，优先级低于 TargetTerrains）
        /// 支持通过XML配置地形类型
        /// </summary>
        public List<string> TargetTerrainDefNames { get; set; }

        /// <summary>
        /// 最小肥沃度阈值（用于 TerrainFertilityCheck 模式）
        /// 肥沃度高于此值时触发检测通过
        /// 默认0.7表示较肥沃的土地
        /// </summary>
        public float MinFertility { get; set; } = 0.7f;

        /// <summary>
        /// 最大肥沃度阈值（用于 TerrainFertilityCheck 模式）
        /// 肥沃度低于此值时触发检测通过
        /// 默认1.0表示无上限
        /// </summary>
        public float MaxFertility { get; set; } = 1.0f;

        /// <summary>
        /// 是否检测肥沃度低于最小值（反向检测）
        /// true = 肥沃度低时通过（贫瘠土地）
        /// false = 肥沃度高时通过（肥沃土地）
        /// </summary>
        public bool CheckLowFertility { get; set; } = false;

        /// <summary>
        /// 移速惩罚阈值（用于 OnRoughTerrain 模式）
        /// 地形移速代价超过此值时视为"粗糙"
        /// 默认1.0表示任何移速惩罚都算粗糙
        /// </summary>
        public float SpeedPenaltyThreshold { get; set; } = 1.0f;

        /// <summary>
        /// 检测范围半径（格数）
        /// 0表示只检测当前位置
        /// >0表示检测周围范围内的任意格子
        /// </summary>
        public float DetectionRadius { get; set; } = 0f;

        /// <summary>
        /// 水域深度过滤条件（用于 OnWater 模式）
        ///
        /// 说明：
        ///   - OnWater 模式默认 AnyWater（任意水域），可通过此字段收窄为仅浅水 / 仅深水
        ///   - OnShallowWater / OnDeepWater 模式已明确指定水深，忽略此字段
        /// </summary>
        public WaterDepthFilter WaterFilter { get; set; } = WaterDepthFilter.AnyWater;

        #endregion

        #region 基础属性

        public override string CheckerId => "PawnTerrain_" + Mode.ToString();

        public override string Label => Mode switch
        {
            TerrainCheckMode.OnSpecificTerrain => "特定地形检测",
            TerrainCheckMode.OnWetTerrain => "潮湿地形检测",
            TerrainCheckMode.OnFlammableTerrain => "可燃地形检测",
            TerrainCheckMode.OnRoughTerrain => "粗糙地形检测",
            TerrainCheckMode.TerrainFertilityCheck => "地形肥沃度检测",
            TerrainCheckMode.OnWater => "水面地形检测",
            TerrainCheckMode.OnSpecialTerrain => "特殊地形检测",
            // 新增条目使用翻译 key，保证英文环境下能正确显示
            TerrainCheckMode.OnShallowWater => "QING_Terrain_ShallowWater".Translate(),
            TerrainCheckMode.OnDeepWater => "QING_Terrain_DeepWater".Translate(),
            _ => "地形类型检测"
        };

        public override string Description => "检测Pawn所站立位置的地形类型和属性";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        #endregion

        #region 核心检测逻辑

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn == null || context.Pawn.Map == null)
                return false;

            // 获取要检测的格子列表
            var cellsToCheck = GetCellsToCheck(context);

            if (cellsToCheck.Count == 0)
                return false;

            return Mode switch
            {
                TerrainCheckMode.OnSpecificTerrain => CheckSpecificTerrain(context, cellsToCheck),
                TerrainCheckMode.OnWetTerrain => CheckWetTerrain(context, cellsToCheck),
                TerrainCheckMode.OnFlammableTerrain => CheckFlammableTerrain(context, cellsToCheck),
                TerrainCheckMode.OnRoughTerrain => CheckRoughTerrain(context, cellsToCheck),
                TerrainCheckMode.TerrainFertilityCheck => CheckFertility(context, cellsToCheck),
                TerrainCheckMode.OnWater => CheckWater(context, cellsToCheck, WaterFilter),
                TerrainCheckMode.OnShallowWater => CheckWater(context, cellsToCheck, WaterDepthFilter.ShallowOnly),
                TerrainCheckMode.OnDeepWater => CheckWater(context, cellsToCheck, WaterDepthFilter.DeepOnly),
                TerrainCheckMode.OnSpecialTerrain => CheckSpecialTerrain(context, cellsToCheck),
                _ => false
            };
        }

        #endregion

        #region 具体检测方法

        /// <summary>
        /// 检测Pawn是否站在特定地形上
        /// </summary>
        private bool CheckSpecificTerrain(ConditionCheckContext context, List<IntVec3> cells)
        {
            List<TerrainDef> targetDefs = GetTargetTerrainDefs();
            
            if (targetDefs == null || targetDefs.Count == 0)
            {
                context.ResultDetail = "未配置目标地形";
                return false;
            }

            Map map = context.Pawn.Map;

            foreach (IntVec3 cell in cells)
            {
                TerrainDef terrain = map.terrainGrid.TerrainAt(cell);

                if (terrain != null && targetDefs.Contains(terrain))
                {
                    context.ResultDetail = $"站在目标地形上: {terrain.label}";
                    return true;
                }
            }

            context.ResultDetail = $"未站在目标地形上（目标: {string.Join(", ", targetDefs.Select(t => t.label))}）";
            return false;
        }

        /// <summary>
        /// 检测Pawn是否站在潮湿地形上
        /// 参考 Geneva Checklist 的 CrimeChecker_DampCell 实现
        /// </summary>
        private bool CheckWetTerrain(ConditionCheckContext context, List<IntVec3> cells)
        {
            Map map = context.Pawn.Map;

            foreach (IntVec3 cell in cells)
            {
                TerrainDef terrain = map.terrainGrid.TerrainAt(cell);

                if (terrain != null && (terrain.IsWater || terrain.IsSoil))
                {
                    context.ResultDetail = $"站在潮湿地形上: {terrain.label} (水位: {(terrain.IsWater ? "有水" : "土壤")})";
                    return true;
                }
            }

            context.ResultDetail = "未站在潮湿地形上";
            return false;
        }

        /// <summary>
        /// 检测Pawn是否站在可燃地形上
        /// 参考 Geneva Checklist 的 CrimeChecker_Flammable 实现
        /// </summary>
        private bool CheckFlammableTerrain(ConditionCheckContext context, List<IntVec3> cells)
        {
            Map map = context.Pawn.Map;

            foreach (IntVec3 cell in cells)
            {
                TerrainDef terrain = map.terrainGrid.TerrainAt(cell);

                if (terrain != null && terrain.Flammable())
                {
                    context.ResultDetail = $"站在可燃地形上: {terrain.label}（有火灾风险）";
                    return true;
                }
            }

            context.ResultDetail = "未站在可燃地形上";
            return false;
        }

        /// <summary>
        /// 检测Pawn是否站在粗糙地形上（有移速惩罚的地形）
        /// </summary>
        private bool CheckRoughTerrain(ConditionCheckContext context, List<IntVec3> cells)
        {
            Map map = context.Pawn.Map;

            foreach (IntVec3 cell in cells)
            {
                TerrainDef terrain = map.terrainGrid.TerrainAt(cell);

                if (terrain == null)
                    continue;

                // 获取地形的移速代价
                float pathCost = terrain.pathCost;

                // 正常地形的pathCost通常为10-15左右
                // 超过阈值则视为粗糙
                if (pathCost > SpeedPenaltyThreshold * 10f)  // 基准值调整
                {
                    context.ResultDetail = $"站在粗糙地形上: {terrain.label} (移速代价: {pathCost:F1}, 阈值: {SpeedPenaltyThreshold * 10f:F1})";
                    return true;
                }
            }

            context.ResultDetail = "未站在粗糙地形上";
            return false;
        }

        /// <summary>
        /// 检测地形的肥沃度
        /// 用于农业相关的特性或苦难点
        /// </summary>
        private bool CheckFertility(ConditionCheckContext context, List<IntVec3> cells)
        {
            Map map = context.Pawn.Map;

            float maxFertility = 0f;
            TerrainDef bestTerrain = null;

            foreach (IntVec3 cell in cells)
            {
                TerrainDef terrain = map.terrainGrid.TerrainAt(cell);
                
                if (terrain == null || terrain.fertility <= 0)
                    continue;

                float fertility = terrain.fertility;

                if (fertility > maxFertility)
                {
                    maxFertility = fertility;
                    bestTerrain = terrain;
                }
            }

            if (CheckLowFertility)
            {
                // 检测低肥沃度（贫瘠土地）
                if (maxFertility < MinFertility && maxFertility > 0)
                {
                    context.ResultDetail = $"地形肥沃度低: {maxFertility:F2} (阈值: {MinFertility:F2}), 地形: {bestTerrain?.label ?? "未知"}";
                    return true;
                }

                context.ResultDetail = $"地形肥沃度正常: {maxFertility:F2} (最低要求: {MinFertility:F2})";
                return false;
            }
            else
            {
                // 检测高肥沃度（肥沃土地）
                if (maxFertility >= MinFertility && maxFertility <= MaxFertility)
                {
                    context.ResultDetail = $"地形肥沃度符合要求: {maxFertility:F2} (范围: {MinFertility:F2}-{MaxFertility:F2}), 地形: {bestTerrain?.label ?? "未知"}";
                    return true;
                }

                context.ResultDetail = $"地形肥沃度不符合: {maxFertility:F2} (要求: {MinFertility:F2}-{MaxFertility:F2})";
                return false;
            }
        }

        /// <summary>
        /// 检测Pawn是否站在符合指定水深要求的水格上
        ///
        /// 统一经由 QING_TerrainUtility 判定，与「水面行走」等机制共用同一套水域识别规则，
        /// 避免各机制对「什么是深水」的理解出现漂移。
        /// </summary>
        /// <param name="context">检测上下文</param>
        /// <param name="cells">待检测的格子列表</param>
        /// <param name="filter">水域深度过滤条件（AnyWater / ShallowOnly / DeepOnly）</param>
        private bool CheckWater(ConditionCheckContext context, List<IntVec3> cells, WaterDepthFilter filter)
        {
            Map map = context.Pawn.Map;

            foreach (IntVec3 cell in cells)
            {
                TerrainDef terrain = map.terrainGrid.TerrainAt(cell);

                if (!QING_TerrainUtility.MatchesWaterFilter(terrain, filter))
                    continue;

                // 判定成功：补充深度描述，便于调试时确认命中的是哪一类水域
                string depthTag = QING_TerrainUtility.IsDeepWater(terrain) ? "深水" : "浅水";
                float depth = GetWaterDepth(map, cell);

                context.ResultDetail = $"站在水面上: {terrain.label} ({depthTag}, 深度: {depth:F2}m)";
                return true;
            }

            context.ResultDetail = filter switch
            {
                WaterDepthFilter.ShallowOnly => "未站在浅水上",
                WaterDepthFilter.DeepOnly => "未站在深水上",
                _ => "未站在水面上"
            };
            return false;
        }

        /// <summary>
        /// 检测Pawn是否站在特殊地形上（如桥梁、道路、人工建筑等）
        /// 特殊地形通常具有特殊的路径代价或属性
        /// </summary>
        private bool CheckSpecialTerrain(ConditionCheckContext context, List<IntVec3> cells)
        {
            Map map = context.Pawn.Map;

            foreach (IntVec3 cell in cells)
            {
                TerrainDef terrain = map.terrainGrid.TerrainAt(cell);

                if (terrain == null)
                    continue;

                // 判断是否为特殊地形的标准：
                // 1. 人造地形（bridgeFloor, road系列等）
                // 2. 具有特殊标记的地形
                // 3. 非自然生成的地形
                
                bool isSpecial = IsSpecialTerrain(terrain);

                if (isSpecial)
                {
                    context.ResultDetail = $"站在特殊地形上: {terrain.label}";
                    return true;
                }
            }

            context.ResultDetail = "未站在特殊地形上";
            return false;
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 获取要检测的格子列表
        /// 根据DetectionRadius决定是检测单个格子还是范围区域
        /// </summary>
        private List<IntVec3> GetCellsToCheck(ConditionCheckContext context)
        {
            var cells = new List<IntVec3>();

            if (DetectionRadius <= 0f)
            {
                // 只检测当前位置
                cells.Add(context.Pawn.Position);
            }
            else
            {
                // 检测周围圆形区域
                IntVec3 center = context.Pawn.Position;
                Map map = context.Pawn.Map;

                foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, (int)DetectionRadius, true))
                {
                    if (cell.InBounds(map))
                    {
                        cells.Add(cell);
                    }
                }
            }

            return cells;
        }

        /// <summary>
        /// 获取目标地形Def列表
        /// 优先使用直接引用，其次使用名称查找
        /// </summary>
        private List<TerrainDef> GetTargetTerrainDefs()
        {
            if (TargetTerrains != null && TargetTerrains.Count > 0)
                return TargetTerrains;

            if (TargetTerrainDefNames != null && TargetTerrainDefNames.Count > 0)
            {
                var defs = new List<TerrainDef>();
                foreach (string defName in TargetTerrainDefNames)
                {
                    TerrainDef def = DefDatabase<TerrainDef>.GetNamedSilentFail(defName);
                    if (def != null)
                        defs.Add(def);
                }
                return defs;
            }

            return null;
        }

        /// <summary>
        /// 获取指定位置的近似水深
        /// 基于地形的扩展信息估算
        /// </summary>
        private static float GetWaterDepth(Map map, IntVec3 cell)
        {
            TerrainDef terrain = map.terrainGrid.TerrainAt(cell);
            
            if (terrain == null)
                return 0f;

            // 常见水深估算
            return terrain.defName switch
            {
                "WaterShallow" or "WaterOceanShallow" => 0.5f,
                "WaterMovingShallow" => 0.6f,
                "WaterDeep" or "WaterOceanDeep" => 2.0f,
                "WaterMovingChestDeep" => 1.8f,
                "MarshyTerrain" => 0.3f,
                "Terrain_Mud" => 0.2f,
                _ => terrain.IsWater ? 1.0f : 0f
            };
        }

        /// <summary>
        /// 判断是否为特殊地形
        /// 特殊地形包括：人造结构、道路、桥梁、地板等
        /// </summary>
        private static bool IsSpecialTerrain(TerrainDef terrain)
        {
            if (terrain == null)
                return false;

            // 人造地形特征：defName包含特定关键词
            string defName = terrain.defName.ToLower();

            string[] specialKeywords =
            [
                "bridge",      // 桥梁
                "road",        // 道路
                "floor",       // 地板
                "tile",        // 瓷砖/铺装
                "paved",       // 铺装
                "woodfloor",   // 木地板
                "stonefloor",  // 石地板
                "carpet",      // 地毯
                "concrete",    // 混凝土
                "asphalt",     // 沥青
                "metalloor",   // 金属地板
                "platform"     // 平台
            ];

            return specialKeywords.Any(keyword => defName.Contains(keyword));
        }

        #endregion
    }
}
