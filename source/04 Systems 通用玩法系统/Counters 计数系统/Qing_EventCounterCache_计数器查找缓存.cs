using System.Collections.Generic;
using System.Runtime.CompilerServices;
using QING_Traits;
using QING_Traits.CacheSystem;
using Verse;

namespace QING_Traits.EventBus
{
    /// <summary>
    /// 事件计数器查找缓存 —— 把「找计数器」的复杂度从 O(hediff 数 × comp 数) 降到 O(计数器数)。
    ///
    /// 【为什么需要这层缓存】
    /// 一次计数事件原本要做这些事：
    ///   ① SafeGetHediffs().ToList()  —— 复制一份 hediff 快照（分配一个 List）
    ///   ② 遍历整份快照
    ///   ③ 每个 hediff 调一次 TryGetComp&lt;HediffComp_QING_EventCounter&gt;()
    ///      —— 而 TryGetComp 内部还要再遍历该 hediff 的 comps 列表做类型匹配
    /// 一个殖民者通常挂 10~30 个 hediff（伤口、伤疤、植入物、各类状态），
    /// 而真正要用的计数器通常只有 0~2 个。也就是说 90% 以上的遍历都是白做的。
    ///
    /// 【为什么用 ConditionalWeakTable 而不是 Dictionary】
    /// ConditionalWeakTable 的键是弱引用：Pawn 被 GC 回收时条目自动消失。
    /// 若换成 Dictionary&lt;int, List&lt;...&gt;&gt;（用 thingIDNumber 当键），
    /// 长存档里经过成百上千个殖民者/袭击者之后，表会越积越大且永远不会清理
    /// —— 那是拿内存泄漏换性能，不划算。
    ///
    /// 【三层保险（顺序即成本顺序，从便宜到贵）】
    /// 第一层 · 主动失效：计数器组件的挂载（CompPostPostAdd）与卸载（CompPostPostRemoved）
    ///                  是 hediff 集合变化的两个正式时机，两者都调用 Invalidate。
    /// 第二层 · 引用校验：缓存条目记住构建时的 HediffSet 引用与当时的 hediff 数量。
    ///                  这一层专治「读档」——Scribe 直接往 hediffs 列表里填数据，
    ///                  绕过 AddDirect/PostAdd，第一层的钩子收不到通知。
    /// 第三层 · 抽查校验：确认缓存里每个 comp 仍然挂在这个 Pawn 身上。
    ///                  计数器通常 0~2 个，这一层的成本可以忽略，
    ///                  但它能兜住「hediff 数不变而内容换了」的极端情况。
    ///
    /// 【为什么 Invalidate 是全量重建而不是增量维护】
    /// 增量维护（从列表里摘掉一个）看上去更省，但需要处理「同一个 comp 被摘两次」
    /// 「摘的时候列表正在被遍历」这类边界，代码复杂度换来的收益却极小。
    /// 全量重建的最坏情况是「每次事件之前都恰好有 hediff 增删」——
    /// 那时成本与不做缓存完全一样，不会更差；而常态下则省掉绝大部分遍历。
    /// </summary>
    internal static class Qing_EventCounterCache
    {
        /// <summary>
        /// 共享的空列表 —— 用于 Pawn 无效或身上没有任何计数器的情况。
        /// 之所以共享同一个实例，是为了让「没有计数器」这条高频路径做到零分配。
        /// 注意：调用方只读遍历，不得修改本列表。
        /// </summary>
        private static readonly List<HediffComp_QING_EventCounter> Empty = [];

        #region ICacheManager 桥接实现

        /// <summary>
        /// ICacheManager 接口实现的嵌套类
        /// 让本缓存接入 CacheRegistry 的统一清理与统计（读档 / 开新档时随其它缓存一起失效）
        /// 继承 QingCacheManagerBase：统计计数、命中率、ResetStatistics 均由基类提供
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            /// <summary>
            /// ICacheManager 单例实例（必须在嵌套类自身，供 CacheRegistry 反射发现）
            /// </summary>
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "Qing_EventCounterCache";

