using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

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
    public static class ModDetectionUtility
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
        public static bool IsVSELoaded => IsModLoaded("OskarPotocki.VanillaSkillsExpanded");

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

            // 标准化PackageId（转小写）
            string normalizedId = NormalizePackageId(packageId);

            // 确保缓存已初始化
            EnsureCacheInitialized();

            // 从缓存中查找
            if (modCache.TryGetValue(normalizedId, out bool isLoaded))
            {
                return isLoaded;
            }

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
                Log.Error($"[QING_Traits] 模组缓存初始化失败: {ex.Message}");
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
                Log.Warning($"[QING_Traits] 检测模组 {normalizedId} 时发生错误: {ex.Message}");
                return false;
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

            Log.Message("[QING_Traits] === 模组检测工具调试信息 ===");
            Log.Message($"[QING_Traits] 缓存状态: {(cacheInitialized ? "已初始化" : "未初始化")}");
            Log.Message($"[QING_Traits] 缓存模组数量: {modCache?.Count ?? 0}");

            Log.Message("[QING_Traits] DLC状态:");
            Log.Message($"  - Biotech: {IsBiotechActive}");
            Log.Message($"  - Royalty: {IsRoyaltyActive}");
            Log.Message($"  - Ideology: {IsIdeologyActive}");
            Log.Message($"  - Anomaly: {IsAnomalyActive}");

            Log.Message("[QING_Traits] 已联动Mod状态:");
            Log.Message($"  - Vanilla Skills Expanded: {IsVSELoaded}");
            Log.Message($"  - Character Editor: {IsCharacterEditorLoaded}");

            Log.Message("[QING_Traits] === 调试信息结束 ===");
        }

        #endregion
    }
}
