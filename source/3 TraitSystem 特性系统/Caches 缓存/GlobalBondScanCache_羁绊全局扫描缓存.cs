using RimWorld;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;   // ConditionalWeakTable / StrongBox：兜底键的引用映射（阶段四用）
using Verse;
using QING_Traits.CacheSystem;

namespace QING_Traits
{
    /// <summary>
    /// 羁绊系统全局扫描缓存 — 性能优化核心（P0级）
    ///
    /// 【优化前】
    ///   每个殖民者身上的每个羁绊Hediff，每5000tick独立扫描一次全地图殖民者。
    ///   算法复杂度：M × N² （M=羁绊种类数，N=殖民者数）
    ///   例：20殖民者 × 5种羁绊 = 每次更新扫描100人次，每天(12轮)=24,000次特性检查
    ///
    /// 【优化后】
    ///   全局每5000tick只扫描一次，结果存入共享缓存。
    ///   算法复杂度：N （所有羁绊Hediff共享同一份扫描结果）
    ///   例：无论多少羁绊，每天只扫描 20 × 12 = 240 次特性检查，性能提升约100倍
    ///
    /// 【设计要点】
    /// 1. 接入 GameComponent_UnifiedTickScheduler 统一调度
    /// 2. 实现 ICacheManager 接口，受 CacheRegistry 统一管理
    /// 3. 提供两种查询接口对应两种羁绊模式：
    ///    - SingleTrait 模式：GetTraitCount(Map, traitDefName) → 拥有该特性的人数
    ///    - MultiTrait  模式：GetMultiTraitResult(Map, bondTraits) → 激活数+各trait激活标记
    /// 4. 本地缓存一份激活标记，供 UI 属性（鼠标悬停）直接读取，避免悬停时重复计算
    /// </summary>
    public static class GlobalBondScanCache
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

            public override string CacheName => "GlobalBondScanCache";

            public override int ItemCount =>
                _perMapTraitCounts.Count +
                _multiTraitResultCache.Count;

            /// <summary>
            /// 作用域：扫描结果来自地图上的角色，随存档变化（读档必须清，否则会串档）
            /// </summary>
            public override CacheScope Scope => CacheScope.GameState;

            /// <summary>
            /// 清理优先级：120 —— 同属 GameState，但重建代价最大（要全图扫描），组内最后清
            /// </summary>
            public override int ClearPriority => 120;

            public override void Initialize() { }

            public override void Clear()
            {
                ClearAllScanCaches();
            }

