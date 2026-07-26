using System;
using System.Collections.Generic;
using Verse;

namespace QING_Traits.CacheSystem
{
    /// <summary>
    /// 缓存注册中心 - 统一管理所有缓存的生命周期
    /// 
    /// 功能：
    /// 1. 自动发现并注册所有实现 ICacheManager 的缓存
    /// 2. 提供统一的 ClearAll 入口
    /// 3. 输出调试统计信息
    /// 
    /// 使用场景：
    /// - 世界加载时清除所有游戏相关缓存
    /// - 设置变更时刷新相关缓存
    /// - 调试时查看各缓存状态
    /// </summary>
    public static class CacheRegistry
    {
        #region 私有字段

        /// <summary>
        /// 已注册的缓存管理器列表
        /// </summary>
        private static readonly List<ICacheManager> registeredCaches = [];

        /// <summary>
        /// 是否已完成初始化
        /// </summary>
        private static bool initialized = false;

        /// <summary>
        /// 初始化锁（线程安全）
        /// </summary>
        private static readonly object initLock = new();

        #endregion

        #region 公共属性

        /// <summary>
        /// 已注册的缓存数量
        /// </summary>
        public static int CacheCount => registeredCaches.Count;

        #endregion

        #region 初始化与注册

        /// <summary>
        /// 确保缓存注册中心已初始化
        /// 自动发现程序集中所有实现 ICacheManager 的类并注册
        /// </summary>
        public static void EnsureInitialized()
        {
            if (initialized) return;

            lock (initLock)
            {
                if (initialized) return;

                try
                {
                    DiscoverAndRegisterCaches();
                    initialized = true;
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"[QING_CacheRegistry] 初始化失败: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// 手动注册一个缓存管理器
        /// 注意：RegisterCache 总是从 EnsureInitialized 内部调用，
        /// 因此不在此处再次调用 EnsureInitialized，避免无限递归栈溢出
        /// </summary>
        /// <param name="cache">缓存管理器实例</param>
        public static void RegisterCache(ICacheManager cache)
        {
            if (cache == null) return;

            if (!registeredCaches.Contains(cache))
            {
                registeredCaches.Add(cache);
            }
        }

        /// <summary>
        /// 自动发现并注册所有缓存
        /// 通过反射查找所有实现 ICacheManager 的类型
        /// </summary>
        private static void DiscoverAndRegisterCaches()
        {
            var assembly = typeof(CacheRegistry).Assembly;
            var cacheInterface = typeof(ICacheManager);

            foreach (var type in assembly.GetTypes())
            {
                try
                {
                    if (!cacheInterface.IsAssignableFrom(type)) continue;
                    if (type.IsInterface || type.IsAbstract) continue;
                    if (type.IsGenericTypeDefinition) continue;

                    // 优先查找静态 Instance 属性（用于静态缓存类的单例模式）
                    var instanceProp = type.GetProperty("Instance",
                        System.Reflection.BindingFlags.Static |
                        System.Reflection.BindingFlags.Public |
                        System.Reflection.BindingFlags.NonPublic);

                    if (instanceProp != null && cacheInterface.IsAssignableFrom(instanceProp.PropertyType))
                    {
                        var instance = instanceProp.GetValue(null);
                        if (instance is ICacheManager cache)
                        {
                            RegisterCache(cache);
                            continue;
                        }
                    }

                    // 否则尝试创建实例
                    if (type.GetConstructor(Type.EmptyTypes) != null)
                    {
                        var instance = Activator.CreateInstance(type);
                        if (instance is ICacheManager cache)
                        {
                            RegisterCache(cache);
                        }
                    }
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"[QING_CacheRegistry] 注册缓存 {type.Name} 失败: {ex.Message}");
                }
            }

            LogUtil.Message($"[QING_CacheRegistry] 已注册 {registeredCaches.Count} 个缓存管理器");
        }

        #endregion

        #region 统一生命周期管理

        /// <summary>
        /// 清除所有缓存
        /// 在世界加载/清档时调用
        /// </summary>
        public static void ClearAllCaches()
        {
            EnsureInitialized();

            int cleared = 0;
            foreach (var cache in registeredCaches)
            {
                try
                {
                    cache.Clear();
                    cleared++;
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"[QING_CacheRegistry] 清除缓存 {cache.CacheName} 失败: {ex.Message}");
                }
            }

            if (Qing_Mod.Settings?.ShowDebugLog == true)
            {
                LogUtil.Message($"[QING_CacheRegistry] 已清除 {cleared}/{registeredCaches.Count} 个缓存");
            }
        }

        #endregion

        #region 调试与统计

        /// <summary>
        /// 输出所有缓存的统计信息
        /// </summary>
        public static void LogCacheStatistics()
        {
            EnsureInitialized();

            LogUtil.Message("[QING_CacheRegistry] ===== 缓存统计 =====");
            LogUtil.Message($"[QING_CacheRegistry] 已注册缓存数量: {registeredCaches.Count}");

            long totalHits = 0;
            long totalMisses = 0;

            foreach (var cache in registeredCaches)
            {
                try
                {
                    int count = cache.ItemCount;
                    string countStr = count >= 0 ? count.ToString() : "N/A";
                    long hits = cache.HitCount;
                    long misses = cache.MissCount;
                    double rate = cache.HitRate;

                    totalHits += hits;
                    totalMisses += misses;

                    string rateStr = (hits + misses) > 0 ? $"{rate:P1}" : "N/A";
                    LogUtil.Message($"[QING_CacheRegistry]   {cache.CacheName}: {countStr} 项, 命中 {hits}, 未命中 {misses}, 命中率 {rateStr}");
                }
                catch (Exception ex)
                {
                    LogUtil.Message($"[QING_CacheRegistry]   {cache.CacheName}: 统计失败 ({ex.Message})");
                }
            }

            long total = totalHits + totalMisses;
            string totalRateStr = total > 0 ? $"{(double)totalHits / total:P1}" : "N/A";
            LogUtil.Message($"[QING_CacheRegistry] 总计: 命中 {totalHits}, 未命中 {totalMisses}, 总命中率 {totalRateStr}");
            LogUtil.Message("[QING_CacheRegistry] =====================");
        }

        #endregion
    }
}
