using System.Collections.Generic;
using Verse;
using QING_Traits.CacheSystem;

namespace QING_Traits.TraitRaritySystem
{
    /// <summary>
    /// 稀有度定义缓存
    /// 用于快速查找各稀有度对应的TraitRarityDef
    /// </summary>
    public static class TraitRarityDefCache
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

            public string CacheName => "TraitRarityDefCache";

            public int ItemCount => cache?.Count ?? 0;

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
                TraitRarityDefCache.Initialize();
            }

            public void Clear()
            {
                TraitRarityDefCache.Clear();
            }

            public void Refresh()
            {
                Clear();
                Initialize();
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
        /// 稀有度类型到定义的映射缓存
        /// </summary>
        private static Dictionary<RarityType, TraitRarityDef> cache;

        /// <summary>
        /// 缓存是否已初始化
        /// </summary>
        private static bool initialized = false;

        /// <summary>
        /// 初始化缓存
        /// </summary>
        public static void Initialize()
        {
            if (initialized) return;

            cache = new Dictionary<RarityType, TraitRarityDef>();

            // 遍历所有TraitRarityDef，建立映射
            foreach (TraitRarityDef def in DefDatabase<TraitRarityDef>.AllDefs)
            {
                if (!cache.ContainsKey(def.rarityType))
                {
                    cache[def.rarityType] = def;
                }
            }

            initialized = true;
        }

        /// <summary>
        /// 获取指定稀有度类型的定义
        /// </summary>
        /// <param name="rarity">稀有度类型</param>
        /// <returns>对应的TraitRarityDef，如果不存在则返回null</returns>
        public static TraitRarityDef GetRarityDef(RarityType rarity)
        {
            // 确保缓存已初始化
            if (!initialized)
            {
                Initialize();
            }

            // 捕获局部引用后再读/写，避免与清空（换引用）操作交错
            var currentCache = cache;
            if (currentCache == null)
            {
                Initialize();
                currentCache = cache;
            }

            // 尝试从缓存获取
            if (currentCache.TryGetValue(rarity, out TraitRarityDef def))
            {
                _hitCount++;
                return def;
            }

            _missCount++;
            // 如果缓存中没有，尝试重新查找（可能动态添加了新的定义）
            foreach (TraitRarityDef d in DefDatabase<TraitRarityDef>.AllDefs)
            {
                if (d.rarityType == rarity)
                {
                    // 写入局部引用（若缓存已被替换则写入孤儿字典，无副作用）
                    currentCache[rarity] = d;
                    return d;
                }
            }

            return null;
        }

        /// <summary>
        /// 清除缓存（用于热重载等场景）
        /// </summary>
        public static void Clear()
        {
            // 替换新字典引用而非就地Clear，避免与其他线程/重入读取交错
            cache = [];
            initialized = false;
        }

        /// <summary>
        /// 获取所有稀有度定义
        /// </summary>
        public static IEnumerable<TraitRarityDef> GetAllRarityDefs()
        {
            // 确保缓存已初始化
            if (!initialized)
            {
                Initialize();
            }

            // 捕获局部引用，避免枚举期间被换引用影响
            var currentCache = cache;
            return currentCache != null ? currentCache.Values : [];
        }
    }
}