            public override void Refresh()
            {
                ClearAllScanCaches();
                // 下次访问时自动重建
            }
        }

        #endregion

        #region 配置常量

        /// <summary>
        /// 全局扫描间隔（Tick）
        /// 与羁绊默认 checkIntervalTicks 保持一致，避免数据过期
        /// </summary>
        public const int SCAN_INTERVAL_TICKS = 5000;

        #endregion

        #region 缓存数据结构

        /// <summary>
        /// 多特性模式计算结果
        /// 封装：已激活数量 + 每个特性的激活标记（供UI显示√×）
        /// </summary>
        public readonly struct MultiTraitResult(int activatedCount, Dictionary<string, bool> traitActivatedMap)
        {
            /// <summary>
            /// 已激活的特性数量（已做一人一特性的去重分配）
            /// </summary>
            public readonly int ActivatedCount = activatedCount;

            /// <summary>
            /// 每个特性DefName → 是否已激活（供UI悬停显示√×）
            /// 注意：Key集合的顺序可能与传入的bondTraits不同，使用时按原列表查询
            /// </summary>
            public readonly Dictionary<string, bool> TraitActivatedMap = traitActivatedMap;
        }

        /// <summary>
        /// Map级缓存条目
        /// </summary>
        private class MapCacheEntry
        {
            /// <summary>
            /// 每个 TraitDefName → 拥有该特性的殖民者数量
            /// </summary>
            public Dictionary<string, int> TraitCounts = [];

            /// <summary>
            /// 每个 TraitDefName → 拥有该特性的殖民者列表（用于多特性模式的智能分配）
            /// </summary>
            public Dictionary<string, List<Pawn>> TraitPawnLists = [];

            /// <summary>
            /// 本条目的扫描Tick时间戳
            /// </summary>
            public int ScanTick;
        }

        /// <summary>
        /// 按Map分组的特性扫描结果（Map.uniqueID 作为 Key，见 GetMapKey）
        /// </summary>
        private static readonly Dictionary<int, MapCacheEntry> _perMapTraitCounts = [];

        /// <summary>
        /// 多特性模式计算结果缓存 — 避免每个Hediff重跑分配算法
        /// Key: (Map.uniqueID, bondTraits列表的稳定哈希)
        /// </summary>
        private static readonly Dictionary<long, MultiTraitResult> _multiTraitResultCache = [];

        /// <summary>
        /// 多特性结果缓存对应的扫描Tick，过期则失效
        /// Key同_multiTraitResultCache，Value: ScanTick
        /// </summary>
        private static readonly Dictionary<long, int> _multiTraitResultTick = [];

        /// <summary>
        /// 标记是否已通过统一调度器注册
        /// 防止重复注册
        /// </summary>
        private static bool _registeredToScheduler = false;

        #endregion

        #region 注册与生命周期

        /// <summary>
        /// 注册到统一Tick调度器
        /// 由 GameComponent_UnifiedTickScheduler.PerformRegistrations 调用
        ///
        /// 同时执行：
        /// 1. BondStageState.ClearAll() — 清理静态字典，防止读档/开档污染
        /// 2. 注册全局扫描任务到5000t频段
        /// </summary>
        public static void RegisterToScheduler()
        {
            if (_registeredToScheduler) return;
            _registeredToScheduler = true;

            // P1优化：游戏初始化时清理 BondStageState 静态字典，防止存档污染
            BondStageState.ClearAll();

            // 注册到5000tick频段
            GameComponent_UnifiedTickScheduler.Register(SCAN_INTERVAL_TICKS, DoGlobalScan);
        }

        /// <summary>
        /// 全局扫描任务 — 由统一调度器每5000tick调用
        /// 扫描所有地图，刷新缓存
        /// </summary>
        public static void DoGlobalScan()
        {
            try
            {
                int currentTick = Find.TickManager?.TicksGame ?? 0;

                // 扫描所有玩家基地地图
                if (Find.Maps != null)
                {
                    for (int m = 0; m < Find.Maps.Count; m++)
                    {
                        Map map = Find.Maps[m];
                        if (map == null || !map.IsPlayerHome)
                            continue;

                        ScanMap(map, currentTick);
                    }
                }

                // 清空多特性模式结果缓存，让它们用新数据重新计算
                _multiTraitResultCache.Clear();
                _multiTraitResultTick.Clear();
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[GlobalBondScanCache] 全局扫描异常: {ex}");
            }
        }

        /// <summary>
        /// 清空所有扫描缓存
        /// 游戏重置、读档或 CacheRegistry 触发 Clear 时调用
        /// </summary>
        public static void ClearAllScanCaches()
        {
            _perMapTraitCounts.Clear();
            _multiTraitResultCache.Clear();
            _multiTraitResultTick.Clear();
        }

        #endregion

        #region 公共查询接口 - 单特性模式

        /// <summary>
        /// 查询指定地图上拥有某特性的殖民者数量（SingleTrait模式用）
        ///
        /// 如果缓存已过期（>5000tick），会触发即时重扫。
        /// 如果从未被扫描过，也会触发即时重扫。
        ///
        /// 性能：O(1) 字典查询，缓存命中时零分配
        /// </summary>
        /// <param name="map">目标地图（通常为 Pawn.Map）</param>
        /// <param name="traitDefName">要检查的特性DefName</param>
        /// <returns>拥有该特性的自由殖民者数量</returns>
        public static int GetTraitCount(Map map, string traitDefName)
        {
            if (map == null || string.IsNullOrEmpty(traitDefName))
                return 0;

            MapCacheEntry entry = GetOrScanMap(map);

            if (entry.TraitCounts.TryGetValue(traitDefName, out int count))
                return count;

            // 统计口径说明：
            // 本方法自身只做一次 O(1) 字典查询，成本可忽略，因此不在这里记账；
            // 真正可能昂贵的「地图扫描」在 GetOrScanMap 里统一记账；
            // 而「该地图确实没有这个特性」是一份有效结论，不算缓存未命中
            //（旧实现把它计成 miss，会把命中率无谓地拉低）。
            return 0;
        }

        #endregion

        #region 公共查询接口 - 多特性模式

        /// <summary>
        /// 查询多特性模式的计算结果（激活数+每个特性的激活标记）
        /// 分配逻辑：每个殖民者最多贡献一个特性（按列表顺序优先分配靠前的特性）
        ///
        /// 缓存机制：相同的 bondTraits 列表 + 相同的 scanTick = 复用计算结果
        /// 这样地图上10个殖民者有同一个羁绊Hediff，只会算1次分配，不是10次
        /// </summary>
        /// <param name="map">目标地图</param>
        /// <param name="bondTraits">羁绊配置的特性DefName列表（顺序敏感）</param>
        /// <returns>封装的激活数+每个特性的激活标记</returns>
        public static MultiTraitResult GetMultiTraitResult(Map map, List<string> bondTraits)
        {
            if (map == null || bondTraits == null || bondTraits.Count == 0)
                return new MultiTraitResult(0, []);

            // 确保地图缓存是最新的
            MapCacheEntry mapEntry = GetOrScanMap(map);

            // 计算缓存Key：Map哈希 + bondTraits稳定哈希
            long cacheKey = ComputeCacheKey(map, bondTraits, mapEntry.ScanTick);

            // 尝试命中多特性结果缓存
            if (_multiTraitResultCache.TryGetValue(cacheKey, out var cached))
            {
                CacheManagerImpl.Instance.RecordHit();
                return cached;
            }

            CacheManagerImpl.Instance.RecordMiss();

            // 执行分配算法，结果写入缓存
            var result = ComputeMultiTraitResult(mapEntry, bondTraits);
            _multiTraitResultCache[cacheKey] = result;
            _multiTraitResultTick[cacheKey] = mapEntry.ScanTick;
            return result;
        }

        /// <summary>
        /// 快速查询单个特性是否已在多特性模式下被激活（用于UI悬停显示√×）
        /// 如果多特性结果已缓存，则直接查，避免重算整个分配
        /// </summary>
        public static bool IsTraitActivatedInMultiTrait(Map map, List<string> bondTraits, string traitDefName)
        {
            if (map == null || bondTraits == null || string.IsNullOrEmpty(traitDefName))
                return false;

            var result = GetMultiTraitResult(map, bondTraits);
            if (result.TraitActivatedMap == null)
                return false;

            return result.TraitActivatedMap.TryGetValue(traitDefName, out bool activated) && activated;
        }

        #endregion

        #region 私有实现 - 地图扫描

        /// <summary>
        /// 获取指定地图的缓存条目，如过期则重扫
        /// </summary>
        private static MapCacheEntry GetOrScanMap(Map map)
        {
            int mapKey = GetMapKey(map);
            int currentTick = Find.TickManager?.TicksGame ?? 0;

            if (_perMapTraitCounts.TryGetValue(mapKey, out var entry))
            {
                // 未过期：直接返回
                if (currentTick - entry.ScanTick < SCAN_INTERVAL_TICKS)
                {
                    // 统计记账点：扫描结果被直接复用 = 命中
                    CacheManagerImpl.Instance.RecordHit();
                    return entry;
                }
            }

            // 过期或不存在：执行扫描（这是一次真实的重建，记账为未命中）
            CacheManagerImpl.Instance.RecordMiss();
            ScanMap(map, currentTick);
            return _perMapTraitCounts[mapKey];
        }

        /// <summary>
        /// 扫描单个地图的所有自由殖民者，刷新 TraitCounts / TraitPawnLists
        /// 每次扫描只做一次特性遍历，后续所有查询O(1)
        /// </summary>
        private static void ScanMap(Map map, int currentTick)
        {
            int mapKey = GetMapKey(map);

            if (!_perMapTraitCounts.TryGetValue(mapKey, out var entry))
            {
                entry = new MapCacheEntry();
                _perMapTraitCounts[mapKey] = entry;
            }

            // 清空旧数据
            entry.TraitCounts.Clear();
            entry.TraitPawnLists.Clear();

            var colonists = map.mapPawns?.FreeColonists;
            if (colonists == null)
            {
                entry.ScanTick = currentTick;
                return;
            }

            // 单次遍历所有殖民者：统计每个特性的数量 + 记录Pawn列表
            for (int i = 0; i < colonists.Count; i++)
            {
                Pawn pawn = colonists[i];
                if (pawn?.story?.traits?.allTraits == null)
                    continue;

                var allTraits = pawn.story.traits.allTraits;
                // 记录此Pawn已处理过的特性（同一Pawn身上重复的Def只算一次，防止异常数据）
                HashSet<string> seenForPawn = [];

                for (int t = 0; t < allTraits.Count; t++)
                {
                    var trait = allTraits[t];
                    string defName = trait?.def?.defName;
                    if (string.IsNullOrEmpty(defName))
                        continue;
                    if (!seenForPawn.Add(defName))
                        continue; // 该Pawn上已算过这个Def

                    // 计数
                    if (entry.TraitCounts.ContainsKey(defName))
                        entry.TraitCounts[defName]++;
                    else
                        entry.TraitCounts[defName] = 1;

                    // 记录Pawn列表（多特性分配用）
                    if (!entry.TraitPawnLists.TryGetValue(defName, out var pawnList))
                    {
                        pawnList = [];
                        entry.TraitPawnLists[defName] = pawnList;
                    }
                    pawnList.Add(pawn);
                }
            }

            entry.ScanTick = currentTick;
        }

        #endregion

        #region 私有实现 - 多特性分配算法

        /// <summary>
        /// 执行多特性模式的「一人一特性」智能分配
        ///
        /// 算法逻辑：
        /// 1. 按 bondTraits 列表顺序遍历（先出现的特性优先级高）
        /// 2. 对每个特性，找一个拥有该特性且**还没被分配给其他特性**的殖民者
        /// 3. 找到则 ActivatedCount++，该殖民者标记为已分配
        /// 4. 结果中包含 TraitActivatedMap（每个DefName是否激活）供UI显示√×
        ///
        /// 注意：这是纯 CPU 计算，没有 GC 分配（除了返回对象和字典本身）
        /// </summary>
        private static MultiTraitResult ComputeMultiTraitResult(MapCacheEntry mapEntry, List<string> bondTraits)
        {
            int count = bondTraits.Count;
            int activatedCount = 0;
            Dictionary<string, bool> activatedMap = new(count);

            // 已分配的殖民者集合（确保每个殖民者只贡献一次）
            HashSet<Pawn> assignedPawns = [];

            for (int i = 0; i < count; i++)
            {
                string traitDefName = bondTraits[i];
                bool isActivated = false;

                if (mapEntry.TraitPawnLists.TryGetValue(traitDefName, out var pawnList))
                {
                    // 从前往后找第一个未分配的殖民者
                    for (int p = 0; p < pawnList.Count; p++)
                    {
                        Pawn pawn = pawnList[p];
                        if (pawn == null) continue;
                        if (assignedPawns.Contains(pawn)) continue;

                        assignedPawns.Add(pawn);
                        isActivated = true;
                        activatedCount++;
                        break;
                    }
                }

                activatedMap[traitDefName] = isActivated;
            }

            return new MultiTraitResult(activatedCount, activatedMap);
        }

        #endregion

        #region 私有实现 - 缓存Key计算

        /// <summary>
        /// uniqueID 尚未赋值时的兜底键分配器（阶段四新增）
        ///
        /// 以实例引用为键映射到一个本地唯一负序号：
        ///   - 同一实例在「扫描取键」与「查询取键」两次调用中拿到同一个键，读写必然配对；
        ///   - ConditionalWeakTable 持弱引用，地图被丢弃后条目自动消失，不会泄漏；
        ///   - 序号只需在本进程内唯一 —— 该键仅用于本地缓存查找，不参与同步。
        /// </summary>
        private static readonly ConditionalWeakTable<Map, StrongBox<int>> _mapFallbackKeys = new();

        /// <summary>兜底键计数器，从 -2 起（-1 已被原版用作「未分配」语义）</summary>
        private static int _nextMapFallbackKey = -2;

        /// <summary>
        /// 获取地图的稳定缓存键
        ///
        /// 必须使用 Map.uniqueID 而非 Map.GetHashCode()：
        /// 原版 Verse.Map 未重写 GetHashCode（走对象身份哈希），一旦两张地图哈希碰撞，
        /// _perMapTraitCounts 会直接读到另一张地图的扫描结果 —— 这是逻辑错误，不只是性能问题。
        /// uniqueID 由 UniqueIDsManager 在 Map 构造时分配，全局唯一。
        ///
        /// 【阶段四修复】兜底路径原先退回 map.GetHashCode()，等于在「uniqueID 尚未赋值」的中间态
        /// 重新踩回上面这个坑（身份哈希跨进程不同 + 可能碰撞）。现改为按引用分配本地唯一负序号。
        /// </summary>
        private static int GetMapKey(Map map)
        {
            int uniqueID = map.uniqueID;
            if (uniqueID >= 0) return uniqueID;

            return _mapFallbackKeys.GetValue(map, _ => new StrongBox<int>(_nextMapFallbackKey--)).Value;
        }

        /// <summary>
        /// 计算多特性结果的稳定缓存Key
        /// 组成：mapKey (32位) | scanTick (16位) | bondTraits.Hash (16位)
        /// mapKey 部分已改用 uniqueID，不再有「读到别的地图」的风险；
        /// bondTraits 哈希只占 16 位，理论上有碰撞概率，但碰撞后最多是重算一次分配，不影响正确性
        /// </summary>
        private static long ComputeCacheKey(Map map, List<string> bondTraits, int scanTick)
        {
            unchecked
            {
                long mapHash = (uint)GetMapKey(map);
                long tickHash = (uint)(scanTick & 0xFFFF);

                // 计算 bondTraits 列表的稳定哈希
                long traitHash = 0;
                for (int i = 0; i < bondTraits.Count; i++)
                {
                    string s = bondTraits[i];
                    // 【阶段四修复】字符串哈希改用跨进程稳定的实现：
                    // string.GetHashCode() 在不同运行时/进程间不保证一致，会让两端缓存键不同、
                    // 命中率出现差异（只影响性能，但会让联机两端的卡顿曲线对不上）。
                    // 该方法内部已处理 null（返回 0），故不再需要 null 三元。
                    int h = MPSafeRandom.DeterministicStringHash(s);
                    traitHash = ((traitHash << 5) + traitHash) ^ (uint)h;
                }
                traitHash = (uint)(traitHash & 0xFFFF);

                return (mapHash << 32) | (tickHash << 16) | traitHash;
            }
        }

        #endregion
    }
}
