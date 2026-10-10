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
        /// 缓存作用域（数据来源类型）
        /// 决定按作用域清除（CacheRegistry.ClearByScope）时是否命中本缓存
        /// </summary>
        CacheScope Scope { get; }

        /// <summary>
        /// 清理优先级：数值越小越先清除
        /// 用于让 CacheRegistry 的清理顺序确定化（语义见 QingCacheManagerBase.ClearPriority）
        /// </summary>
        int ClearPriority { get; }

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
        /// 本缓存是否产生有意义的命中 / 未命中统计
        ///
        /// 返回 false 表示这是「状态存储型」缓存：数据由业务代码写入，
        /// 读取时不存在「命中缓存」与「重算」的二选一，因此不打点，命中率也没有意义。
        /// 设置面板据此显示「状态存储」，而不是把 0% 当成真实命中率展示。
        /// </summary>
        bool TracksStatistics { get; }

        /// <summary>
        /// 重置统计数据
        /// </summary>
        void ResetStatistics();
    }
}