            /// <summary>
            /// 近似条目数：ConditionalWeakTable 不实现 IEnumerable，无法精确枚举，
            /// 这里由 Add / Remove 维护计数；Pawn 被 GC 回收时收不到回调，
            /// 所以数值只会偏大，仅作趋势参考。
            /// </summary>
            public override int ItemCount
            {
                get { lock (syncRoot) return entryCount; }
            }

            /// <summary>
            /// 作用域：GameState —— 缓存内容跟随角色的 hediff 集合，读档会换成新的 HediffSet
            /// </summary>
            public override CacheScope Scope => CacheScope.GameState;

            /// <summary>
            /// 清理优先级：105 —— 角色级轻量缓存，排在 QING_TraitCache(110) 之前
            /// </summary>
            public override int ClearPriority => 105;

            public override void Initialize()
            {
                // 懒加载，首次查询时自动构建
            }

            public override void Clear()
            {
                lock (syncRoot)
                {
                    // 【I8 勘误】原注释称「ConditionalWeakTable 没有 Clear()，那是 .NET Core 3.0+ 才有的 API」——
                    // 本工程目标框架是 net10.0（1.7 用 WaylithCLR / CoreCLR），Clear() 早已可用。
                    // 现在做「物理清空 + 纪元 +1」双保险：
                    //   · cache.Clear() 让条目立刻消失，不必等 Pawn 被 GC —— 读档瞬间内存立刻回落；
                    //   · cacheEpoch++ 兜住边角情况：清空那一刻若有外部代码已持有旧 CacheEntry 引用，
                    //     它的 epoch 与本纪元不符，IsStillValid 仍会判失效。
                    cache.Clear();
                    cacheEpoch++;
                    entryCount = 0;
                }
            }

            public override void Refresh()
            {
                Clear();
            }
        }

        #endregion

        /// <summary>
        /// 全局纪元号：Clear 时 +1，使所有既有缓存条目立即逻辑失效
        /// 保留它是因为「物理清空 + 纪元校验」比单一手段更稳（见 CacheManagerImpl.Clear() 内注释）；
        /// 不再是因为 ConditionalWeakTable 缺 Clear 方法 —— net10.0 有。
        /// </summary>
        private static int cacheEpoch = 0;

        /// <summary>
        /// 缓存条目近似计数（Add / Remove 时增减），供缓存统计面板显示
        /// </summary>
        private static int entryCount = 0;

        /// <summary>
        /// Pawn → 该 Pawn 身上的事件计数器列表。
        /// 键为弱引用，Pawn 被回收后条目自动消失，无需手动清理。
        /// </summary>
        private static readonly object syncRoot = new();
        private static readonly ConditionalWeakTable<Pawn, CacheEntry> cache = new();

        /// <summary>
        /// 取指定 Pawn 身上的全部事件计数器组件。
        ///
        /// 返回值是缓存内部持有的列表实例，**调用方只读遍历，不得增删或排序**。
        /// 遍历期间即使计数器触发了奖励并增删 hediff，也不会改动本列表
        /// （这正是原实现先 ToList() 快照的原因，此处由缓存天然满足）。
        /// </summary>
        /// <param name="pawn">要查询的殖民者，允许为 null</param>
        internal static List<HediffComp_QING_EventCounter> GetCounters(Pawn pawn)
        {
            lock (syncRoot)
            {
                // 防御性空值检查：Pawn 可能已死亡/被销毁，或健康状态尚未初始化
                if (pawn?.health?.hediffSet == null)
                    return Empty;

                HediffSet set = pawn.health.hediffSet;

                // 命中且三层校验全过 —— 直接返回，这是常态路径
                if (cache.TryGetValue(pawn, out CacheEntry entry) && entry.IsStillValid(pawn, set))
                {
                    CacheManagerImpl.Instance.RecordHit();
                    return entry.Counters;
                }

                // 未命中或已失效：重新扫描一次
                CacheManagerImpl.Instance.RecordMiss();
                List<HediffComp_QING_EventCounter> built = Build(pawn, set);

                // 更新与失效、清空在同一把锁内，替换现有条目不增加计数。
                cache.AddOrUpdate(pawn, new CacheEntry(set, built, cacheEpoch));
                if (entry == null)
                    entryCount++;

                return built;
            }
        }

