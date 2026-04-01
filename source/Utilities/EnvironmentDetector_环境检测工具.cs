using RimWorld;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits.Utilities
{
    /// <summary>
    /// 环境检测工具 - 用于检测各种环境条件
    /// </summary>
    public static class EnvironmentDetector
    {
        #region 海洋检测
        
        /// <summary>
        /// 海洋地形定义集合
        /// </summary>
        public static HashSet<TerrainDef> SeaTerrain = new HashSet<TerrainDef>()
        {
            TerrainDefOf.WaterMovingChestDeep,
            TerrainDefOf.WaterMovingShallow,
            TerrainDefOf.WaterOceanDeep,
            TerrainDefOf.WaterOceanShallow,
        };

        /// <summary>
        /// 检测地图是否有足够的海洋
        /// </summary>
        /// <param name="map">要检测的地图</param>
        /// <param name="requiredTiles">需要的海洋 tiles 数量</param>
        /// <returns>是否有足够的海洋</returns>
        public static bool HasEnoughSea(Map map, int requiredTiles = 40)
        {
            if (map == null) return false;
            
            int seaTiles = 0;
            foreach (var terrain in map.terrainGrid.topGrid)
            {
                if (SeaTerrain.Contains(terrain))
                {
                    seaTiles++;
                    if (seaTiles >= requiredTiles)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// 检测角色附近是否有海洋
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <param name="radius">检测半径</param>
        /// <returns>附近是否有海洋</returns>
        public static bool HasSeaNearby(Pawn pawn, int radius = 5)
        {
            if (pawn == null || pawn.Map == null) return false;
            
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(pawn.Position, radius, true))
            {
                if (cell.InBounds(pawn.Map))
                {
                    var terrain = pawn.Map.terrainGrid.TerrainAt(cell);
                    if (SeaTerrain.Contains(terrain))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        #endregion

        #region 山脉检测

        /// <summary>
        /// 检测地图是否有足够的山脉（厚岩石屋顶）
        /// </summary>
        /// <param name="map">要检测的地图</param>
        /// <param name="requiredTiles">需要的山脉 tiles 数量</param>
        /// <returns>是否有足够的山脉</returns>
        public static bool HasEnoughMountain(Map map, int requiredTiles = 100)
        {
            if (map == null) return false;
            
            int mountainTiles = 0;
            foreach (var cell in map.AllCells)
            {
                if (map.roofGrid.RoofAt(cell) == RoofDefOf.RoofRockThick)
                {
                    mountainTiles++;
                    if (mountainTiles >= requiredTiles)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// 检测角色附近是否有山脉
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <param name="radius">检测半径</param>
        /// <returns>附近是否有山脉</returns>
        public static bool HasMountainNearby(Pawn pawn, int radius = 5)
        {
            if (pawn == null || pawn.Map == null) return false;
            
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(pawn.Position, radius, true))
            {
                if (cell.InBounds(pawn.Map))
                {
                    if (pawn.Map.roofGrid.RoofAt(cell) == RoofDefOf.RoofRockThick)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        #endregion

        #region 天气检测

        /// <summary>
        /// 检测当前是否正在下雨
        /// </summary>
        /// <param name="map">要检测的地图</param>
        /// <returns>是否正在下雨</returns>
        public static bool IsRaining(Map map)
        {
            if (map == null) return false;
            return map.weatherManager.RainRate > 0.1f;
        }

        /// <summary>
        /// 检测当前是否是晴天
        /// </summary>
        /// <param name="map">要检测的地图</param>
        /// <returns>是否是晴天</returns>
        public static bool IsClearWeather(Map map)
        {
            if (map == null) return false;
            return map.weatherManager.curWeather.defName == "Clear" || 
                   map.weatherManager.curWeather.defName == "ClearFog";
        }

        /// <summary>
        /// 检测当前是否是特定天气
        /// </summary>
        /// <param name="map">要检测的地图</param>
        /// <param name="weatherDefName">天气的 defName</param>
        /// <returns>是否是特定天气</returns>
        public static bool IsSpecificWeather(Map map, string weatherDefName)
        {
            if (map == null) return false;
            return map.weatherManager.curWeather.defName == weatherDefName;
        }

        #endregion

        #region 光照检测

        /// <summary>
        /// 检测角色当前位置是否黑暗
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <returns>是否黑暗</returns>
        public static bool IsDark(Pawn pawn)
        {
            if (pawn == null || pawn.Map == null) return false;
            // 简单的黑暗检测：根据时间判断
            int hour = GenLocalDate.HourOfDay(pawn.Map);
            return hour < 6 || hour > 18;
        }

        /// <summary>
        /// 检测角色当前位置是否明亮
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <returns>是否明亮</returns>
        public static bool IsBright(Pawn pawn)
        {
            if (pawn == null || pawn.Map == null) return false;
            return !IsDark(pawn);
        }

        #endregion

        #region 季节检测

        /// <summary>
        /// 获取当前季节
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <returns>当前季节，如果无法获取则返回 Season.Undefined</returns>
        public static Season GetCurrentSeason(Pawn pawn)
        {
            if (pawn == null || pawn.MapHeld == null) return Season.Undefined;
            return GenLocalDate.Season(pawn.MapHeld.Tile);
        }

        /// <summary>
        /// 获取地图的当前季节
        /// </summary>
        /// <param name="map">要检测的地图</param>
        /// <returns>当前季节，如果无法获取则返回 Season.Undefined</returns>
        public static Season GetCurrentSeason(Map map)
        {
            if (map == null) return Season.Undefined;
            return GenLocalDate.Season(map.Tile);
        }

        /// <summary>
        /// 检测当前是否是特定季节
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <param name="season">要检测的季节</param>
        /// <returns>是否是指定季节</returns>
        public static bool IsSpecificSeason(Pawn pawn, Season season)
        {
            return GetCurrentSeason(pawn) == season;
        }

        /// <summary>
        /// 检测当前是否是春天
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <returns>是否是春天</returns>
        public static bool IsSpring(Pawn pawn)
        {
            return IsSpecificSeason(pawn, Season.Spring);
        }

        /// <summary>
        /// 检测当前是否是夏天
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <returns>是否是夏天</returns>
        public static bool IsSummer(Pawn pawn)
        {
            return IsSpecificSeason(pawn, Season.Summer);
        }

        /// <summary>
        /// 检测当前是否是秋天
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <returns>是否是秋天</returns>
        public static bool IsFall(Pawn pawn)
        {
            return IsSpecificSeason(pawn, Season.Fall);
        }

        /// <summary>
        /// 检测当前是否是冬天
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <returns>是否是冬天</returns>
        public static bool IsWinter(Pawn pawn)
        {
            return IsSpecificSeason(pawn, Season.Winter);
        }

        /// <summary>
        /// 检测当前是否为温暖季节（春天或夏天）
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <returns>是否为温暖季节</returns>
        public static bool IsWarmSeason(Pawn pawn)
        {
            Season season = GetCurrentSeason(pawn);
            return season == Season.Spring || season == Season.Summer;
        }

        /// <summary>
        /// 检测当前是否为寒冷季节（秋天或冬天）
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <returns>是否为寒冷季节</returns>
        public static bool IsColdSeason(Pawn pawn)
        {
            Season season = GetCurrentSeason(pawn);
            return season == Season.Fall || season == Season.Winter;
        }

        /// <summary>
        /// 获取季节的中文名称
        /// </summary>
        /// <param name="season">季节枚举</param>
        /// <returns>季节的中文名称</returns>
        public static string GetSeasonLabel(Season season)
        {
            return season switch
            {
                Season.Spring => "春天",
                Season.Summer => "夏天",
                Season.Fall => "秋天",
                Season.Winter => "冬天",
                Season.Undefined => "未知",
                _ => "未知"
            };
        }

        /// <summary>
        /// 获取季节的英文标签（用于翻译键）
        /// </summary>
        /// <param name="season">季节枚举</param>
        /// <returns>季节的英文标识</returns>
        public static string GetSeasonLabelKey(Season season)
        {
            return season switch
            {
                Season.Spring => "Spring",
                Season.Summer => "Summer",
                Season.Fall => "Fall",
                Season.Winter => "Winter",
                Season.Undefined => "Undefined",
                _ => "Undefined"
            };
        }

        #endregion

        #region 殖民地条件检测

        /// <summary>
        /// 检测殖民地是否达到最小财富值
        /// </summary>
        /// <param name="map">要检测的地图</param>
        /// <param name="minWealth">最小财富值</param>
        /// <returns>是否达到最小财富值</returns>
        public static bool HasMinColonyWealth(Map map, int minWealth)
        {
            if (map == null) return false;
            return map.wealthWatcher.WealthTotal >= minWealth;
        }

        /// <summary>
        /// 检测殖民地中是否有特定特性的角色
        /// </summary>
        /// <param name="map">要检测的地图</param>
        /// <param name="traitDefName">特性的 defName</param>
        /// <returns>是否有特定特性的角色</returns>
        public static bool HasColonyTrait(Map map, string traitDefName)
        {
            if (map == null) return false;
            var traitDef = DefDatabase<TraitDef>.GetNamedSilentFail(traitDefName);
            if (traitDef == null) return false;
            
            return map.mapPawns.FreeColonistsSpawned.Any(pawn => pawn.story?.traits?.HasTrait(traitDef) ?? false);
        }

        #endregion

        #region 缓存系统

        /// <summary>
        /// 环境检测缓存
        /// </summary>
        private static Dictionary<string, CachedEnvironmentResult> environmentCache = new Dictionary<string, CachedEnvironmentResult>();

        /// <summary>
        /// 缓存的环境检测结果
        /// </summary>
        private class CachedEnvironmentResult
        {
            public bool result;
            public int lastTickChecked;
        }

        /// <summary>
        /// 使用缓存的环境检测
        /// </summary>
        /// <param name="cacheKey">缓存键</param>
        /// <param name="checkFunc">检测函数</param>
        /// <param name="cacheDurationTicks">缓存持续时间（ticks）</param>
        /// <returns>检测结果</returns>
        public static bool CachedEnvironmentCheck(string cacheKey, System.Func<bool> checkFunc, int cacheDurationTicks = 2000)
        {
            if (environmentCache.TryGetValue(cacheKey, out var cachedResult))
            {
                if (GenTicks.TicksAbs < cachedResult.lastTickChecked + cacheDurationTicks)
                {
                    return cachedResult.result;
                }
            }

            bool result = checkFunc();
            environmentCache[cacheKey] = new CachedEnvironmentResult
            {
                result = result,
                lastTickChecked = GenTicks.TicksAbs
            };
            return result;
        }

        /// <summary>
        /// 清理过期的缓存
        /// </summary>
        public static void CleanupCache()
        {
            var keysToRemove = environmentCache.Where(kv => 
                GenTicks.TicksAbs > kv.Value.lastTickChecked + 60000 // 1天过期
            ).Select(kv => kv.Key).ToList();

            foreach (var key in keysToRemove)
            {
                environmentCache.Remove(key);
            }
        }

        #endregion
    }
}
