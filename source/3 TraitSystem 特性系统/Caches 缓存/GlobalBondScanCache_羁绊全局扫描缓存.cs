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
    internal static class GlobalBondScanCache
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
            internal bool Requested;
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
        /// Key: (Map.uniqueID, bondTraits列表的稳定哈希) —— **不含 Tick**
        /// Value: 结果 + 产出它的地图扫描 Tick（命中时校验保质期）
        ///
        /// 【I6 修复】旧实现把 ScanTick 编进 Key 的低 16 位，于是每 5000t 扫描一次
        /// 就产出一整批全新 Key，旧条目要等下一次 DoGlobalScan 才整批丢弃 ——
        /// 10 小时存档累计约 3 万条，而命中率长期接近 0（几乎不可能再撞回同一个 Key）。
        /// 现在 Key 只由「地图 + 特性组合」决定，条目数天然等于「地图数 × 组合数」，有界；
        /// 地图重扫后 ScanTick 变化，下一次查询自然判过期并**就地覆盖**同一条目。
        /// </summary>
        private static readonly Dictionary<long, CachedMultiTraitResult> _multiTraitResultCache = [];

        // 只用于一次分配的临时占位，方法结束即清空，不持有 Pawn 引用。
        private static readonly Dictionary<Pawn, string> assignedPawnsBuffer = [];
        private static readonly HashSet<Pawn> visitedPawnsBuffer = [];

        /// <summary>
        /// 多特性结果缓存的条目 = 计算结果 + 产出它的地图扫描 Tick
        /// 用 struct 而非 class：条目数量级很小，且新实现下会反复就地覆盖同一 Key，省一次堆分配。
        /// </summary>
        private struct CachedMultiTraitResult
        {
            /// <summary>分配算法算出的结果</summary>
            public MultiTraitResult Result;

            /// <summary>产出该结果时地图缓存的 ScanTick；与当前 ScanTick 不等即为过期</summary>
            public int ScanTick;
        }

        #endregion

        #region 注册与生命周期

        /// <summary>
        /// 注册到统一Tick调度器
        /// 由 GameComponent_UnifiedTickScheduler.PerformRegistrations 调用
        ///
        /// 【为什么本方法不再持有 static 幂等标记 —— 1.7 修复 S1】
        /// 调度器侧的 tickGroups / registrationsDone 都是 GameComponent 的「实例」字段：
        /// 每进一次游戏（新档或读档）游戏都会 new 一个新的 GameComponent_UnifiedTickScheduler，
        /// 它的 PerformRegistrations 会对这个新实例把全部任务重新注册一遍。
        /// 而旧实现用 private static bool _registeredToScheduler 做幂等，后果是：
        ///   1. 进程内第二次进游戏起，本方法直接 return，DoGlobalScan 没有被注册进新实例的
        ///      tickGroups —— 该存档的 5000t 全局扫描永久停摆（第一档永远正常，常规测试发现不了）；
        ///   2. 原先挂在 return 之后的 BondStageState.ClearAll() 同样永不执行，而
        ///      BondStageState.activeBonds 以 pawn.thingIDNumber 为键、ID 跨档会重用 ——
        ///      羁绊阶级从第二个存档开始串味（制作品质、机械师网络、自然之灵等效果全受影响）。
        /// 幂等性由调度器实例级 registrationsDone 保证（每次进游戏每实例只跑一次），
        /// 所以这里只需「无条件注册」。
        /// BondStageState 的清理已改为登记进 CacheRegistry（CacheScope.GameState，
        /// ClearPriority 115），随 ClearAllCaches 在 FinalizeInit / StartedNewGame / LoadedGame
        /// 三处统一执行，不再依赖本方法的调用时机。
        /// </summary>
        public static void RegisterToScheduler()
        {
            GameComponent_UnifiedTickScheduler.Register(SCAN_INTERVAL_TICKS, DoGlobalScan, 1231, PerfModule.BondScan);
        }

        /// <summary>
        /// 全局扫描任务 — 由统一调度器每5000tick调用
        /// 扫描所有地图，刷新缓存
        /// </summary>
        public static void DoGlobalScan()
        {
            try
            {
                // 【1.7】Find.TickManager 是 `=> Current.Game.tickManager`，
                // `?.` 保护不到 Current.Game —— 无游戏时读属性本身就 NRE。
                // GenTicks.TicksGame 内部已做完整判空（无游戏返回 0），是 1.7 的安全取刻写法。
                int currentTick = GenTicks.TicksGame;

                // 扫描所有玩家基地地图
                if (Find.Maps != null)
                {
                    for (int m = 0; m < Find.Maps.Count; m++)
                    {
                        Map map = Find.Maps[m];
                        if (map == null || !map.IsPlayerHome)
                            continue;

                        // 从未查询或上一周期无人使用的地图，等下次实际请求再扫描。
                        if (!_perMapTraitCounts.TryGetValue(GetMapKey(map), out var active) || !active.Requested)
                            continue;
                        active.Requested = false;
                        if ((uint)(currentTick - active.ScanTick) >= SCAN_INTERVAL_TICKS)
                            ScanMap(map, currentTick);
                    }
                }

                // 【I6 修复】这里不再整批清空多特性结果缓存：
                // 上面的 ScanMap 已把每张地图的 ScanTick 推进到本轮，
                // 而缓存条目自带「产出它的 ScanTick」，两者不等就会被判过期并就地覆盖。
                // 整批 Clear 反而会让「刚扫完就要全部重算」，白白丢掉仍可复用的结果。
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

            // 计算缓存Key：Map哈希 + bondTraits稳定哈希（不含 Tick，见 _multiTraitResultCache 注释）
            long cacheKey = ComputeCacheKey(map, bondTraits);

            // 尝试命中多特性结果缓存 —— 必须同时校验 ScanTick 保质期：
            // 条目是在某一轮地图扫描里算出来的，地图一旦重扫（角色增减、特性变化都会触发），
            // 「一人一特性」的分配结果就可能已经过时，不能只凭 Key 相同就返回。
            if (_multiTraitResultCache.TryGetValue(cacheKey, out CachedMultiTraitResult cached)
                && cached.ScanTick == mapEntry.ScanTick)
            {
                CacheManagerImpl.Instance.RecordHit();
                return cached.Result;
            }

            CacheManagerImpl.Instance.RecordMiss();

            // 执行分配算法，结果连同产出它的 ScanTick 一起写入缓存（就地覆盖过期条目）
            var result = ComputeMultiTraitResult(mapEntry, bondTraits);
            _multiTraitResultCache[cacheKey] = new CachedMultiTraitResult
            {
                Result = result,
                ScanTick = mapEntry.ScanTick
            };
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
        internal static void Invalidate(Map map)
        {
            if (map == null || !_perMapTraitCounts.TryGetValue(GetMapKey(map), out var entry)) return;
            entry.ScanTick = -SCAN_INTERVAL_TICKS;
            // 同一游戏刻内可能发生抑制变化并立即重扫。
            _multiTraitResultCache.Clear();
        }

        private static MapCacheEntry GetOrScanMap(Map map)
        {
            int mapKey = GetMapKey(map);
            int currentTick = GenTicks.TicksGame;

            if (_perMapTraitCounts.TryGetValue(mapKey, out var entry))
            {
                // 未过期：直接返回
                entry.Requested = true;
                if ((uint)(currentTick - entry.ScanTick) < SCAN_INTERVAL_TICKS)
                {
                    // 统计记账点：扫描结果被直接复用 = 命中
                    CacheManagerImpl.Instance.RecordHit();
                    return entry;
                }
            }

            // 过期或不存在：执行扫描（这是一次真实的重建，记账为未命中）
            CacheManagerImpl.Instance.RecordMiss();
            ScanMap(map, currentTick);
            _perMapTraitCounts[mapKey].Requested = true;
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

            // 计数字典保留容量；Pawn 列表保留对象与容量，逐项清空后复用，
            // 避免每轮扫描为每个特性重新分配 List，也避免为每个殖民者创建去重 HashSet。
            entry.TraitCounts.Clear();
            foreach (var pawnList in entry.TraitPawnLists.Values)
                pawnList.Clear();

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

                for (int t = 0; t < allTraits.Count; t++)
                {
                    var trait = allTraits[t];
                    if (trait == null || trait.Suppressed) continue;
                    string defName = trait?.def?.defName;
                    if (string.IsNullOrEmpty(defName))
                        continue;
                    // 同一 Pawn 上重复的 Def 只算一次。单个 Pawn 的特性很少，
                    // 回看前面的条目不需要临时集合。
                    bool seenEarlier = false;
                    for (int earlier = 0; earlier < t; earlier++)
                    {
                        if (allTraits[earlier] is { Suppressed: false } previous && previous.def?.defName == defName)
                        {
                            seenEarlier = true;
                            break;
                        }
                    }
                    if (seenEarlier)
                        continue; // 该Pawn上已算过这个Def

                    // 计数
                    entry.TraitCounts.TryGetValue(defName, out int traitCount);
                    entry.TraitCounts[defName] = traitCount + 1;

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

        /// <summary>按定义顺序尝试各身份，通过增广路径找到最大匹配。</summary>
        private static MultiTraitResult ComputeMultiTraitResult(MapCacheEntry mapEntry, List<string> bondTraits)
        {
            int activatedCount = 0;
            Dictionary<string, bool> activatedMap = new(bondTraits.Count);

            try
            {
                foreach (string traitDefName in bondTraits)
                {
                    if (activatedMap.ContainsKey(traitDefName)) continue;

                    visitedPawnsBuffer.Clear();
                    bool activated = TryAssignBondTrait(mapEntry, traitDefName);
                    activatedMap.Add(traitDefName, activated);
                    if (activated) activatedCount++;
                }
            }
            finally
            {
                assignedPawnsBuffer.Clear();
                visitedPawnsBuffer.Clear();
            }

            return new MultiTraitResult(activatedCount, activatedMap);
        }

        private static bool TryAssignBondTrait(MapCacheEntry mapEntry, string traitDefName)
        {
            if (!mapEntry.TraitPawnLists.TryGetValue(traitDefName, out var pawns))
                return false;

            foreach (Pawn pawn in pawns)
            {
                if (pawn == null || !visitedPawnsBuffer.Add(pawn)) continue;
                if (assignedPawnsBuffer.TryGetValue(pawn, out string previousTrait) &&
                    !TryAssignBondTrait(mapEntry, previousTrait)) continue;

                assignedPawnsBuffer[pawn] = traitDefName;
                return true;
            }

            return false;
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
        /// 组成：mapKey (32位) | bondTraits.Hash (16位) —— 不再含 scanTick（见 I6 修复说明）
        ///
        /// mapKey 部分已改用 uniqueID，不再有「读到别的地图」的风险。
        /// 【I6 勘误】原注释称「bondTraits 哈希碰撞后最多是重算一次分配，不影响正确性」——
        /// 这句把后果写反了：Key 相同意味着**直接命中另一组特性算出的结果**，是正确性问题。
        /// 实际风险很低（bondTraits 是模组内固定的特性组合，正常存档里不同组合数远小于 65536），
        /// 且本模组的特性组合由 Def 决定、几乎不随存档变化；
        /// 但若将来组合数量级上升，应把 traitHash 从 16 位扩到 48 位。
        /// </summary>
        private static long ComputeCacheKey(Map map, List<string> bondTraits)
        {
            unchecked
            {
                long mapHash = (uint)GetMapKey(map);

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

                return (mapHash << 32) | traitHash;
            }
        }

        #endregion
    }
}
