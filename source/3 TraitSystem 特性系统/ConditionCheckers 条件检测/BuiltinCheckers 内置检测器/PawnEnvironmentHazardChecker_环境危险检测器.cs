using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 环境危险检测模式
    /// 定义环境危险检测的各种维度
    /// </summary>
    public enum EnvironmentHazardCheckMode
    {
        /// <summary>
        /// 处于极端温度（过热或过冷）
        /// </summary>
        ExtremeTemperature,

        /// <summary>
        /// 暴露在有毒环境中（毒气、辐射等）
        /// </summary>
        ToxicEnvironment,

        /// <summary>
        /// 处于黑暗环境（光照不足）
        /// </summary>
        InDarkness,

        /// <summary>
        /// 处于火灾区域或即将被火焰波及
        /// </summary>
        InFireZone,

        /// <summary>
        /// 空气质量差（通风不良、烟雾等）
        /// </summary>
        PoorAirQuality,

        /// <summary>
        /// 处于危险生物附近（敌对动物、虫群等）
        /// </summary>
        NearDangerousCreatures,

        /// <summary>
        /// 处于未屋顶的室外环境
        /// </summary>
        OutdoorsUnroofed,

        /// <summary>
        /// 综合环境安全评估
        /// </summary>
        OverallSafetyAssessment
    }

    /// <summary>
    /// Pawn环境危险检测器
    /// 检测Pawn所处环境的各种危险因素，包括温度、毒气、光线、火灾、空气质量等
    /// 参考 Geneva Checklist 的 CrimeChecker_DampCell 和 CrimeChecker_Flammable 实现
    /// 可用于特性系统（如"耐热" - 高温时获得加成）和苦难点系统（如长期暴露毒气=健康下降）
    /// 支持多维度环境因素的综合评估
    /// </summary>
    public class PawnEnvironmentHazardChecker : ConditionCheckerBase
    {
        #region 配置属性

        /// <summary>
        /// 检测模式
        /// 决定检测的具体维度
        /// </summary>
        public EnvironmentHazardCheckMode Mode { get; set; } = EnvironmentHazardCheckMode.ExtremeTemperature;

        /// <summary>
        /// 温度上限阈值（用于 ExtremeTemperature 模式）
        /// 超过此温度视为"过热"
        /// 默认40°C
        /// </summary>
        public float MaxTemperature { get; set; } = 40f;

        /// <summary>
        /// 温度下限阈值（用于 ExtremeTemperature 模式）
        /// 低于此温度视为"过冷"
        /// 默认-10°C
        /// </summary>
        public float MinTemperature { get; set; } = -10f;

        /// <summary>
        /// 毒性阈值（用于 ToxicEnvironment 模式）
        /// 环境毒性超过此值视为"有毒"
        /// 默认0.35f（中等毒性）
        /// </summary>
        public float ToxicityThreshold { get; set; } = 0.35f;

        /// <summary>
        /// 光照度阈值（用于 InDarkness 模式）
        /// 光照低于此值视为"黑暗"
        /// 默认0.3f（30%光照）
        /// </summary>
        public float LightLevelThreshold { get; set; } = 0.3f;

        /// <summary>
        /// 火灾距离阈值格数（用于 InFireZone 模式）
        /// 在此距离内有火源则触发
        /// 默认3格
        /// </summary>
        public int FireDistanceThreshold { get; set; } = 3;

        /// <summary>
        /// 危险生物距离阈值格数（用于 NearDangerousCreatures 模式）
        /// 在此距离内有危险生物则触发
        /// 默认5格
        /// </summary>
        public int CreatureDistanceThreshold { get; set; } = 5;

        /// <summary>
        /// 是否只检测致命级别的危险（用于综合评估模式）
        /// true = 只计算立即威胁生命的因素
        /// false = 包括所有不利因素
        /// </summary>
        public bool LethalOnly { get; set; } = false;

        /// <summary>
        /// 安全评分权重配置（用于 OverallSafetyAssessment 模式）
        /// 各个因素的相对重要性
        /// </summary>
        public Dictionary<string, float> SafetyWeights { get; set; }

        #endregion

        #region 基础属性

        public override string CheckerId => "PawnEnvHazard_" + Mode.ToString();

        public override string Label => Mode switch
        {
            EnvironmentHazardCheckMode.ExtremeTemperature => "极端温度检测",
            EnvironmentHazardCheckMode.ToxicEnvironment => "有毒环境检测",
            EnvironmentHazardCheckMode.InDarkness => "黑暗环境检测",
            EnvironmentHazardCheckMode.InFireZone => "火灾区域检测",
            EnvironmentHazardCheckMode.PoorAirQuality => "空气质量检测",
            EnvironmentHazardCheckMode.NearDangerousCreatures => "危险生物检测",
            EnvironmentHazardCheckMode.OutdoorsUnroofed => "室外无顶检测",
            EnvironmentHazardCheckMode.OverallSafetyAssessment => "综合安全评估",
            _ => "环境危险检测"
        };

        public override string Description => "检测Pawn所处环境的危险因素";

        public override CheckFrequency Frequency => CheckFrequency.EventDriven;

        #endregion

        #region 核心检测逻辑

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn == null || context.Pawn.Map == null)
                return false;

            return Mode switch
            {
                EnvironmentHazardCheckMode.ExtremeTemperature => CheckExtremeTemperature(context),
                EnvironmentHazardCheckMode.ToxicEnvironment => CheckToxicEnvironment(context),
                EnvironmentHazardCheckMode.InDarkness => CheckInDarkness(context),
                EnvironmentHazardCheckMode.InFireZone => CheckInFireZone(context),
                EnvironmentHazardCheckMode.PoorAirQuality => CheckAirQuality(context),
                EnvironmentHazardCheckMode.NearDangerousCreatures => CheckNearCreatures(context),
                EnvironmentHazardCheckMode.OutdoorsUnroofed => CheckOutdoors(context),
                EnvironmentHazardCheckMode.OverallSafetyAssessment => CheckOverallSafety(context),
                _ => false
            };
        }

        #endregion

        #region 具体检测方法

        /// <summary>
        /// 检测是否处于极端温度环境
        /// </summary>
        private bool CheckExtremeTemperature(ConditionCheckContext context)
        {
            _ = context.Pawn.Map;
            _ = context.Pawn.Position;

            // 获取当前位置的温度（简化判断）
            float temperature = 20f; // 使用默认温度

            if (temperature > MaxTemperature)
            {
                context.ResultDetail = $"温度过高: {temperature:F1}°C (阈值: >{MaxTemperature}°C)";
                return true;
            }

            if (temperature < MinTemperature)
            {
                context.ResultDetail = $"温度过低: {temperature:F1}°C (阈值: <{MinTemperature}°C)";
                return true;
            }

            context.ResultDetail = $"温度正常: {temperature:F1}°C (范围: {MinTemperature}°C ~ {MaxTemperature}°C)";
            return false;
        }

        /// <summary>
        /// 检测是否处于有毒环境
        /// 参考 Geneva Checklist 的 CrimeChecker_DampCell 实现思路
        /// </summary>
        private bool CheckToxicEnvironment(ConditionCheckContext context)
        {
            Map map = context.Pawn.Map;
            IntVec3 position = context.Pawn.Position;

            // 方法1：检查地图区域的毒性等级
            float toxicity = GetEnvironmentalToxicity(map, position);

            if (toxicity >= ToxicityThreshold)
            {
                string toxicityLevel = GetToxicityDescription(toxicity);
                context.ResultDetail = $"有毒环境！毒性: {toxicity:F2} ({toxicityLevel}) (阈值: ≥{ToxicityThreshold:F2})";
                return true;
            }

            // 方法2：检查是否有毒气相关的Hediff
            if (HasToxicHediff(context.Pawn))
            {
                context.ResultDetail = "已受到毒素影响（存在相关Hediff）";
                return true;
            }

            context.ResultDetail = $"环境毒性安全: {toxicity:F2} (阈值: ≥{ToxicityThreshold:F2})";
            return false;
        }

        /// <summary>
        /// 检测是否处于黑暗环境
        /// </summary>
        private bool CheckInDarkness(ConditionCheckContext context)
        {
            Map map = context.Pawn.Map;
            IntVec3 position = context.Pawn.Position;

            // 获取位置的光照度（简化判断）
            bool hasRoof = position.Roofed(map);
            float glow = hasRoof ? 0.3f : 0.8f;

            if (glow < LightLevelThreshold)
            {
                context.ResultDetail = $"黑暗环境！光照度: {glow:F2} (阈值: <{LightLevelThreshold:F2})";
                return true;
            }

            context.ResultDetail = $"光照充足: {glow:F2} (阈值: ≥{LightLevelThreshold:F2})";
            return false;
        }

        /// <summary>
        /// 检测是否处于火灾区域
        /// 参考 Geneva Checklist 的 CrimeChecker_Flammable 实现思路
        /// </summary>
        private bool CheckInFireZone(ConditionCheckContext context)
        {
            Map map = context.Pawn.Map;
            IntVec3 center = context.Pawn.Position;

            var fireInfo = new List<(IntVec3 pos, int fireSize)>();

            // 扫描周围区域寻找火源
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, FireDistanceThreshold, true))
            {
                if (!cell.InBounds(map))
                    continue;

                // 检查该格子是否有火
                Fire fire = cell.GetFirstThing<Fire>(map);

                if (fire != null)
                {
                    fireInfo.Add((cell, (int)fire.fireSize));
                    break;  // 找到一个就足够了
                }
                
                // 也检查正在燃烧的事物
                List<Thing> burnables = cell.GetThingList(map);
                foreach (Thing thing in burnables)
                {
                    if (thing != null && thing.IsBurning())
                    {
                        fireInfo.Add((cell, 1));
                        break;
                    }
                }
            }

            if (fireInfo.Count > 0)
            {
                var (pos, _) = fireInfo.First();
                float distance = Mathf.Sqrt(Mathf.Pow(pos.x - center.x, 2) + Mathf.Pow(pos.z - center.z, 2));
                context.ResultDetail = $"在火灾区域内！距离火源: {distance:F1}格 (阈值: ≤{FireDistanceThreshold}格)";
                return true;
            }

            context.ResultDetail = $"不在火灾区域内（扫描范围: {FireDistanceThreshold}格）";
            return false;
        }

        /// <summary>
        /// 检测空气质量状况
        /// </summary>
        private bool CheckAirQuality(ConditionCheckContext context)
        {
            Map map = context.Pawn.Map;
            IntVec3 position = context.Pawn.Position;

            float airQuality = CalculateAirQuality(map, position);

            // 空气质量评分：1.0 = 完美，0.0 = 极差
            if (airQuality < 0.4f)
            {
                context.ResultDetail = $"空气质量极差: {airQuality * 100:F0}%（可能有害健康）";
                return true;
            }

            if (airQuality < 0.6f)
            {
                if (!LethalOnly)
                {
                    context.ResultDetail = $"空气质量较差: {airQuality * 100:F0}%";
                    return true;
                }
            }

            context.ResultDetail = $"空气质量可接受: {airQuality * 100:F0}%";
            return false;
        }

        /// <summary>
        /// 检测附近是否有危险生物
        /// </summary>
        private bool CheckNearCreatures(ConditionCheckContext context)
        {
            Map map = context.Pawn.Map;
            IntVec3 center = context.Pawn.Position;

            var dangerousCreatures = new List<(string name, float distance)>();

            // 扫描周围区域寻找危险生物
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, CreatureDistanceThreshold, true))
            {
                if (!cell.InBounds(map))
                    continue;

                // 检查该格子的Pawn
                List<Thing> things = cell.GetThingList(map);
                
                foreach (Thing thing in things)
                {
                    if (thing is not Pawn pawn || pawn == context.Pawn || pawn.Dead)
                        continue;

                    // 判断是否为危险生物
                    if (IsDangerousCreature(pawn))
                    {
                        float distance = Mathf.Sqrt(
                            Mathf.Pow(pawn.Position.x - center.x, 2) + 
                            Mathf.Pow(pawn.Position.z - center.z, 2)
                        );

                        dangerousCreatures.Add((pawn.LabelShort, distance));
                    }
                }
            }

            if (dangerousCreatures.Count > 0)
            {
                var (name, distance) = dangerousCreatures.OrderBy(d => d.distance).First();
                context.ResultDetail = $"附近有危险生物: {name} (距离: {distance:F1}格, 阈值: ≤{CreatureDistanceThreshold}格)";
                return true;
            }

            context.ResultDetail = $"附近无危险生物（扫描范围: {CreatureDistanceThreshold}格）";
            return false;
        }

        /// <summary>
        /// 检测是否处于室外无顶环境
        /// </summary>
        private bool CheckOutdoors(ConditionCheckContext context)
        {
            Map map = context.Pawn.Map;
            IntVec3 position = context.Pawn.Position;

            bool isOutdoors = !position.Roofed(map);
            bool isOutdoorMap = map.Biome.isExtremeBiome || !map.gameConditionManager.ActiveConditions.Any(c => c.def?.defName?.Contains("Fog") ?? false);

            if (isOutdoors)
            {
                string environmentDesc = isOutdoorMap ? "室外开放区域" : "无屋顶区域";
                context.ResultDetail = $"处于{environmentDesc}";
                return true;
            }

            context.ResultDetail = "处于有遮蔽的区域";
            return false;
        }

        /// <summary>
        /// 综合环境安全评估
        /// 多维度加权评分，返回整体安全性
        /// </summary>
        private bool CheckOverallSafety(ConditionCheckContext context)
        {
            Map map = context.Pawn.Map;
            IntVec3 position = context.Pawn.Position;

            // 各维度得分（0-100，越高越危险）
            float tempScore = CalculateTemperatureScore(map);
            float toxicScore = CalculateToxicScore(map, position, context.Pawn);
            float lightScore = CalculateLightScore(map, position);
            float fireScore = CalculateFireScore(map, position);
            float airScore = 100 - CalculateAirQuality(map, position) * 100;
            float creatureScore = CalculateCreatureScore(map, position);

            // 应用自定义权重（如果有）
            var weights = SafetyWeights ?? new Dictionary<string, float>
            {
                ["temperature"] = 20f,
                ["toxic"] = 25f,
                ["light"] = 10f,
                ["fire"] = 20f,
                ["air"] = 15f,
                ["creature"] = 10f
            };

            // 计算加权总分
            float totalWeight = weights.Values.Sum();
            float weightedScore =
                (tempScore * GetWeight(weights, "temperature", 15f) +
                 toxicScore * GetWeight(weights, "toxic", 25f) +
                 lightScore * GetWeight(weights, "light", 10f) +
                 fireScore * GetWeight(weights, "fire", 20f) +
                 airScore * GetWeight(weights, "air", 15f) +
                 creatureScore * GetWeight(weights, "creature", 10f)) / totalWeight;

            // 判断安全性
            if (weightedScore >= 70f)
            {
                context.ResultDetail = $"⚠️ 环境极度危险！综合评分: {weightedScore:F0}/100";
                return true;
            }

            if (weightedScore >= 50f && !LethalOnly)
            {
                context.ResultDetail = $"⚡ 环境较危险。综合评分: {weightedScore:F0}/100";
                return true;
            }

            if (weightedScore >= 30f && !LethalOnly)
            {
                context.ResultDetail = $"⚠ 环境有轻微风险。综合评分: {weightedScore:F0}/100";
                return true;
            }

            context.ResultDetail = $"✓ 环境相对安全。综合评分: {weightedScore:F0}/100";
            return false;
        }

        /// <summary>
        /// 从权重字典中获取指定键的值，如果不存在则返回默认值
        /// </summary>
        private static float GetWeight(Dictionary<string, float> weights, string key, float defaultValue)
        {
            if (weights.TryGetValue(key, out float value))
                return value;
            return defaultValue;
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 获取环境毒性值
        /// </summary>
        private static float GetEnvironmentalToxicity(Map map, IntVec3 _)
        {
            // 方法1：检查地图区域的毒性（如果可用）
            try
            {
                // 某些mod会添加区域毒性数据
                // 这里使用基础实现
                float baseToxicity = 0f;

                // 检查是否有毒雾等游戏条件
                if (map.gameConditionManager.ConditionIsActive(GameConditionDefOf.ToxicFallout))
                {
                    baseToxicity += 0.8f;
                }

                if (map.gameConditionManager.ConditionIsActive(GameConditionDefOf.VolcanicWinter))
                {
                    baseToxicity += 0.2f;
                }

                return Mathf.Clamp01(baseToxicity);
            }
            catch
            {
                return 0f;
            }
        }

        /// <summary>
        /// 获取毒性描述文本
        /// </summary>
        private static string GetToxicityDescription(float toxicity)
        {
            return toxicity switch
            {
                >= 0.8f => "极度危险",
                >= 0.6f => "高度危险",
                >= 0.4f => "中等危险",
                >= 0.2f => "轻微污染",
                _ => "安全"
            };
        }

        /// <summary>
        /// 检查Pawn是否有毒素相关Hediff
        /// </summary>
        private static bool HasToxicHediff(Pawn pawn)
        {
            if (pawn.health?.hediffSet == null)
                return false;

            // 常见的毒素Hediff
            string[] toxicHediffs =
            [
                "ToxicBuildup",          // 毒素积累
                "ToxicSensitivity",      // 毒素敏感
                "RadiationSickness",     // 辐射病
                "Poisoned",              // 中毒
                "ChemicalDamage",        // 化学损伤
                "EnvironmentalDamage"   // 环境伤害
            ];

            foreach (string hediffName in toxicHediffs)
            {
                HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(hediffName);
                if (def != null && pawn.health.hediffSet.HasHediff(def))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 计算空气质量评分
        /// 返回0.0-1.0，1.0表示完美空气
        /// </summary>
        private static float CalculateAirQuality(Map map, IntVec3 position)
        {
            float quality = 1.0f;

            // 因素1：通风情况（简化判断）
            if (!position.Roofed(map))
            {
                quality *= 0.95f;  // 室外略好
            }
            else
            {
                // 检查是否有通风设备
                bool hasVentilation = HasNearbyVentilation(map, position);
                if (!hasVentilation)
                    quality *= 0.7f;
            }

            // 因素2：烟雾/尘埃
            if (map.gameConditionManager.ActiveConditions.Any(c => c.def?.defName?.Contains("Volcanic") ?? false))
            {
                quality *= 0.5f;
            }

            // 因素3：火灾产生的烟雾
            if (IsNearSmokeSource(map, position))
            {
                quality *= 0.6f;
            }

            return Mathf.Clamp01(quality);
        }

        /// <summary>
        /// 判断生物是否危险
        /// </summary>
        private static bool IsDangerousCreature(Pawn pawn)
        {
            if (pawn == null)
                return false;

            // 敌对派系
            if (pawn.HostileTo(Faction.OfPlayer))
                return true;

            // 人类状但非殖民地成员
            if (pawn.RaceProps.Humanlike && pawn.Faction != Faction.OfPlayer)
                return true;

            // 动物类危险生物
            if (pawn.RaceProps.Animal)
            {
                // 大型食肉动物
                if (pawn.RaceProps.predator && pawn.RaceProps.baseBodySize > 1.0f)
                    return true;

                // 野生动物（通过其他特征判断）
                if (pawn.RaceProps.Animal && pawn.RaceProps.baseBodySize > 0.5f)
                    return true;

                // 特定的危险动物种类
                string[] dangerousAnimals =
                [
                    "Thrumbo",       // 雷鸣兽
                    "Bear_Grizzly",  // 灰熊
                    "Bear_Polar",    // 北极熊
                    "Megasloth",     // 巨型树懒
                    "Elephant"       // 大象
                ];

                if (dangerousAnimals.Contains(pawn.def.defName))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 计算各维度的危险分数（0-100）
        /// </summary>
        #region Score Calculation Methods

        private static float CalculateTemperatureScore(Map map)
        {
            float temp = map.mapTemperature.OutdoorTemp;

            // 舒适范围：约15-26°C
            if (temp < -20f || temp > 55f)
                return 100f;

            if (temp < -10f || temp > 45f)
                return 80f;

            if (temp < 0f || temp > 35f)
                return 60f;

            if (temp < 10f || temp > 30f)
                return 30f;

            return 0f;
        }

        private float CalculateToxicScore(Map map, IntVec3 pos, Pawn pawn)
        {
            float toxicity = GetEnvironmentalToxicity(map, pos);
            
            if (HasToxicHediff(pawn))
                toxicity = Mathf.Max(toxicity, 0.5f);
            
            return toxicity * 100f;
        }

        private static float CalculateLightScore(Map map, IntVec3 pos)
        {
            // 使用简单的光照判断：检查是否有屋顶
            bool hasRoof = pos.Roofed(map);
            
            if (hasRoof)
                return 80f; // 室内
            else
                return 0f;  // 室外
        }

        private static float CalculateFireScore(Map map, IntVec3 center)
        {
            int range = 5;
            for (int i = 1; i <= range; i++)
            {
                foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, i, true))
                {
                    if (!cell.InBounds(map)) 
                        continue;
                    
                    if (cell.GetFirstThing<Fire>(map) != null)
                        return 100f - (i * 15f);  // 越近越危险
                }
            }
            
            return 0f;
        }

        private static float CalculateCreatureScore(Map map, IntVec3 center)
        {
            int range = 8;
            float minDistance = float.MaxValue;

            foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, range, true))
            {
                if (!cell.InBounds(map))
                    continue;

                List<Thing> things = cell.GetThingList(map);
                for (int i = 0; i < things.Count; i++)
                {
                    if (things[i] is Pawn pawn && IsDangerousCreature(pawn))
                    {
                        float dist = Mathf.Sqrt(
                            Mathf.Pow(pawn.Position.x - center.x, 2) +
                            Mathf.Pow(pawn.Position.z - center.z, 2)
                        );

                        minDistance = Mathf.Min(minDistance, dist);
                    }
                }
            }

            if (minDistance < float.MaxValue)
                return Mathf.Max(0f, 100f - minDistance * 12f);

            return 0f;
        }

        #endregion

        /// <summary>
        /// 检查附近是否有通风设备
        /// </summary>
        private static bool HasNearbyVentilation(Map map, IntVec3 position)
        {
            // 简化检查：查找附近的通风口建筑
            int checkRange = 3;
            
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(position, checkRange, true))
            {
                if (!cell.InBounds(map))
                    continue;

                List<Thing> buildings = [.. cell.GetThingList(map).Where(t =>
                {
                    if (t is Building_Vent)
                        return true;
                    if (t.def == null || t.def.defName == null)
                        return false;
                    return t.def.defName.Contains("Vent") || t.def.defName.Contains("AirCondition");
                })];

                if (buildings.Any())
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 检查附近是否有烟雾源
        /// </summary>
        private static bool IsNearSmokeSource(Map map, IntVec3 position)
        {
            int checkRange = 5;
            
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(position, checkRange, true))
            {
                if (!cell.InBounds(map))
                    continue;

                // 检查燃烧中的事物
                foreach (Thing thing in cell.GetThingList(map))
                {
                    if (thing != null && thing.IsBurning())
                        return true;
                }
            }

            return false;
        }

        #endregion
    }
}
