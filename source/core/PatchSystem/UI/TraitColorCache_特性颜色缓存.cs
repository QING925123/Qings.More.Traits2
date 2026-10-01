using RimWorld;
using Verse;
using System.Collections.Generic;
using UnityEngine;
using QING_Traits.CacheSystem;

namespace QING_Traits.PatchSystem.UI
{
    /// <summary>
    /// 特性颜色缓存 - 用于高效管理特性的颜色配置
    /// </summary>
    public static class TraitColorCache
    {
        #region ICacheManager 桥接实现

        /// <summary>
        /// ICacheManager 接口实现的嵌套类
        /// 桥接静态缓存类与统一缓存管理接口
        /// </summary>
        private class CacheManagerImpl : ICacheManager
        {
            /// <summary>
            /// ICacheManager 单例实例（必须在嵌套类自身，供 CacheRegistry 反射发现）
            /// </summary>
            public static ICacheManager Instance { get; } = new CacheManagerImpl();

            public string CacheName => "TraitColorCache";

            public int ItemCount => traitColorCache?.Count ?? 0;

            public long HitCount => _hitCount;

            public long MissCount => _missCount;

            public double HitRate
            {
                get
                {
                    long total = _hitCount + _missCount;
                    return total == 0 ? 0 : (double)_hitCount / total;
                }
            }

            public void Initialize()
            {
                UpdateCache();
            }

            public void Clear()
            {
                // 替换新字典引用而非就地Clear，避免与其他线程/重入读取交错
                traitColorCache = [];
                cacheInitialized = false;
                lastCacheUpdateTick = 0;
            }

            public void Refresh()
            {
                Clear();
                UpdateCache();
            }

            public void ResetStatistics()
            {
                _hitCount = 0;
                _missCount = 0;
            }
        }

        #endregion

        #region 统计字段

        /// <summary>
        /// 缓存命中次数
        /// </summary>
        private static long _hitCount = 0;

        /// <summary>
        /// 缓存未命中次数
        /// </summary>
        private static long _missCount = 0;

        #endregion

        /// <summary>
        /// 特性颜色缓存
        /// </summary>
        private static Dictionary<string, Color> traitColorCache;

        /// <summary>
        /// 缓存是否已初始化
        /// </summary>
        private static bool cacheInitialized = false;

        /// <summary>
        /// 上一次更新缓存的游戏刻
        /// </summary>
        private static int lastCacheUpdateTick = 0;

        /// <summary>
        /// 缓存更新间隔（60刻，约1秒）
        /// </summary>
        private const int CACHE_UPDATE_INTERVAL = 60;

        /// <summary>
        /// 静态构造函数 - 确保字段正确初始化
        /// </summary>
        static TraitColorCache()
        {
            try
            {
                traitColorCache = [];
            }
            catch (System.Exception ex)
            {
                LogUtil.Warning($"[QING_Traits] 颜色缓存初始化失败: {ex.Message}");
                traitColorCache = [];
            }
        }

        /// <summary>
        /// 清除颜色缓存
        /// 当颜色设置变更时调用，确保下次访问时重新计算颜色
        /// </summary>
        public static void ClearCache()
        {
            // 替换新字典引用而非就地Clear，避免与其他线程/重入读取交错
            traitColorCache = [];
            cacheInitialized = false;
            lastCacheUpdateTick = 0;
        }

        /// <summary>
        /// 更新缓存
        /// </summary>
        public static void UpdateCache()
        {
            UpdateCache(false);
        }

