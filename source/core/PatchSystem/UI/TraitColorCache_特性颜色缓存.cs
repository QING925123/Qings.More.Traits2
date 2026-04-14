using RimWorld;
using Verse;
using System.Collections.Generic;
using UnityEngine;

namespace QING_Traits.PatchSystem.UI
{
    /// <summary>
    /// 特性颜色缓存 - 用于高效管理特性的颜色配置
    /// </summary>
    public static class TraitColorCache
    {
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
                Verse.Log.Warning($"[QING_Traits] 颜色缓存初始化失败: {ex.Message}");
                traitColorCache = [];
            }
        }

        /// <summary>
        /// 更新缓存
        /// </summary>
        public static void UpdateCache()
        {
            try
            {
                // 确保缓存字典已初始化
                traitColorCache ??= [];

                // 检查是否需要更新缓存
                bool canUpdate = true;
                int currentTick = 0;
                
                if (Find.TickManager != null)
                {
                    currentTick = Find.TickManager.TicksGame;
                    if (currentTick - lastCacheUpdateTick < CACHE_UPDATE_INTERVAL && cacheInitialized)
                        canUpdate = false;
                }
                else
                {
                    // 在非游戏运行状态（如设置页面），强制更新缓存
                    canUpdate = true;
                }

                if (!canUpdate)
                    return;

                // 清空缓存
                traitColorCache.Clear();

                try
                {
                    // 遍历所有特性定义，缓存颜色配置
                    foreach (var traitDef in DefDatabase<TraitDef>.AllDefs)
                    {
                        if (traitDef == null || string.IsNullOrEmpty(traitDef.defName))
                            continue;

                        // 尝试获取特性的颜色配置
                        Color color = GetTraitDefColor(traitDef);
                        if (color != Color.clear)
                        {
                            traitColorCache[traitDef.defName] = color;
                        }
                    }
                }
                catch (System.Exception ex)
                {
                    // 捕获DefDatabase不可用的异常
                    Verse.Log.Warning($"[QING_Traits] 无法访问DefDatabase: {ex.Message}");
                }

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
                Verse.Log.Warning($"[QING_Traits] 颜色缓存更新失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 获取特性的颜色
        /// </summary>
        public static Color GetTraitColor(global::RimWorld.Trait trait)
        {
            if (trait == null || trait.def == null)
                return Color.clear;

            return GetTraitDefColor(trait.def);
        }

        /// <summary>
        /// 获取特性定义的颜色
        /// </summary>
        public static Color GetTraitDefColor(TraitDef traitDef)
        {
            if (traitDef == null)
                return Color.clear;

            try
            {
                // 确保缓存字典已初始化
                traitColorCache ??= [];

                // 先尝试从缓存获取
                if (traitColorCache.TryGetValue(traitDef.defName, out Color cachedColor))
                {
                    return cachedColor;
                }

                // 从特性定义中获取颜色
                Color color = Color.clear;
                // 暂时使用默认颜色，后续可以扩展为从特性定义中获取
                // if (traitDef is QING_TraitDef qingTraitDef && qingTraitDef.colorOverride.HasValue)
                // {
                //     color = qingTraitDef.colorOverride.Value;
                // }
                // 这里可以添加其他颜色获取逻辑

                // 缓存结果
                if (color != Color.clear)
                {
                    traitColorCache[traitDef.defName] = color;
                }

                return color;
            }
            catch (System.Exception ex)
            {
                // 捕获异常，防止设置页面崩溃
                Verse.Log.Warning($"[QING_Traits] 获取特性颜色失败: {ex.Message}");
                return Color.clear;
            }
        }
    }
}