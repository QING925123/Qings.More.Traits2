using System;
using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>旧扩展兼容入口，保留一个版本。公开查询仅反映旧配置，不影响运行时。</summary>
    [Obsolete("健康状态生命周期已统一，旧配置不再影响挂载和移除。")]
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
                    LogUtil.Warning($"无法在 SelfManagedHediffConfigDef '{defName}' 中解析类型: {typeName}");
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
}
