using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using RimWorld;
using Verse;
using QING_Traits.CacheSystem;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 条件检测器基类
    /// 提供通用的检测逻辑和过滤条件
    /// 所有条件检测器都应继承此类
    /// </summary>
    public abstract class ConditionCheckerBase : IConditionChecker
    {
        /// <summary>
        /// 检测器唯一标识符
        /// </summary>
        public abstract string CheckerId { get; }

        /// <summary>
        /// 获取结果缓存键（包含检测器参数）
        /// 修复（v3.1）：原缓存仅用 CheckerId 作为key，导致同一Pawn在同一Tick内
        /// 被不同参数的同类型检测器检查时，结果会错误复用。
        /// 例如：minMood=0 的宽松配置先检查返回true并缓存，
        /// minMood=90 的严格配置再检查时直接读缓存true，绕过了心情条件。
        ///
        /// 默认实现返回 CheckerId（保持向后兼容）。
        /// 参数化检测器（如心情、需求值、天气等）应重写此方法，
        /// 将关键参数拼接到缓存键中，确保不同参数的检测结果独立缓存。
        /// </summary>
        /// <returns>用于结果缓存的唯一键</returns>
        public virtual string GetCacheKey() => cachedCacheKey ??= BuildReflectiveCacheKey();

        private string cachedCacheKey;

        private static readonly ConcurrentDictionary<Type, PropertyInfo[]> cacheKeyPropsCache = new();

        /// <summary>
        /// 配置在构造后发生变化时调用，让惰性缓存键在下次访问时重建。
        /// </summary>
        protected void InvalidateCacheKey() => cachedCacheKey = null;

        /// <summary>
        /// 默认实现：把检测器公开实例属性的值拼进缓存键（兜底）。
        /// 修复「参数化检测器忘记重写 GetCacheKey 导致同类型同 Tick 结果串用」：
        /// 默认实现也带参数签名，不再假设同类型检测器的结果一定相同。
        /// 键会在首次访问时算好并缓存，避免每次 Check 都拼字符串/反射。
        /// </summary>
        private string BuildReflectiveCacheKey()
        {
            PropertyInfo[] props = cacheKeyPropsCache.GetOrAdd(GetType(), static t => t
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
                .OrderBy(p => p.Name, StringComparer.Ordinal)
                .ToArray());

            StringBuilder sb = new(CheckerId);
            for (int i = 0; i < props.Length; i++)
            {
                PropertyInfo prop = props[i];
                object value;
                try
                {
                    value = prop.GetValue(this);
                }
                catch
                {
                    continue;
                }

                sb.Append('|').Append(prop.Name).Append('=');
                AppendCacheKeyValue(sb, value);
            }

            return sb.ToString();
        }

        private static void AppendCacheKeyValue(StringBuilder sb, object value)
        {
            switch (value)
            {
                case null:
                    sb.Append("null");
                    break;
                case string s:
                    sb.Append(s);
                    break;
                case Def def:
                    sb.Append(def.defName);
                    break;
                case float f:
                    sb.Append(f.ToString("R", CultureInfo.InvariantCulture));
                    break;
                case double d:
                    sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
                    break;
                case IEnumerable enumerable:
                    sb.Append('[');
                    bool first = true;
                    foreach (object item in enumerable)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        AppendCacheKeyValue(sb, item);
                    }
                    sb.Append(']');
                    break;
                case IFormattable formattable:
                    sb.Append(formattable.ToString(null, CultureInfo.InvariantCulture));
                    break;
                default:
                    sb.Append(value.ToString());
                    break;
            }
        }

        /// <summary>
        /// 检测器显示名称
        /// </summary>
        public virtual string Label => CheckerId;

        /// <summary>
        /// 检测器描述
        /// </summary>
        public virtual string Description => "";

        /// <summary>
        /// 检测频率
        /// </summary>
        public virtual CheckFrequency Frequency => CheckFrequency.Daily;

        /// <summary>
        /// 自定义检测间隔（仅当Frequency为Custom时有效）
        /// </summary>
        public virtual int CustomInterval => 60000;

        /// <summary>
        /// 是否启用此检测器
        /// </summary>
        public virtual bool IsEnabled { get; set; } = true;

        /// <summary>
        /// 冷却时间（ticks）
        /// 默认为1游戏日
        /// </summary>
        public virtual int CooldownTicks => 60000;

        #region 过滤条件

        /// <summary>
        /// 是否只检测殖民者
        /// </summary>
        public virtual bool OnlyColonists => false;

        /// <summary>
        /// 是否只检测囚犯
        /// </summary>
        public virtual bool OnlyPrisoners => false;

        /// <summary>
        /// 是否只检测敌人
        /// </summary>
        public virtual bool OnlyEnemies => false;

        /// <summary>
        /// 是否只检测人类
        /// </summary>
        public virtual bool OnlyHumanlike => true;

        /// <summary>
        /// 要求的派系类型（null表示不限制）
        /// </summary>
        public virtual FactionDef RequiredFactionDef => null;

        /// <summary>
        /// 要求的特性列表（Pawn必须拥有其中之一）
        /// </summary>
        public virtual List<TraitDef> RequiredTraits => null;

        /// <summary>
        /// 禁止的特性列表（Pawn不能拥有任何一个）
        /// </summary>
        public virtual List<TraitDef> ForbiddenTraits => null;

        /// <summary>
        /// 要求的种族列表（null表示不限制）
        /// </summary>
        public virtual List<ThingDef> RequiredRaces => null;

        /// <summary>
        /// 最小生物年龄
        /// </summary>
        public virtual int MinBiologicalAge => 0;

        /// <summary>
        /// 最大生物年龄
        /// </summary>
        public virtual int MaxBiologicalAge => int.MaxValue;

        #endregion

        #region 冷却时间管理

        /// <summary>
        /// 冷却记录：Pawn ID -> 最后触发时间
        /// </summary>
        protected static readonly Dictionary<string, Dictionary<int, int>> cooldownRecords = [];

        // ========== 检测结果缓存（性能优化v3） ==========
        // 核心思想：同一游戏Tick内，对同一Pawn的相同检测器检测结果是确定的
        // 缓存Tick级别的检测结果，避免同一Tick内重复计算
        // 典型场景：多个特性配置了相同的检测器，每次Tick都会多次调用Check方法

        /// <summary>
        /// 检测结果缓存：检测器ID -> (PawnID -> (Tick, 结果))
        /// 每Tick自动失效，下一Tick重新计算
        /// </summary>
        protected static readonly Dictionary<string, Dictionary<int, (int tick, bool result)>> resultCache = [];

        /// <summary>
        /// 上次清理缓存的Tick
        /// </summary>
        private static int lastCacheCleanupTick = -1;

        #region ICacheManager 桥接实现

        /// <summary>
        /// ICacheManager 接口实现的嵌套类
        /// 让 Tick 级检测缓存接入 CacheRegistry 的统一生命周期
        ///
        /// 为什么必须清：
        ///   1. resultCache 里存的是 (tick, 结果)，读档后 tick 回退，
        ///      这些条目再也不会被复用，只会白占内存；
        ///   2. lastCacheCleanupTick 是上一个存档的 TicksGame，
        ///      读入 tick 更小的存档后清理条件长期不成立，缓存再也得不到回收。
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            /// <summary>
            /// ICacheManager 单例实例（必须在嵌套类自身，供 CacheRegistry 反射发现）
            /// </summary>
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "ConditionCheckerTickCache";

            /// <summary>
            /// 条目数口径：与其它缓存统一为「缓存当前持有的记录总条数」。
            /// resultCache 是「检测器ID → (PawnID → 结果)」两级字典，
            /// 外层个数只是检测器种类数，因此这里把内层记录数累加。
            /// 外层通常只有几十个 key，成本可忽略。
            /// </summary>
            public override int ItemCount
            {
                get
                {
                    int total = 0;
                    foreach (var perPawnCache in resultCache)
                    {
                        total += perPawnCache.Value.Count;
                    }

                    return total;
                }
            }

            /// <summary>
            /// 作用域：GameState —— 缓存的是本存档某个 Tick 内的检测结论
            /// </summary>
            public override CacheScope Scope => CacheScope.GameState;

            /// <summary>
            /// 清理优先级：145 —— 纯 Tick 级缓存
            /// </summary>
            public override int ClearPriority => 145;

            public override void Clear()
            {
                ClearAll();
            }
        }

        #endregion

        /// <summary>
        /// 清空 Tick 级检测缓存与冷却记录
        ///
        /// 由 CacheRegistry 在读档 / 开新档时调用（GameState 作用域）。
        /// lastCacheCleanupTick 复位为 -1（本类约定的「尚未清理」哨兵）。
        /// </summary>
        public static void ClearAll()
        {
            resultCache.Clear();
            lastCacheCleanupTick = -1;

            // 冷却记录同样必须清：
            // cooldownRecords 里存的是「上次触发时的 TicksGame」，
            // 读档后 tick 回退会让 currentTick - lastTriggerTick 变成负数，
            // 而 IsInCooldown 的判定是「差值 < CooldownTicks」→ 恒为 true，
            // 结果就是读档后相关特性会一直卡在冷却里，直到新 tick 追上旧记录。
            cooldownRecords.Clear();
        }

        /// <summary>
        /// 尝试从缓存获取检测结果
        /// </summary>
        /// <param name="pawnId">Pawn ID</param>
        /// <param name="result">输出：缓存的结果</param>
        /// <returns>是否命中缓存</returns>
        protected bool TryGetCachedResult(int pawnId, out bool result)
        {
            result = false;

            // 【1.7 修复】Find.TickManager 是 `=> Current.Game.tickManager`，用 `?.` 保护不到
            // Current.Game —— 无游戏时读这个属性本身就 NRE。
            // 改用 GenTicks.TicksGame（内部已判空），并把「无游戏」显式前置判断，
            // 保持原来「取不到 tick 就跳过缓存」的语义。
            if (Current.Game == null) return false;
            int currentTick = GenTicks.TicksGame;

            // 修复（v3.1）：使用 GetCacheKey() 替代 CheckerId
            // 确保不同参数的同类型检测器有独立的缓存命名空间
            if (!resultCache.TryGetValue(GetCacheKey(), out var pawnCache))
            {
                CacheManagerImpl.Instance.RecordMiss();
                return false;
            }

            if (!pawnCache.TryGetValue(pawnId, out var cached))
            {
                CacheManagerImpl.Instance.RecordMiss();
                return false;
            }

            // 同一Tick内的缓存有效
            if (cached.tick == currentTick)
            {
                CacheManagerImpl.Instance.RecordHit();
                result = cached.result;
                return true;
            }

            CacheManagerImpl.Instance.RecordMiss();

            // 缓存过期，移除
            pawnCache.Remove(pawnId);
            return false;
        }

        /// <summary>
        /// 保存检测结果到缓存
        /// </summary>
        /// <param name="pawnId">Pawn ID</param>
        /// <param name="result">检测结果</param>
        protected void CacheResult(int pawnId, bool result)
        {
            // 【1.7 修复】同上：先判 Current.Game，再用 GenTicks.TicksGame 安全取刻
            if (Current.Game == null) return;
            int currentTick = GenTicks.TicksGame;

            // 修复（v3.1）：使用 GetCacheKey() 替代 CheckerId
            string cacheKey = GetCacheKey();
            if (!resultCache.TryGetValue(cacheKey, out var pawnCache))
            {
                pawnCache = [];
                resultCache[cacheKey] = pawnCache;
            }

            pawnCache[pawnId] = (currentTick, result);
        }

        /// <summary>
        /// 清理过期的结果缓存
        /// 每游戏天清理一次，移除所有过期的缓存条目
        /// </summary>
        public static void CleanupResultCache()
        {
            // 【1.7 修复】同上：先判 Current.Game，再用 GenTicks.TicksGame 安全取刻
            if (Current.Game == null) return;
            int currentTick = GenTicks.TicksGame;

            // 每60000Tick（1游戏天）清理一次
            if (lastCacheCleanupTick >= 0 && currentTick - lastCacheCleanupTick < 60000)
                return;

            lastCacheCleanupTick = currentTick;

            // 清理所有过期的缓存条目
            foreach (var checkerId in resultCache.Keys.ToList())
            {
                var pawnCache = resultCache[checkerId];
                var expiredIds = new List<int>();

                foreach (var kv in pawnCache)
                {
                    if (currentTick - kv.Value.tick > 600)  // 超过10秒的缓存直接清理
                    {
                        expiredIds.Add(kv.Key);
                    }
                }

                foreach (var id in expiredIds)
                {
                    pawnCache.Remove(id);
                }

                if (pawnCache.Count == 0)
                {
                    resultCache.Remove(checkerId);
                }
            }
        }

        /// <summary>
        /// 检查是否在冷却中
        /// </summary>
        protected bool IsInCooldown(Pawn pawn)
        {
            if (pawn == null || CooldownTicks <= 0)
                return false;

            // 修复（v3.1）：使用 GetCacheKey() 替代 CheckerId
            // 确保不同参数的同类型检测器有独立的冷却记录
            if (!cooldownRecords.TryGetValue(GetCacheKey(), out var pawnRecords))
                return false;

            if (!pawnRecords.TryGetValue(pawn.thingIDNumber, out int lastTriggerTick))
                return false;

            int currentTick = Find.TickManager.TicksGame;
            return currentTick - lastTriggerTick < CooldownTicks;
        }

        /// <summary>
        /// 记录触发时间
        /// </summary>
        protected void RecordTrigger(Pawn pawn)
        {
            if (pawn == null)
                return;

            // 修复（v3.1）：使用 GetCacheKey() 替代 CheckerId
            string cacheKey = GetCacheKey();
            if (!cooldownRecords.TryGetValue(cacheKey, out var pawnRecords))
            {
                pawnRecords = [];
                cooldownRecords[cacheKey] = pawnRecords;
            }

            pawnRecords[pawn.thingIDNumber] = Find.TickManager.TicksGame;
        }

        /// <summary>
        /// 清理过期的冷却记录
        /// 性能优化（V2）：
        /// 1. 缩短清理窗口至7游戏天，避免长时间运行后字典膨胀
        /// 2. 清理已死亡/销毁/离开地图的Pawn记录，防止内存泄漏
        /// 3. 【关键优化】预先构建有效Pawn ID集合，将O(n×m×k)降为O(n+m)
        ///    - 原方案：每条记录遍历所有地图的所有Pawn = 检测器数 × 记录数 × 地图数 × 地图Pawn数
        ///    - 新方案：预先收集所有有效Pawn ID（1次遍历），后续查找为O(1)
        /// </summary>
        public static void CleanupCooldownRecords()
        {
            if (cooldownRecords.Count == 0)
                return;

            int currentTick = Find.TickManager.TicksGame;
            int maxAge = 600000; // 最大保留时间：7游戏天

            // ✅ 性能优化核心：预先构建当前所有有效Pawn的ID集合
            // 只需遍历一次所有地图的所有Pawn，后续查找复杂度为O(1)
            HashSet<int> validPawnIds = [];
            if (Current.Game != null && Find.Maps != null)
            {
                foreach (var map in Find.Maps)
                {
                    if (map.mapPawns?.AllPawns != null)
                    {
                        foreach (var pawn in map.mapPawns.AllPawns)
                        {
                            validPawnIds.Add(pawn.thingIDNumber);
                        }
                    }
                }
            }

            foreach (var checkerId in cooldownRecords.Keys.ToList())
            {
                var pawnRecords = cooldownRecords[checkerId];

                var invalidPawnIds = new List<int>();

                foreach (var kv in pawnRecords)
                {
                    int pawnId = kv.Key;
                    int lastTick = kv.Value;

                    // 条件1：记录超过最大保留时间
                    bool isExpired = currentTick - lastTick > maxAge;

                    // 条件2：✅ O(1)查找替代原来的O(地图数×地图Pawn数)嵌套遍历
                    bool isPawnGone = !validPawnIds.Contains(pawnId);

                    if (isExpired || isPawnGone)
                    {
                        invalidPawnIds.Add(pawnId);
                    }
                }

                // 批量移除无效记录
                foreach (var pawnId in invalidPawnIds)
                {
                    pawnRecords.Remove(pawnId);
                }

                // 如果该检测器的记录已清空，移除外层字典条目以释放内存
                if (pawnRecords.Count == 0)
                {
                    cooldownRecords.Remove(checkerId);
                }
            }
        }

        #endregion

        #region 过滤逻辑

        /// <summary>
        /// 检查Pawn是否符合过滤条件
        /// </summary>
        public virtual bool PassesFilter(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || pawn.Destroyed)
                return false;

            // 检查是否是人类
            if (OnlyHumanlike && !pawn.RaceProps.Humanlike)
                return false;

            // 检查派系类型
            if (RequiredFactionDef != null && pawn.Faction?.def != RequiredFactionDef)
                return false;

            // 检查殖民者
            if (OnlyColonists && !pawn.IsColonist)
                return false;

            // 检查囚犯
            if (OnlyPrisoners && !pawn.IsPrisoner)
                return false;

            // 检查敌人
            if (OnlyEnemies && !pawn.HostileTo(Faction.OfPlayer))
                return false;

            // 检查年龄
            int age = pawn.ageTracker?.AgeBiologicalYears ?? 0;
            if (age < MinBiologicalAge || age > MaxBiologicalAge)
                return false;

            // 检查特性
            if (RequiredTraits != null && RequiredTraits.Count > 0)
            {
                if (pawn.story?.traits == null)
                    return false;

                bool hasRequiredTrait = false;
                for (int i = 0; i < RequiredTraits.Count; i++)
                {
                    if (pawn.story.traits.HasTrait(RequiredTraits[i]))
                    { hasRequiredTrait = true; break; }
                }
                if (!hasRequiredTrait)
                    return false;
            }

            // 检查禁止的特性
            if (ForbiddenTraits != null && ForbiddenTraits.Count > 0)
            {
                if (pawn.story?.traits != null)
                {
                    bool hasForbiddenTrait = false;
                    for (int i = 0; i < ForbiddenTraits.Count; i++)
                    {
                        if (pawn.story.traits.HasTrait(ForbiddenTraits[i]))
                        { hasForbiddenTrait = true; break; }
                    }
                    if (hasForbiddenTrait)
                        return false;
                }
            }

            // 检查种族
            if (RequiredRaces != null && RequiredRaces.Count > 0)
            {
                if (!RequiredRaces.Contains(pawn.def))
                    return false;
            }

            return true;
        }

        #endregion

        #region 核心检测逻辑

        /// <summary>
        /// 执行条件检测（核心方法）
        /// 包含冷却检查、过滤检查和实际检测
        /// 
        /// 性能优化v3：添加Tick级结果缓存
        /// - 同一Tick内对同一Pawn的相同检测器检测结果直接从缓存读取
        /// - 典型场景：多个特性配置相同检测器时，避免重复计算
        /// </summary>
        public bool Check(ConditionCheckContext context)
        {
            if (!IsEnabled)
                return false;

            if (context?.Pawn == null)
                return false;

            // ✅ v3优化：优先尝试从缓存读取结果
            // 同一Tick内对同一Pawn的重复检测直接返回缓存结果
            int pawnId = context.Pawn.thingIDNumber;
            if (TryGetCachedResult(pawnId, out bool cachedResult))
            {
                context.IsConditionMet = cachedResult;
                return cachedResult;
            }

            // 检查冷却
            if (IsInCooldown(context.Pawn))
            {
                CacheResult(pawnId, false);
                return false;
            }

            // 检查过滤条件
            if (!PassesFilter(context.Pawn))
            {
                CacheResult(pawnId, false);
                return false;
            }

            // 执行实际检测
            bool result = DoCheck(context);
            context.IsConditionMet = result;

            // ✅ v3优化：将结果写入缓存
            CacheResult(pawnId, result);

            return result;
        }

        /// <summary>
        /// 实际的条件检测逻辑（子类实现）
        /// </summary>
        protected abstract bool DoCheck(ConditionCheckContext context);

        /// <summary>
        /// 条件满足时的回调
        /// </summary>
        public virtual void OnConditionMet(ConditionCheckContext context)
        {
            // 记录触发时间
            RecordTrigger(context.Pawn);
        }

        /// <summary>
        /// 条件不满足时的回调（默认空实现）
        /// </summary>
        public virtual void OnConditionNotMet(ConditionCheckContext context)
        {
            // 默认不做任何事
        }

        /// <summary>
        /// 获取所有需要检测的Pawn
        /// 性能优化：根据过滤条件选择最优的数据源，避免全量遍历
        /// - OnlyColonists: 使用PawnsFinder.AllMaps_FreeColonists（已缓存）
        /// - OnlyPrisoners: 使用PawnsFinder.AllMaps_PrisonersOfColony（已缓存）
        /// - 默认: 使用PawnsFinder.AllMaps_Spawned（只包含已生成的单位，排除未生成的动物等）
        /// </summary>
        public virtual IEnumerable<Pawn> GetTargetPawns()
        {
            if (Current.Game == null || Find.Maps == null)
                return [];

            IEnumerable<Pawn> pawns;

            // 根据过滤条件选择最优的Pawn来源
            if (OnlyColonists)
            {
                // 已优化的数据源：只获取殖民者
                pawns = PawnsFinder.AllMaps_FreeColonists;
            }
            else if (OnlyPrisoners)
            {
                // 已优化的数据源：只获取囚犯
                pawns = PawnsFinder.AllMaps_PrisonersOfColony;
            }
            else if (OnlyHumanlike)
            {
                // ✅ 性能优化：单次遍历即时过滤，避免LINQ双重Where的延迟执行开销
                // 原方案：Where(人类过滤).Where(PassesFilter) = 双重遍历 + 两次委托调用
                // 新方案：单次遍历，同时检查两个条件
                var filteredPawns = new List<Pawn>();
                foreach (var p in PawnsFinder.AllMaps_Spawned)
                {
                    if (p.RaceProps.Humanlike && PassesFilter(p))
                    {
                        filteredPawns.Add(p);
                    }
                }
                return filteredPawns;
            }
            else
            {
                // 最坏情况：获取所有已生成的单位
                // 注意：这里不使用AllPawns，因为那包含了大量非活跃单位
                // 手动过滤而非LINQ Where，避免每次调用分配枚举器
                var filteredPawns = new List<Pawn>();
                foreach (var p in PawnsFinder.AllMaps_Spawned)
                {
                    if (PassesFilter(p))
                        filteredPawns.Add(p);
                }
                return filteredPawns;
            }

            // 应用过滤条件
            return pawns.Where(PassesFilter);
        }

        #endregion

        #region 工具方法

        /// <summary>
        /// 获取Pawn所在的房间
        /// </summary>
        protected Room GetPawnRoom(Pawn pawn)
        {
            return pawn?.GetRoom();
        }

        /// <summary>
        /// 检查Pawn是否有指定的Hediff
        /// </summary>
        protected bool HasHediff(Pawn pawn, HediffDef hediffDef)
        {
            return pawn?.health?.hediffSet?.HasHediff(hediffDef) ?? false;
        }

        /// <summary>
        /// 检查Pawn是否有指定的Thought
        /// 性能优化：直接遍历thoughts.memories.Memories集合，避免分配临时List
        /// 原方案每次调用都 new List<Thought>() + GetAllMoodThoughts()，造成GC压力
        /// </summary>
        protected bool HasThought(Pawn pawn, ThoughtDef thoughtDef)
        {
            if (pawn?.needs?.mood?.thoughts == null)
                return false;

            // ✅ 直接遍历底层记忆集合，零内存分配
            var thoughtMemories = pawn.needs.mood.thoughts.memories;
            if (thoughtMemories == null)
                return false;

            foreach (var thought in thoughtMemories.Memories)
            {
                if (thought.def == thoughtDef)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 获取Pawn的需求等级
        /// </summary>
        protected float GetNeedLevel(Pawn pawn, NeedDef needDef)
        {
            return pawn?.needs?.TryGetNeed(needDef)?.CurLevel ?? 0f;
        }

        /// <summary>
        /// 检查温度是否在舒适范围内
        /// </summary>
        protected bool IsComfortableTemperature(Pawn pawn, float temperature)
        {
            return pawn?.ComfortableTemperatureRange().Includes(temperature) ?? false;
        }

        /// <summary>
        /// 获取房间属性值
        /// </summary>
        protected float GetRoomStat(Room room, RoomStatDef statDef)
        {
            return room?.GetStat(statDef) ?? 0f;
        }

        #endregion
    }
}
