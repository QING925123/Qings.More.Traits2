using RimWorld;
using System;
using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 自管理健康状态配置 Def
    /// 用于在 XML 中配置哪些组件类型被视为自管理
    /// 支持第三方 Mod 通过补丁添加自己的自管理组件
    /// 共享组件：新旧框架共同使用
    /// </summary>
    public class SelfManagedHediffConfigDef : Def
    {
        /// <summary>
        /// 自管理组件类型的完整名称列表
        /// 格式：Namespace.ClassName
        /// </summary>
        public List<string> selfManagedCompClassNames = [];

        /// <summary>
        /// 解析后的组件类型缓存
        /// </summary>
        private HashSet<Type> resolvedCompTypes;

        /// <summary>
        /// 获取所有解析后的自管理组件类型
        /// </summary>
        public HashSet<Type> GetSelfManagedCompTypes()
        {
            if (resolvedCompTypes == null)
            {
                ResolveTypes();
            }
            return resolvedCompTypes;
        }

        /// <summary>
        /// 检查指定类型是否为配置中的自管理组件
        /// </summary>
        public bool IsSelfManagedComp(Type compType)
        {
            if (compType is null) return false;
            return GetSelfManagedCompTypes().Contains(compType);
        }

        /// <summary>
        /// 解析类型名称列表为实际的 Type 对象
        /// </summary>
        private void ResolveTypes()
        {
            resolvedCompTypes = [];

            if (selfManagedCompClassNames is null) return;

            foreach (var typeName in selfManagedCompClassNames)
            {
                if (string.IsNullOrEmpty(typeName)) continue;

                // 尝试从当前程序集解析类型
                Type type = Type.GetType(typeName);

                // 如果没找到，尝试加上程序集名称
                type ??= Type.GetType($"{typeName}, QING_Traits");

                if (type is not null)
                {
                    resolvedCompTypes.Add(type);
                }
                else
                {
                    LogUtil.Warning($"[QING_Traits] 无法在 SelfManagedHediffConfigDef '{defName}' 中解析类型: {typeName}");
                }
            }
        }

        /// <summary>
        /// 清除缓存，强制重新解析
        /// </summary>
        public void ClearCache()
        {
            resolvedCompTypes = null;
        }
    }

    /// <summary>
    /// 自管理健康状态配置管理器
    /// 提供全局访问所有配置的便捷方法
    /// 共享组件：新旧框架共同使用
    /// </summary>
    public static class SelfManagedHediffConfigManager
    {
        /// <summary>
        /// 缓存所有配置中定义的自管理组件类型
        /// </summary>
        private static HashSet<Type> allSelfManagedTypes;

        /// <summary>
        /// 上次更新时间戳
        /// </summary>
        private static int lastCacheTick = -1;

        /// <summary>
        /// 缓存有效期（游戏刻）
        /// </summary>
        private const int CACHE_VALID_TICKS = 2500;

        /// <summary>
        /// 检查指定类型是否为自管理组件
        /// 优先检查接口实现，然后检查配置
        /// </summary>
        public static bool IsSelfManagedComp(Type compType)
        {
            if (compType == null) return false;

            // 优先检查接口实现
            if (typeof(ISelfManagedHediffComp).IsAssignableFrom(compType))
                return true;

            // 然后检查配置
            return GetAllSelfManagedTypes().Contains(compType);
        }

        /// <summary>
        /// 获取所有自管理组件类型（接口实现 + 配置定义）
        /// </summary>
        public static HashSet<Type> GetAllSelfManagedTypes()
        {
            // 检查缓存是否过期
            if (allSelfManagedTypes != null && 
                GenTicks.TicksGame - lastCacheTick < CACHE_VALID_TICKS)
            {
                return allSelfManagedTypes;
            }

            // 重新构建缓存
            RebuildCache();
            return allSelfManagedTypes;
        }

        /// <summary>
        /// 强制刷新缓存
        /// </summary>
        public static void RefreshCache()
        {
            RebuildCache();
        }

        /// <summary>
        /// 重建类型缓存
        /// </summary>
        private static void RebuildCache()
        {
            allSelfManagedTypes = [];

            // 收集所有配置 Def 中的类型
            var configDefs = DefDatabase<SelfManagedHediffConfigDef>.AllDefs;
            foreach (var config in configDefs)
            {
                var types = config.GetSelfManagedCompTypes();
                foreach (var type in types)
                {
                    allSelfManagedTypes.Add(type);
                }
            }

            lastCacheTick = GenTicks.TicksGame;
        }
    }
}
