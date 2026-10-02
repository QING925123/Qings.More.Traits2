using System;

namespace QING_Traits.CacheSystem
{
    /// <summary>
    /// 缓存管理器统一接口
    /// 为所有缓存类提供统一的生命周期管理契约
    /// 
    /// 设计原则：
    /// 1. 所有缓存类都应实现此接口，便于统一管理
    /// 2. 静态缓存类使用显式接口实现 + 私有 Instance 属性模式
    /// 3. 不破坏现有静态调用方式，向后兼容
    /// </summary>
    public interface ICacheManager
    {
        /// <summary>
        /// 缓存名称（用于调试和日志输出）
        /// </summary>
        string CacheName { get; }

        /// <summary>
        /// 初始化缓存
        /// 通常在第一次使用时自动调用，也可手动预热
        /// </summary>
        void Initialize();

        /// <summary>
        /// 清除所有缓存数据
        /// 在世界加载/清档/设置变更时调用
        /// </summary>
        void Clear();

        /// <summary>
        /// 刷新缓存（清除后重新初始化）
        /// </summary>
        void Refresh();

        /// <summary>
        /// 缓存项数量（用于调试统计）
        /// 无法精确统计时返回 -1
        /// </summary>
        int ItemCount { get; }

        /// <summary>
        /// 缓存命中次数
        /// </summary>
        long HitCount { get; }

        /// <summary>
        /// 缓存未命中次数
        /// </summary>
        long MissCount { get; }

        /// <summary>
        /// 缓存命中率（0.0 ~ 1.0）
        /// 无访问时返回 0
        /// </summary>
        double HitRate { get; }

        /// <summary>
        /// 重置统计数据
        /// </summary>
        void ResetStatistics();
    }
}
