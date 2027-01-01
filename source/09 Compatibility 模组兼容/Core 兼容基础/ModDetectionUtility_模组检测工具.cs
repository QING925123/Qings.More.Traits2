using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using QING_Traits.CacheSystem;

namespace QING_Traits.Utilities
{
    /// <summary>
    /// 跨模组联动检测工具
    /// 提供统一的模组和DLC检测功能，支持缓存机制提升性能
    /// </summary>
    /// <remarks>
    /// 使用示例：
    /// <code>
    /// // 检测DLC
    /// if (ModDetectionUtility.IsBiotechActive) { ... }
    /// 
    /// // 检测mod
    /// if (ModDetectionUtility.IsModLoaded("OskarPotocki.VanillaSkillsExpanded")) { ... }
    /// 
    /// // 使用预定义的mod检测
    /// if (ModDetectionUtility.IsVSELoaded) { ... }
    /// </code>
    /// </remarks>
    internal static class ModDetectionUtility
    {
        #region 缓存字段

        /// <summary>
        /// 模组检测缓存
        /// Key: PackageId (小写), Value: 是否加载
        /// </summary>
        private static Dictionary<string, bool> modCache;

        /// <summary>
        /// 缓存是否已初始化
        /// </summary>
        private static bool cacheInitialized;

        /// <summary>
        /// 缓存初始化锁
        /// </summary>
        private static readonly object cacheLock = new();

        #endregion

        #region 常用DLC检测

        /// <summary>
        /// 生物技术DLC是否激活
        /// </summary>
        public static bool IsBiotechActive => ModsConfig.BiotechActive;

        /// <summary>
        /// 皇权DLC是否激活
        /// </summary>
        public static bool IsRoyaltyActive => ModsConfig.RoyaltyActive;

        /// <summary>
        /// 文化DLC是否激活
        /// </summary>
        public static bool IsIdeologyActive => ModsConfig.IdeologyActive;

        /// <summary>
        /// 异象DLC是否激活
        /// </summary>
        public static bool IsAnomalyActive => ModsConfig.AnomalyActive;

        #endregion

        #region 已有联动的Mod检测（预定义）

        /// <summary>
        /// Vanilla Skills Expanded 是否加载
        /// 用于技能遗忘速度补丁的兼容性处理
        /// </summary>
        public static bool IsVSELoaded => IsNormalizedModLoaded("oskarpotocki.vanillaskillsexpanded");

        /// <summary>
        /// Character Editor 是否加载
        /// 用于特性添加/移除时的扩展系统同步处理
        /// </summary>
        public static bool IsCharacterEditorLoaded => IsModLoaded("Void.CharacterEditor");

        #endregion

        #region 核心检测方法

        /// <summary>
        /// 检测指定PackageId的模组是否加载
        /// </summary>
        /// <param name="packageId">模组PackageId（不区分大小写）</param>
        /// <returns>如果模组已加载返回true，否则返回false</returns>
        /// <remarks>
        /// PackageId格式示例：
        /// - "OskarPotocki.VanillaSkillsExpanded"
        /// - "Void.CharacterEditor"
        /// - "brrainz.Harmony"
        /// </remarks>
        public static bool IsModLoaded(string packageId)
        {
            if (string.IsNullOrWhiteSpace(packageId))
            {
                return false;
            }

            return IsNormalizedModLoaded(NormalizePackageId(packageId));
        }

        // 固定包名可直接传规范化键，避免技能遗忘每次查询都分配小写字符串。
        // 仍走同一缓存，清空或重建后不保留旧的加载状态。
        private static bool IsNormalizedModLoaded(string normalizedId)
        {
            // 确保缓存已初始化
            EnsureCacheInitialized();

            // 从缓存中查找
            if (modCache.TryGetValue(normalizedId, out bool isLoaded))
            {
                CacheManagerImpl.Instance.RecordHit();
                return isLoaded;
            }

            CacheManagerImpl.Instance.RecordMiss();
            // 缓存中没有，进行检测并缓存结果
            bool result = DetectMod(normalizedId);
            modCache[normalizedId] = result;
            return result;
        }