        /// <summary>
        /// 更新缓存
        /// </summary>
        /// <param name="forceUpdate">是否强制更新，忽略时间间隔限制</param>
        public static void UpdateCache(bool forceUpdate)
        {
            try
            {
                // 检查是否需要更新缓存
                bool canUpdate = true;
                int currentTick = 0;
                
                if (Find.TickManager != null)
                {
                    currentTick = Find.TickManager.TicksGame;
                    if (!forceUpdate && currentTick - lastCacheUpdateTick < CACHE_UPDATE_INTERVAL && cacheInitialized)
                        canUpdate = false;
                }
                else
                {
                    // 在非游戏运行状态（如设置页面），强制更新缓存
                    canUpdate = true;
                }

                if (!canUpdate)
                    return;

                // 本地构建新的缓存字典，构建完成后再原子替换共享引用
                // 避免就地Clear+重建导致：绘制期间若发生重入/交错读取，字典状态被破坏
                var newCache = new Dictionary<string, Color>();

                try
                {
                    // 遍历所有特性定义，缓存颜色配置
                    foreach (var traitDef in DefDatabase<TraitDef>.AllDefs)
                    {
                        if (traitDef == null || string.IsNullOrEmpty(traitDef.defName))
                            continue;

                        if (traitDef.degreeDatas == null || traitDef.degreeDatas.Count == 0)
                            continue;

                        // 为每个degree缓存颜色
                        foreach (var degreeData in traitDef.degreeDatas)
                        {
                            if (degreeData == null) continue;

                            string key = $"{traitDef.defName}_{degreeData.degree}";
                            Color color = GetTraitDefColorInternal(traitDef, degreeData.degree);
                            if (color != Color.clear)
                            {
                                newCache[key] = color;
                            }
                        }
                    }
                }
                catch (System.Exception ex)
                {
                    // 捕获DefDatabase不可用的异常
                    LogUtil.Warning($"[QING_Traits] 无法访问DefDatabase: {ex.Message}");
                }

                // 原子替换共享引用（读取方捕获的旧引用不受影响）
                traitColorCache = newCache;

                // 更新缓存状态
                cacheInitialized = true;
                if (Find.TickManager != null)
                {
                    lastCacheUpdateTick = currentTick;
                }
            }
            catch (System.Exception ex)
            {
                // 捕获异常，防止设置页面崩溃
                LogUtil.Warning($"[QING_Traits] 颜色缓存更新失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 获取特性的颜色
        /// </summary>
        public static Color GetTraitColor(global::RimWorld.Trait trait)
        {
            if (trait == null || trait.def == null)
                return Color.clear;

            return GetTraitDefColor(trait.def, trait.Degree);
        }

        /// <summary>
        /// 获取特性定义的颜色（使用第一个degree的颜色）
        /// </summary>
        public static Color GetTraitDefColor(TraitDef traitDef)
        {
            if (traitDef == null)
                return Color.clear;

            int degree = traitDef.degreeDatas?.Count > 0 ? traitDef.degreeDatas[0].degree : 0;
            return GetTraitDefColor(traitDef, degree);
        }

        /// <summary>
        /// 获取特性定义指定degree的颜色
        /// </summary>
        public static Color GetTraitDefColor(TraitDef traitDef, int degree)
        {
            if (traitDef == null)
                return Color.clear;

            try
            {
                // 捕获局部引用后再读/写，避免与缓存重建（换引用）操作交错
                var cache = traitColorCache ??= [];

                string key = $"{traitDef.defName}_{degree}";

                // 先尝试从缓存获取
                if (cache.TryGetValue(key, out Color cachedColor))
                {
                    _hitCount++;
                    return cachedColor;
                }

                _missCount++;
                // 从特性定义中获取颜色
                Color color = GetTraitDefColorInternal(traitDef, degree);

                // 缓存结果（写入局部引用，若缓存已被替换则写入孤儿字典，无副作用）
                if (color != Color.clear)
                {
                    cache[key] = color;
                }

                return color;
            }
            catch (System.Exception ex)
            {
                // 捕获异常，防止设置页面崩溃
                LogUtil.Warning($"[QING_Traits] 获取特性颜色失败: {ex.Message}");
                return Color.clear;
            }
        }

        /// <summary>
        /// 内部方法：获取特性定义指定degree的颜色（不经过缓存）
        /// 优先级：用户自定义颜色 > 稀有度颜色
        /// </summary>
        private static Color GetTraitDefColorInternal(TraitDef traitDef, int degree)
        {
            if (traitDef == null)
                return Color.clear;

            string key = $"{traitDef.defName}_{degree}";

            // 优先级1：用户自定义颜色
            if (Qing_Mod.Settings != null)
            {
                var customColors = Qing_Mod.Settings.CustomTraitColors;
                if (customColors != null && customColors.TryGetValue(key, out Color customColor))
                {
                    return customColor;
                }
            }

            // 优先级2：稀有度颜色
            TraitRaritySystem.RarityType rarity = TraitRaritySystem.TraitColorLoader.GetTraitRarityType(traitDef, degree);
            if (rarity != TraitRaritySystem.RarityType.Unset)
            {
                var rarityDef = TraitRaritySystem.TraitRarityDefCache.GetRarityDef(rarity);
                if (rarityDef != null)
                {
                    return rarityDef.GetColor();
                }
            }

            return Color.clear;
        }
    }
}