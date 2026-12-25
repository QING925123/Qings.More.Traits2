using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// Tick 分组枚举 — 控制 Worker 的周期性事件频率
    /// </summary>
    public enum TickGroup
    {
        None = 0,
        Tick = 1,
        TickRare = 2,
        TickLong = 3
    }

    /// <summary>
    /// Tick 频率控制属性 — 标记 Worker 需要哪种周期的 Tick 事件
    /// 不标记则默认 None（不接收任何 Tick 事件，节省性能）
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
    public class TraitWorkerTickAttribute(TickGroup group) : Attribute
    {
        public TickGroup Group { get; } = group;
    }

    /// <summary>
    /// 特性工作器注册中心 — QING_Traits v2.0 核心
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class TraitWorkerRegistry
    {
        private static readonly Dictionary<TraitDef, Lazy<TraitWorkerBase>> _workerMap = [];
        /// <summary>
        /// 反向索引：TraitDef → (TickGroup, Worker实例)。
        /// 分发 Tick 时直接遍历 Pawn 身上的特性查此表，复杂度从 O(全局Worker数) 降为 O(Pawn特性数)。
        /// </summary>
        private static readonly Dictionary<TraitDef, (TickGroup group, TraitWorkerBase worker)> _tickWorkerByDef = [];
        private static readonly List<(TraitDef def, Lazy<TraitWorkerBase> worker)> _tickWorkers = [];
        private static readonly List<(TraitDef def, Lazy<TraitWorkerBase> worker)> _tickRareWorkers = [];
        private static readonly List<(TraitDef def, Lazy<TraitWorkerBase> worker)> _tickLongWorkers = [];

        // ------------------------------------------------------------------
        // 「TraitDef 未加载」而被跳过注册的 Worker 名字清单。
        // 典型来源：TraitDef 带 MayRequire 条件化（例如 QING_WXZ / QING_JJSX 依赖
        // Ludeon.RimWorld.Ideology），玩家没装对应 DLC 时该 Def 根本不存在。
        // 这属于预期行为而不是配置错误，因此不再打黄字警告，只记进这份清单，
        // 由启动自检（PatchRegistry）统一汇报「跳过 N 个」。
        // ------------------------------------------------------------------
        private static readonly List<string> _skippedWorkerDefs = [];

        private static bool _initialized = false;

        // 优化：反向映射 Worker类型 → TraitDef，消除 GetTrait 中的反射
        private static readonly Dictionary<Type, TraitDef> _workerTypeToDef = [];

        // 优化：Tick Worker 列表缓存快照，避免每次调用创建新 List
        private static IReadOnlyList<(TraitDef def, TraitWorkerBase worker)> _cachedTickWorkers;
        private static IReadOnlyList<(TraitDef def, TraitWorkerBase worker)> _cachedTickRareWorkers;
        private static IReadOnlyList<(TraitDef def, TraitWorkerBase worker)> _cachedTickLongWorkers;

        static TraitWorkerRegistry()
        {
            Initialize();
        }

        private static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            ScanAndRegisterAll();

            // 本类只负责把注册结果准备好，不再自己打日志。
            // 启动自检整块（标题 + 全部条目 + 明细）由 PatchRegistry 在
            // LongEventHandler.ExecuteWhenFinished 里统一输出——那时所有补丁类的静态构造
            // 都已完成，分线通道数量才是真实值，排版也不会被夹在中间的日志撕碎。
        }

        /// <summary>
        /// 扫描所有 TraitWorkerBase 子类，查找 [TraitWorkerFor] 标记并注册
        /// 优化：合并为单次遍历，同时建立反向映射和 Tick 缓存快照
        /// </summary>
        private static void ScanAndRegisterAll()
        {
            var workerBaseType = typeof(TraitWorkerBase);
            var allSubclasses = GenTypes.AllSubclassesNonAbstract(workerBaseType);

            foreach (Type type in allSubclasses)
            {
                var attr = type.GetCustomAttribute<TraitWorkerForAttribute>();
                if (attr == null) continue;

                string defName = attr.TraitDefName;
                TraitDef traitDef = DefDatabase<TraitDef>.GetNamedSilentFail(defName);

                if (traitDef == null)
                {
                    // 特性 Def 查不到 —— 最常见且正常的原因是它带 MayRequire 条件化：
                    // 没装对应 DLC 时原版根本不会解析该 TraitDef，Worker 自然无主可依。
                    // 因此：① 不再用 Warning 打黄字（否则未装 DLC 的玩家会看到无意义的报错）；
                    //       ② 降级为 Message，只有开启「显示调试日志」开关时才输出，方便排查拼写错误；
                    //       ③ 名字记入 _skippedWorkerDefs，交给启动自检汇报总数。
                    _skippedWorkerDefs.Add(defName);
                    LogUtil.Message("TraitWorker",
                        $"Worker {type.Name} 的 TraitDef {defName} 未加载（通常缺少其 MayRequire 的 DLC），已跳过注册");
                    continue;
                }

                if (_workerMap.ContainsKey(traitDef))
                {
                    LogUtil.Warning($"[TraitWorker] 特性 {defName} 已有 Worker 注册，{type.Name} 将覆盖原有注册");
                }

                var lazyWorker = new Lazy<TraitWorkerBase>(() => CreateWorkerInstance(type), true);
                _workerMap[traitDef] = lazyWorker;

                // 优化：建立反向映射 Worker类型 → TraitDef
                _workerTypeToDef[type] = traitDef;

                var tickAttr = type.GetCustomAttribute<TraitWorkerTickAttribute>();
                TickGroup tickGroup = tickAttr?.Group ?? TickGroup.None;
                var entry = (traitDef, lazyWorker);

                // 覆盖注册时先清掉旧 Worker 的 Tick 分组，保证反向索引与分桶列表一致。
                if (_tickWorkerByDef.TryGetValue(traitDef, out var oldEntry))
                {
                    RemoveTickWorkerEntry(oldEntry.group, traitDef);
                    _tickWorkerByDef.Remove(traitDef);
                }

                switch (tickGroup)
                {
                    case TickGroup.Tick:
                        _tickWorkers.Add(entry);
                        break;
                    case TickGroup.TickRare:
                        _tickRareWorkers.Add(entry);
                        break;
                    case TickGroup.TickLong:
                        _tickLongWorkers.Add(entry);
                        break;
                }

                if (tickGroup != TickGroup.None)
                {
                    TraitWorkerBase workerInstance = lazyWorker.Value;
                    if (workerInstance != null)
                    {
                        _tickWorkerByDef[traitDef] = (tickGroup, workerInstance);
                    }
                }
            }

            // 优化：构建 Tick Worker 缓存快照，后续直接返回避免 GC 分配
            _cachedTickWorkers = _tickWorkers.Select(e => (e.def, e.worker.Value)).ToList().AsReadOnly();
            _cachedTickRareWorkers = _tickRareWorkers.Select(e => (e.def, e.worker.Value)).ToList().AsReadOnly();
            _cachedTickLongWorkers = _tickLongWorkers.Select(e => (e.def, e.worker.Value)).ToList().AsReadOnly();
        }

        private static void RemoveTickWorkerEntry(TickGroup group, TraitDef def)
        {
            switch (group)
            {
                case TickGroup.Tick:
                    _tickWorkers.RemoveAll(e => e.def == def);
                    break;
                case TickGroup.TickRare:
                    _tickRareWorkers.RemoveAll(e => e.def == def);
                    break;
                case TickGroup.TickLong:
                    _tickLongWorkers.RemoveAll(e => e.def == def);
                    break;
            }
        }

        private static TraitWorkerBase CreateWorkerInstance(Type workerType)
        {
            try
            {
                return (TraitWorkerBase)Activator.CreateInstance(workerType);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[TraitWorker] 创建 {workerType.Name} 实例失败: {ex}");
                return null;
            }
        }

        #region 公共查询接口

        /// <summary> 获取指定特性Def对应的工作器实例（延迟创建） </summary>
        public static TraitWorkerBase GetWorker(TraitDef def)
        {
            if (def == null || !_workerMap.TryGetValue(def, out var lazyWorker))
                return null;
            return lazyWorker.Value;
        }

        /// <summary> 检查指定特性Def是否有对应的工作器 </summary>
        public static bool HasWorker(TraitDef def) => def != null && _workerMap.ContainsKey(def);

        /// <summary> 获取所有已注册的特性Def列表 </summary>
        public static IEnumerable<TraitDef> AllRegisteredTraits => _workerMap.Keys;

        /// <summary> 获取已注册的工作器总数 </summary>
        public static int RegisteredCount => _workerMap.Count;

        /// <summary>
        /// 因 TraitDef 未加载（多为缺 DLC 的条件化 Def）而跳过注册的 Worker 数量。
        /// 供启动自检展示，避免信息被完全吞掉。
        /// </summary>
        public static int SkippedCount => _skippedWorkerDefs.Count;

        /// <summary> 被跳过的 TraitDef 名字清单（只读，供调试日志/自检展示） </summary>
        public static IReadOnlyList<string> SkippedWorkerDefs => _skippedWorkerDefs;

        /// <summary> Tick 分发组数量（启动自检报告直接读数，不必展开缓存快照） </summary>
        public static int TickWorkerCount => _tickWorkers.Count;

        /// <summary> TickRare 分发组数量 </summary>
        public static int TickRareWorkerCount => _tickRareWorkers.Count;

        /// <summary> TickLong 分发组数量 </summary>
        public static int TickLongWorkerCount => _tickLongWorkers.Count;

        #region Tick 快速路径（供 GameComponent 使用）

        public static bool HasAnyTickWorkers => _tickWorkers.Count > 0;
        public static bool HasAnyTickRareWorkers => _tickRareWorkers.Count > 0;
        public static bool HasAnyTickLongWorkers => _tickLongWorkers.Count > 0;

        /// <summary>
        /// 判断指定特性的任意Worker是否需要 Tick/Rare/Long 周期性分发
        /// 供事件驱动的 Ticker 判断该Pawn是否需要加入活跃集合
        /// </summary>
        public static bool TraitDefHasAnyTickWorker(TraitDef def)
        {
            return def != null && _tickWorkerByDef.ContainsKey(def);
        }

        /// <summary>
        /// 按 (特性Def, TickGroup) O(1) 取得 Worker。
        /// 分组不匹配或未注册时返回 false。
        /// </summary>
        public static bool TryGetTickWorker(TraitDef def, TickGroup group, out TraitWorkerBase worker)
        {
            if (def != null
                && _tickWorkerByDef.TryGetValue(def, out var entry)
                && entry.group == group)
            {
                worker = entry.worker;
                return worker != null;
            }

            worker = null;
            return false;
        }

        #endregion

        #endregion

        #region Tick 分发接口（供 GameComponent 调用）

        /// <summary> 获取需要 Tick 处理的所有 (TraitDef, Worker) 对（返回缓存快照） </summary>
        public static IReadOnlyList<(TraitDef def, TraitWorkerBase worker)> GetTickWorkers()
        {
            return _cachedTickWorkers;
        }

        /// <summary> 获取需要 TickRare 处理的所有 (TraitDef, Worker) 对（返回缓存快照） </summary>
        public static IReadOnlyList<(TraitDef def, TraitWorkerBase worker)> GetTickRareWorkers()
        {
            return _cachedTickRareWorkers;
        }

        /// <summary> 获取需要 TickLong 处理的所有 (TraitDef, Worker) 对（返回缓存快照） </summary>
        public static IReadOnlyList<(TraitDef def, TraitWorkerBase worker)> GetTickLongWorkers()
        {
            return _cachedTickLongWorkers;
        }

        /// <summary> 优化：通过 Worker 类型直接获取 TraitDef，消除 GetTrait 中的反射 </summary>
        public static TraitDef GetTraitDefByWorkerType(Type workerType)
        {
            _workerTypeToDef.TryGetValue(workerType, out var def);
            return def;
        }

        #endregion
    }
}