        /// <summary>
        /// 检测多个模组是否全部加载
        /// </summary>
        /// <param name="packageIds">PackageId数组</param>
        /// <returns>如果所有模组都已加载返回true，否则返回false</returns>
        public static bool AreAllModsLoaded(params string[] packageIds)
        {
            if (packageIds == null || packageIds.Length == 0)
            {
                return false;
            }

            return packageIds.All(IsModLoaded);
        }

        /// <summary>
        /// 检测多个模组是否有任意一个加载
        /// </summary>
        /// <param name="packageIds">PackageId数组</param>
        /// <returns>如果有任意模组已加载返回true，否则返回false</returns>
        public static bool IsAnyModLoaded(params string[] packageIds)
        {
            if (packageIds == null || packageIds.Length == 0)
            {
                return false;
            }

            return packageIds.Any(IsModLoaded);
        }

        /// <summary>
        /// 使用原版API检测模组（不使用缓存）
        /// </summary>
        /// <param name="packageId">模组PackageId</param>
        /// <returns>如果模组已加载返回true，否则返回false</returns>
        public static bool IsModLoadedDirect(string packageId)
        {
            if (string.IsNullOrWhiteSpace(packageId))
            {
                return false;
            }

            return ModsConfig.IsActive(packageId);
        }

        #endregion

        #region 缓存管理

        /// <summary>
        /// 确保缓存已初始化
        /// </summary>
        private static void EnsureCacheInitialized()
        {
            if (cacheInitialized)
            {
                return;
            }

            lock (cacheLock)
            {
                if (cacheInitialized)
                {
                    return;
                }

                InitializeCache();
                cacheInitialized = true;
            }
        }

        /// <summary>
        /// 初始化模组缓存
        /// </summary>
        private static void InitializeCache()
        {
            modCache = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            try
            {
                // 遍历所有已加载的模组
                foreach (var mod in ModsConfig.ActiveModsInLoadOrder)
                {
                    if (mod?.PackageId != null)
                    {
                        string normalizedId = NormalizePackageId(mod.PackageId);
                        modCache[normalizedId] = true;
                    }
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"模组缓存初始化失败: {ex}");
            }
        }

        /// <summary>
        /// 清除缓存（用于模组列表变更时）
        /// </summary>
        public static void ClearCache()
        {
            lock (cacheLock)
            {
                modCache?.Clear();
                cacheInitialized = false;
            }
        }