        /// <summary>
        /// 让指定 Pawn 的缓存失效，下次查询会重新扫描。
        ///
        /// 由计数器组件的 CompPostPostAdd / CompPostPostRemoved 调用，
        /// 这是 hediff 集合变化的两个正式时机。
        /// </summary>
        /// <param name="pawn">缓存所属的殖民者，允许为 null</param>
        internal static void Invalidate(Pawn pawn)
        {
            lock (syncRoot)
            {
                // Remove 返回 true 才代表真的移除了一条，避免 entryCount 误减
                if (pawn != null && cache.Remove(pawn))
                    entryCount--;
            }
        }

        /// <summary>
        /// 重新扫描一个 Pawn 身上的全部事件计数器。
        ///
        /// 判定条件与原 ApplyCounter 逐条一致：hediff 非空、组件非空、组件属性非空。
        /// 这里刻意**不**过滤 counterType —— 缓存存的是「有哪些计数器」这份客观事实，
        /// 「这次事件匹配哪个计数器」是调用方的判断，两者分离才能让同一份缓存服务所有计数器类型。
        /// </summary>
        private static List<HediffComp_QING_EventCounter> Build(Pawn pawn, HediffSet set)
        {
            List<HediffComp_QING_EventCounter> result = [];

            List<Hediff> hediffs = set.hediffs;
            if (hediffs == null)
                return result;

            // 提前取出去重后的组件类型，避免在循环里重复做类型匹配开销
            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff hediff = hediffs[i];
                if (hediff == null)
                    continue;

                HediffComp_QING_EventCounter counterComp = hediff.TryGetComp<HediffComp_QING_EventCounter>();
                if (counterComp?.Props == null)
                    continue;

                result.Add(counterComp);
            }

            return result;
        }

        /// <summary>
        /// 缓存条目 —— 数据本身 + 构建时的现场快照，用于判断是否仍然可信。
        /// </summary>
        private sealed class CacheEntry
        {
            /// <summary>构建时该 Pawn 身上的事件计数器列表</summary>
            internal readonly List<HediffComp_QING_EventCounter> Counters;

            /// <summary>构建时使用的 HediffSet 引用（读档会换新对象，引用比对即可发现）</summary>
            private readonly HediffSet ownerSet;

            /// <summary>构建时 hediff 列表的数量</summary>
            private readonly int hediffCountAtBuild;

            /// <summary>构建时的全局纪元号（Clear 会让它 +1，用于软清空）</summary>
            private readonly int epochAtBuild;

            internal CacheEntry(HediffSet set, List<HediffComp_QING_EventCounter> counters, int epoch)
            {
                ownerSet = set;
                hediffCountAtBuild = set?.hediffs?.Count ?? 0;
                epochAtBuild = epoch;
                Counters = counters;
            }

            /// <summary>
            /// 三层校验：引用是否仍是同一个 HediffSet、hediff 数量是否未变、
            /// 缓存的每个计数器是否仍挂在这个 Pawn 上。
            /// </summary>
            internal bool IsStillValid(Pawn pawn, HediffSet set)
            {
                // 第零层（软清空）：全局纪元变化说明缓存被整体清理过 —— 立即判定失效
                if (epochAtBuild != cacheEpoch)
                    return false;

                // 第二层：HediffSet 被替换（读档）或 hediff 数量变化 —— 立即判定失效
                if (!ReferenceEquals(ownerSet, set))
                    return false;

                if (hediffCountAtBuild != (set?.hediffs?.Count ?? 0))
                    return false;

                // 第三层：抽查每个计数器是否仍挂在同一个 Pawn 上
                // 数量通常是 0~2，成本可忽略；但能兜住「hediff 数不变而内容换了」的情况
                for (int i = 0; i < Counters.Count; i++)
                {
                    HediffComp_QING_EventCounter comp = Counters[i];
                    if (comp == null || comp.parent == null || !ReferenceEquals(comp.parent.pawn, pawn))
                        return false;
                }

                return true;
            }
        }
    }
}
