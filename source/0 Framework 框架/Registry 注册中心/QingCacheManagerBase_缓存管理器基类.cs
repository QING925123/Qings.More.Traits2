namespace QING_Traits.CacheSystem
{
    /// <summary>
    /// 缓存管理器基类
    ///
    /// 目的：消除 9 个桥接类里重复的样板代码（接口成员声明、命中率公式、统计复位）。
    /// 为什么是抽象基类而不是接口默认实现：
    /// 目标框架 v4.7.2（C# 7.3 语言级别）不支持 default interface members，
    /// 无法在 ICacheManager 上直接给出默认实现，只能用基类承载。
    ///
    /// 子类最小实现：CacheName、ItemCount、Clear 三个抽象成员；
    /// Scope / ClearPriority / Initialize / Refresh 按需覆盖。
    /// 参考实现见 source/3 TraitSystem 特性系统/Caches 缓存/TraitColorCache_特性颜色缓存.cs 的桥接 region。
    ///
    /// 统计口径：计数由基类实例字段持有，业务代码用 Instance.RecordHit() / RecordMiss() 打点。
    /// 本项目全程单线程（全工程无 Task.Run / new Thread / ThreadPool / Parallel 使用），
    /// 因此计数不加锁、不用 Interlocked；若将来引入多线程，此处必须改为 Interlocked。
    /// </summary>
    public abstract class QingCacheManagerBase : ICacheManager
    {
        /// <summary>命中次数（单线程计数，非线程安全）</summary>
        private long hitCount;

        /// <summary>未命中次数（单线程计数，非线程安全）</summary>
        private long missCount;

        /// <summary>
        /// 缓存名称
        /// 必须唯一 —— CacheRegistry.ClearByName 用它做匹配键。
        /// </summary>
        public abstract string CacheName { get; }

        /// <summary>
        /// 缓存项数量（用于调试统计）
        /// 无法精确统计时返回 -1（CacheRegistry 会显示为 N/A）
        /// </summary>
        public abstract int ItemCount { get; }

        /// <summary>
        /// 缓存作用域：描述数据来源，决定按作用域清除时是否命中本缓存
        /// 默认 GameState —— 依赖运行时对象的缓存最常见，也是最需要防止跨存档污染的一类
        /// </summary>
        public virtual CacheScope Scope => CacheScope.GameState;

        /// <summary>
        /// 清理优先级：数值越小越先清除
        ///
        /// 说明：本项目各缓存之间没有「A 的数据直接来自 B」的强依赖，
        /// 所以这个值不承担正确性责任（同一批清理中间没有读取窗口），
        /// 它表达的是「数据来源层级」：越接近 Def 的越先清，越贵的（需要全量重扫）越后清。
        /// 未继承本基类的实现按 int.MaxValue 处理，排在最后，避免打断既有顺序。
        /// </summary>
        public virtual int ClearPriority => 100;

        /// <summary>初始化缓存（默认空实现：多数缓存是惰性初始化，无需预热）</summary>
        public virtual void Initialize()
        {
        }

        /// <summary>清除缓存数据（必须由子类实现：基类不知道数据存在哪里）</summary>
        public abstract void Clear();

        /// <summary>刷新缓存：先清后建（默认实现适用于绝大多数字段式缓存）</summary>
        public virtual void Refresh()
        {
            Clear();
            Initialize();
        }

        /// <summary>
        /// 本缓存是否产生有意义的命中 / 未命中统计
        ///
        /// 默认 true。以下这类「状态存储型」缓存应覆写为 false：
        /// 数据由业务逻辑写入、读取时不存在「命中缓存 / 重算」二选一，
        /// 例如 BioGeneratorOutputCache（发电机当前输出值）、
        /// DeathEffectReentry（死亡效果重入标记）—— 它们只是容器，没有命中率可言。
        /// </summary>
        public virtual bool TracksStatistics => true;

        /// <summary>命中次数</summary>
        public long HitCount => hitCount;

        /// <summary>未命中次数</summary>
        public long MissCount => missCount;

        /// <summary>命中率（0.0 ~ 1.0；无访问时返回 0，避免除零产生 NaN）</summary>
        public double HitRate
        {
            get
            {
                long total = hitCount + missCount;
                return total == 0 ? 0.0 : (double)hitCount / total;
            }
        }

        /// <summary>重置统计数据（读档 / 开新档时由 CacheRegistry 调用）</summary>
        public void ResetStatistics()
        {
            hitCount = 0;
            missCount = 0;
        }

        /// <summary>记录一次命中（业务代码在「缓存生效」的分支调用）</summary>
        public void RecordHit()
        {
            hitCount++;
        }

        /// <summary>记录一次未命中（业务代码在「缓存无效、需要重算」的分支调用）</summary>
        public void RecordMiss()
        {
            missCount++;
        }
    }
}