        /// <summary>
        /// 刷新缓存
        /// </summary>
        public static void RefreshCache()
        {
            ClearCache();
            EnsureCacheInitialized();
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 标准化PackageId
        /// </summary>
        /// <param name="packageId">原始PackageId</param>
        /// <returns>标准化后的PackageId（小写，去除后缀）</returns>
        private static string NormalizePackageId(string packageId)
        {
            if (string.IsNullOrWhiteSpace(packageId))
            {
                return string.Empty;
            }

            // 转小写
            string normalized = packageId.ToLowerInvariant();

            // 去除可能的steam后缀（如 "_steam"）
            int suffixIndex = normalized.IndexOf("_steam", StringComparison.Ordinal);
            if (suffixIndex > 0)
            {
                normalized = normalized.Substring(0, suffixIndex);
            }

            return normalized;
        }

        /// <summary>
        /// 实际检测模组是否加载
        /// </summary>
        /// <param name="normalizedId">标准化后的PackageId</param>
        /// <returns>如果模组已加载返回true，否则返回false</returns>
        private static bool DetectMod(string normalizedId)
        {
            try
            {
                // 方法1：使用原版API
                if (ModsConfig.IsActive(normalizedId))
                {
                    return true;
                }

                // 方法2：遍历已加载模组列表（处理PackageId格式差异）
                foreach (var mod in ModsConfig.ActiveModsInLoadOrder)
                {
                    if (mod?.PackageId == null)
                    {
                        continue;
                    }

                    string modId = NormalizePackageId(mod.PackageId);
                    if (string.Equals(modId, normalizedId, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }

                return false;
            }
            catch (Exception ex)
            {
                LogUtil.Warning($"检测模组 {normalizedId} 时发生错误: {ex}");
                return false;
            }
        }

        #endregion

        #region ICacheManager 桥接（接入统一缓存注册中心）

        /// <summary>
        /// 内部桥接实现，将静态 ModDetectionUtility 接入统一缓存管理体系
        /// 通过反射被 CacheRegistry 自动发现并注册
        ///
        /// 继承 QingCacheManagerBase 后，统计计数、命中率公式、ResetStatistics 全部由基类提供，
        /// 这里只声明：我叫什么、有多少项、怎么清、属于哪个作用域、清理优先级多少。
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            /// <summary>
            /// 单例实例
            /// 必须是 public static，且属性类型实现 ICacheManager，才能被 CacheRegistry 反射发现。
            /// 业务代码通过 Instance.RecordHit() / Instance.RecordMiss() 打点统计。
            /// </summary>
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            /// <summary>
            /// 缓存名称（用于调试输出，全项目唯一）
            /// </summary>
            public override string CacheName => "ModDetectionUtility_模组检测缓存";

            /// <summary>
            /// 缓存项数量
            /// </summary>
            public override int ItemCount => modCache?.Count ?? 0;

            /// <summary>
            /// 作用域：模组检测结果只取决于「装了哪些模组」这个运行环境，与存档无关
            /// </summary>
            public override CacheScope Scope => CacheScope.Settings;

            /// <summary>
            /// 清理优先级：200 —— 重建成本最高（要把所有程序集重新扫一遍），所以排在最后清
            /// </summary>
            public override int ClearPriority => 200;

            /// <summary>
            /// 初始化缓存
            /// </summary>
            public override void Initialize()
            {
                EnsureCacheInitialized();
            }

            /// <summary>
            /// 清空所有缓存
            /// </summary>
            public override void Clear()
            {
                ClearCache();
            }

            /// <summary>
            /// 刷新所有缓存
            /// </summary>
            public override void Refresh()
            {
                RefreshCache();
            }
        }

        #endregion

        #region 调试工具

        /// <summary>
        /// 获取所有已加载模组的列表
        /// </summary>
        /// <returns>已加载模组的PackageId列表</returns>
        public static List<string> GetAllLoadedMods()
        {
            EnsureCacheInitialized();
            return modCache?.Keys?.ToList() ?? [];
        }

        /// <summary>
        /// 输出模组检测调试信息
        /// </summary>
        public static void LogDebugInfo()
        {
            EnsureCacheInitialized();

            LogUtil.Message("=== 模组检测工具调试信息 ===");
            LogUtil.Message($"缓存状态: {(cacheInitialized ? "已初始化" : "未初始化")}");
            LogUtil.Message($"缓存模组数量: {modCache?.Count ?? 0}");

            LogUtil.Message("DLC状态:");
            LogUtil.Message($"  - Biotech: {IsBiotechActive}");
            LogUtil.Message($"  - Royalty: {IsRoyaltyActive}");
            LogUtil.Message($"  - Ideology: {IsIdeologyActive}");
            LogUtil.Message($"  - Anomaly: {IsAnomalyActive}");

            LogUtil.Message("已联动Mod状态:");
            LogUtil.Message($"  - Vanilla Skills Expanded: {IsVSELoaded}");
            LogUtil.Message($"  - Character Editor: {IsCharacterEditorLoaded}");

            LogUtil.Message("=== 调试信息结束 ===");
        }

        #endregion
    }
}
