using System.Collections.Generic;
using Verse;
using QING_Traits.CacheSystem;

namespace QING_Traits.TraitRaritySystem
{
    /// <summary>
    /// 稀有度定义缓存
    /// 用于快速查找各稀有度对应的TraitRarityDef
    /// </summary>
    internal static class TraitRarityDefCache
    {
        #region ICacheManager 桥接实现

        /// <summary>
        /// ICacheManager 接口实现的嵌套类
        /// 桥接静态缓存类与统一缓存管理接口
        /// 继承 QingCacheManagerBase：统计计数、命中率、ResetStatistics 均由基类提供
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            /// <summary>
            /// ICacheManager 单例实例（必须在嵌套类自身，供 CacheRegistry 反射发现）
            /// </summary>
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "TraitRarityDefCache";

            public override int ItemCount => cache?.Count ?? 0;

            /// <summary>
            /// 作用域：稀有度映射完全由 Def 派生，与具体存档无关
            /// </summary>
            public override CacheScope Scope => CacheScope.DefDerived;

            /// <summary>
            /// 清理优先级：10 —— 最底层的数据，最先清、最先重建，供其它缓存复用
            /// </summary>
            public override int ClearPriority => 10;

            public override void Initialize()
            {
                TraitRarityDefCache.Initialize();
            }

            public override void Clear()
            {
                TraitRarityDefCache.Clear();
            }

            public override void Refresh()
            {
                Clear();
                Initialize();
            }
        }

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
        /// 缓存构建时对应的语言目录名。
        /// 切换语言后原版会重新加载 Def，旧的 TraitRarityDef 引用失效（其 label 仍为旧语言），
        /// 通过对比该值触发缓存重建，保证稀有度名称跟随语言切换。
        /// </summary>
        private static string cachedLangFolder;

        /// <summary>
        /// 判断当前语言是否与缓存构建时不一致
        /// </summary>
        private static bool IsLanguageChanged()
        {
            return cachedLangFolder != LanguageDatabase.activeLanguage?.folderName;
        }

        /// <summary>
        /// 初始化缓存（会在语言变化时自动重建）
        /// </summary>
        public static void Initialize()
        {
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
            // 记录本次构建所用语言，供下次访问时对比以检测语言切换
            cachedLangFolder = LanguageDatabase.activeLanguage?.folderName;
        }

        /// <summary>
        /// 获取指定稀有度类型的定义
        /// </summary>
        /// <param name="rarity">稀有度类型</param>
        /// <returns>对应的TraitRarityDef，如果不存在则返回null</returns>
        public static TraitRarityDef GetRarityDef(RarityType rarity)
        {
            // 确保缓存已初始化（语言切换后需重建，否则仍指向旧语言 Def）
            if (!initialized || IsLanguageChanged())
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
                CacheManagerImpl.Instance.RecordHit();
                return def;
            }

            CacheManagerImpl.Instance.RecordMiss();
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
            // 确保缓存已初始化（语言切换后需重建，否则仍指向旧语言 Def）
            if (!initialized || IsLanguageChanged())
            {
                Initialize();
            }

            // 捕获局部引用，避免枚举期间被换引用影响
            var currentCache = cache;
            return currentCache != null ? currentCache.Values : [];
        }
    }
}
