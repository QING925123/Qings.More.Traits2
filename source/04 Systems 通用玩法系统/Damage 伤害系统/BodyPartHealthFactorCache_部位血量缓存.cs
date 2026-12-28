using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;
using Verse;
using RimWorld;
using QING_Traits.CacheSystem;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 部位血量乘数缓存管理器（V2.0 优化版）
    /// 
    /// 核心改进：
    /// 1. 使用 ConditionalWeakTable 替代 Dictionary，实现自动内存管理
    ///    - Pawn被GC回收时自动清理缓存条目
    ///    - 弱引用不阻止垃圾回收
    /// 
    /// 2. 引入懒加载机制
    ///    - 首次访问时才计算因子值
    ///    - 通过 Invalidate() 标记失效，下次访问时自动重算
    ///    - 避免不必要的预计算开销
    /// 
    /// 
    /// 数据来源：手动计算（遍历traits的statOffsets + hediffs的statOffsets/statFactors）
    /// 继续避免使用 GetStatValue 以防止 stat 缓存循环依赖问题
    /// </summary>
    internal static class BodyPartHealthFactorCache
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

            public override string CacheName => "BodyPartHealthFactorCache";

            // ConditionalWeakTable 无法直接获取数量，返回有效因子计数
            // 【I5 修复】_validFactorCount 是增减式估算值。旧实现在「Clear() 不清 CWT 条目
            // 而该 Pawn 随后死亡」的组合下会多减一次、漂到 -1，
            // 而日志把负数 ItemCount 渲染成「N/A」，看着像缓存坏了。
            // 死亡分支已补版本号校验（治本），这里再加一道下限兜底（防将来再引入同类漂移）。
            public override int ItemCount
            {
                get { lock (factorLock) return _validFactorCount > 0 ? _validFactorCount : 0; }
            }

            /// <summary>
            /// 作用域：部位血量因子取决于角色的特性 / 健康状态，随存档变化
            /// </summary>
            public override CacheScope Scope => CacheScope.GameState;

            /// <summary>
            /// 清理优先级：100（GameState 类缓存的默认层级）
            /// </summary>
            public override int ClearPriority => 100;

            /// <summary>
            /// 方案 A：关闭命中率统计打点
            /// 本缓存是「值存储型」——每次查询都应命中，命中率没有意义；
            /// 且它挂在 BodyPartDef.GetMaxHealth 这个超高频方法上，
            /// 热路径里的 RecordHit / RecordMiss 只会增加统计开销。
            /// </summary>
            public override bool TracksStatistics => false;

            public override void Initialize()
            {
                // 懒加载，首次使用时自动初始化
            }

            public override void Clear()
            {
                lock (factorLock)
                {
                    // V2.1 优化：使用版本号机制实现逻辑清空
                    // 【I8 勘误】原注释称「ConditionalWeakTable 没有 Clear 方法」——
                    // 那是 .NET Framework 时代的事实，本工程目标框架 net10.0 早已提供 Clear()。
                    // 这里仍选「版本号 +1」而非 cache.Clear()，理由是本缓存挂在
                    // BodyPartDef.GetMaxHealth 这条超热路径上，清空时机可能落在绘制/结算中间，
                    // 遍历整表更容易引起抖动；版本号方案是 O(1)，旧条目随 Pawn 被 GC 自动消失。
                    _cacheVersion++;
                    _validFactorCount = 0;
                }
            }

            public override void Refresh()
            {
                Clear();
            }
        }

        #endregion

        #region 常量定义

        private const float MinFactor = 0.05f;

        private const float MaxFactor = 100f;

        private const string StatDefName = "QING_BodyPartMaxHealthFactor";

        #endregion

        #region Def 预筛（方案 A 核心）

        /// <summary>
        /// 会修改 QING_BodyPartMaxHealthFactor 的特性集合
        /// 只有任一 degreeData 的 statOffsets 声明了该 stat 的 TraitDef 才在集合里（当前工程仅 R 档 1 个 + SSR 档 1 个）
        /// </summary>
        private static HashSet<TraitDef> _relevantTraits = [];

        /// <summary>
        /// 会修改 QING_BodyPartMaxHealthFactor 的健康状态集合
        /// 只有任一 stage 的 statOffsets / statFactors 声明了该 stat 的 HediffDef 才在集合里
        /// </summary>
        private static HashSet<HediffDef> _relevantHediffs = [];

        /// <summary>Def 索引是否已构建（懒加载，首次访问时构建）</summary>
        private static volatile bool _defIndexReady;
        private static readonly object indexLock = new();
        private static readonly object factorLock = new();

        /// <summary>全游戏是否存在任何使用该 stat 的 Def（最廉价的全局门）</summary>
        private static bool _anyDefUsesStat;

        /// <summary>
        /// 全局最廉价门：全游戏没有任何 Def 使用该 stat 时返回 false，补丁可直接 return，实现近乎零开销
        /// 首次访问会触发一次性 Def 索引构建
        /// </summary>
        public static bool AnyDefUsesStat
        {
            get
            {
                EnsureDefIndex();
                return _anyDefUsesStat;
            }
        }

        /// <summary>
        /// 判断某个特性是否属于「会改该 stat」的集合（供事件失效过滤使用）
        /// </summary>
        public static bool IsRelevantTrait(TraitDef def)
        {
            if (def == null) return false;

            EnsureDefIndex();

            return _relevantTraits.Contains(def);
        }

        /// <summary>
        /// 判断某个健康状态是否属于「会改该 stat」的集合（供事件失效过滤使用）
        /// </summary>
        public static bool IsRelevantHediff(HediffDef def)
        {
            if (def == null) return false;

            EnsureDefIndex();

            return _relevantHediffs.Contains(def);
        }

        /// <summary>
        /// per-pawn 快速判定：该角色身上是否挂了任何「相关 Def」
        ///
        /// 只有返回 true 的角色才进入后面的精算 + 缓存；
        /// 动物、袭击者、机械体、以及所有不带相关状态的角色都会在这里廉价返回。
        /// 全程无分配、无 GC，可安全用于 GetMaxHealth 这类超高频方法。
        /// </summary>
        public static bool PawnHasAnyRelevantDef(Pawn pawn)
        {
            EnsureDefIndex();

            if (!_anyDefUsesStat || pawn == null) return false;

            // ① 特性：通常只有 2~6 个，HashSet 引用级比较，命中即返回
            var traits = pawn.story?.traits?.allTraits;
            if (traits != null)
            {
                for (int i = 0; i < traits.Count; i++)
                {
                    if (traits[i] is { Suppressed: false, def: not null } trait && _relevantTraits.Contains(trait.def))
                        return true;
                }
            }

            // ② 健康状态：全局确实存在相关 HediffDef 时才扫该角色的 hediff 列表，
            //    且先按 def 预筛（避免为无关 hediff 调用 CurStage）。命中即短路。
            if (_relevantHediffs.Count > 0)
            {
                var hediffs = pawn.health?.hediffSet?.hediffs;
                if (hediffs != null)
                {
                    for (int i = 0; i < hediffs.Count; i++)
                    {
                        if (hediffs[i]?.def != null && _relevantHediffs.Contains(hediffs[i].def))
                            return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// 一次性构建 Def 索引。采用懒加载：首次热路径调用发生在游戏内，此时 Defs 必已加载完毕，
        /// 可避免静态构造期访问 DefDatabase 的初始化顺序问题。
        /// </summary>
        private static void EnsureDefIndex()
        {
            if (_defIndexReady) return;

            // 同线程重入沿用初始空索引。其他线程等完整索引发布后再读。
            if (System.Threading.Monitor.IsEntered(indexLock)) return;
            lock (indexLock)
            {
                if (_defIndexReady) return;

                HashSet<TraitDef> traits = [];
                HashSet<HediffDef> hediffs = [];
                foreach (TraitDef td in DefDatabase<TraitDef>.AllDefsListForReading)
                    if (TraitDefModifiesStat(td))
                        traits.Add(td);

                foreach (HediffDef hd in DefDatabase<HediffDef>.AllDefsListForReading)
                    if (HediffDefModifiesStat(hd))
                        hediffs.Add(hd);

                _relevantTraits = traits;
                _relevantHediffs = hediffs;
                _anyDefUsesStat = traits.Count > 0 || hediffs.Count > 0;
                _defIndexReady = true;
            }
        }

        /// <summary>
        /// 判断某特性的任一 degreeData 是否声明了该 stat（加法或乘法）
        /// 【I4 修复】原实现只查 statOffsets，与下方 HediffDefModifiesStat 的「offsets || factors」
        /// 不对称。TraitDegreeData 在 1.7 确实带 statFactors 字段，
        /// 一旦有人在特性 XML 里写 statFactors，这里会把该特性整条跳过 —— 补丁静默失效、零日志。
        /// </summary>
        private static bool TraitDefModifiesStat(TraitDef def)
        {
            var degrees = def?.degreeDatas;
            if (degrees == null) return false;

            for (int i = 0; i < degrees.Count; i++)
            {
                TraitDegreeData data = degrees[i];
                if (data == null) continue;

                if (HasStatRef(data.statOffsets) || HasStatRef(data.statFactors))
                    return true;
            }

            return false;
        }

        /// <summary>判断某 hediff 的任一 stage 是否声明了该 stat（加法或乘法）</summary>
        private static bool HediffDefModifiesStat(HediffDef def)
        {
            var stages = def?.stages;
            if (stages == null) return false;

            for (int i = 0; i < stages.Count; i++)
            {
                HediffStage stage = stages[i];
                if (stage == null) continue;

                if (HasStatRef(stage.statOffsets) || HasStatRef(stage.statFactors))
                    return true;
            }

            return false;
        }

        /// <summary>判断一组 StatModifier 里是否有条目指向该 stat</summary>
        private static bool HasStatRef(List<StatModifier> mods)
        {
            if (mods == null) return false;

            for (int i = 0; i < mods.Count; i++)
            {
                if (mods[i].stat?.defName == StatDefName) return true;
            }

            return false;
        }

        #endregion

        #region 缓存存储

        /// <summary>
        /// 内部缓存数据结构
        /// 包含计算结果和初始化状态标记
        /// </summary>
        private sealed class CachedFactor
        {
            public float Value = 1f;

            public bool Initialized;

            /// <summary>
            /// 缓存版本号，用于全局清缓存
            /// 与全局 _cacheVersion 不匹配时视为失效
            /// </summary>
            public int Version;
        }

        /// <summary>
        /// 使用 ConditionalWeakTable 存储缓存
        /// 优势：
        /// - 自动跟随Pawn生命周期（弱引用）
        /// - Pawn被GC时自动移除条目
        /// - 线程安全的并发访问
        /// </summary>
        private static readonly ConditionalWeakTable<Pawn, CachedFactor> FactorCache = new();

        /// <summary>
        /// 有效非1因子计数器
        /// 用于精确跟踪当前有多少个Pawn拥有有效的血量乘数
        /// 避免遍历 ConditionalWeakTable（它不支持IEnumerable）
        /// </summary>
        private static int _validFactorCount;

        /// <summary>
        /// 全局缓存版本号
        /// Clear 时版本号 +1，所有已有缓存条目自动失效
        ///
        /// 注：这不是「ConditionalWeakTable 缺少 Clear()」的替代品 —— net10.0 早就有 Clear()。
        /// 选版本号是因为本缓存挂在 BodyPartDef.GetMaxHealth 这条超热路径上：
        /// 版本号自增是 O(1)，而 cache.Clear() 要遍历整表，卡在绘制/结算中间容易引起抖动。
        /// 旧条目会随 Pawn 被 GC 自然消失，语义上等价。
        /// </summary>
        private static int _cacheVersion = 0;

        #endregion

        #region 公共接口

        /// <summary>
        /// 获取Pawn的部位血量乘数（带懒加载）
        /// 首次访问或Invalidate后会自动重新计算
        /// </summary>
        /// <param name="pawn">目标Pawn</param>
        /// <param name="factor">输出的乘数值</param>
        /// <returns>是否存在有效的非1乘数</returns>
        public static bool TryGetFactor(Pawn pawn, out float factor)
        {
            lock (factorLock)
            {
                factor = 1f;

                if (pawn == null) return false;

                // 🛠️ 修复计数器漂移：检测已销毁/已死的 Pawn，清理缓存计数器
                // 说明：原实现只判 pawn.Destroyed，与本注释声明的「已死」不一致 ——
                // 死亡但尚未销毁的 Pawn 会一直占着 _validFactorCount，导致 _validFactorCount 虚高（该前缀下的 ItemCount 会偏大）
                if (pawn.Destroyed || pawn.Dead)
                {
                    // 【I5 修复】必须同时校验版本号：Clear() 只把 _cacheVersion++ 而不清 CWT 条目，
                    // 所以 Clear 之后旧条目的 Initialized 仍是 true。若此时该 Pawn 死亡，
                    // 旧实现会为一条「早已不计入 _validFactorCount」的陈旧条目再减一次 —— 计数器下溢。
                    if (FactorCache.TryGetValue(pawn, out var destroyedCache)
                        && destroyedCache.Initialized
                        && destroyedCache.Version == _cacheVersion)
                    {
                        if (!Mathf.Approximately(ClampFactor(destroyedCache.Value), 1f))
                        {
                            _validFactorCount--;
                        }
                        destroyedCache.Initialized = false;
                        destroyedCache.Value = 1f;
                    }
                    return false;
                }

                var cache = FactorCache.GetOrCreateValue(pawn);

                // 版本号不匹配说明缓存已被全局清空，需要重新计算
                // 方案 A：此处原本的 RecordHit / RecordMiss 已移除（TracksStatistics=false），热路径不再记账
                bool versionMatch = cache.Version == _cacheVersion;

                if (!cache.Initialized || !versionMatch)
                {
                    // 进入本分支说明必然「未初始化」或「版本不匹配」，
                    // 因此旧的初始化状态恒为 false，无需再额外计算 wasInitialized
                    float oldValue = cache.Value;

                    cache.Value = CalculateFactor(pawn);
                    cache.Initialized = true;
                    cache.Version = _cacheVersion;

                    UpdateValidFactorCountForSet(cache.Value, oldValue, false);
                }

                factor = ClampFactor(cache.Value);

                return !Mathf.Approximately(factor, 1f);
            }
        }

        /// <summary>
        /// 标记指定Pawn的缓存为失效状态
        /// 下次TryGetFactor时会自动重新计算
        /// 比直接重算更高效，适用于高频触发的事件
        /// </summary>
        public static void Invalidate(Pawn pawn)
        {
            lock (factorLock)
            {
                if (pawn == null) return;

                if (FactorCache.TryGetValue(pawn, out var cache) && cache.Initialized)
                {
                    if (cache.Version == _cacheVersion)
                        UpdateValidFactorCountForSet(1f, cache.Value, true);
                    cache.Initialized = false;
                }
            }
        }

        /// <summary>
        /// 强制立即重新计算并更新缓存
        /// 用于需要即时生效的场景（如特性变化后立即显示）
        /// </summary>
        public static void SetFactor(Pawn pawn)
        {
            lock (factorLock)
            {
                if (pawn == null || pawn.Destroyed) return;

                var cache = FactorCache.GetOrCreateValue(pawn);

                bool wasInitialized = cache.Initialized && cache.Version == _cacheVersion;
                float oldValue = cache.Value;

                cache.Value = CalculateFactor(pawn);
                cache.Initialized = true;
                cache.Version = _cacheVersion;

                UpdateValidFactorCountForSet(cache.Value, oldValue, wasInitialized);
            }
        }

        /// <summary>
        /// 完全清除指定Pawn的缓存
        /// 从缓存表中移除该Pawn的条目
        /// </summary>
        public static void Clear(Pawn pawn)
        {
            lock (factorLock)
            {
                if (pawn != null)
                {
                    var cache = FactorCache.GetOrCreateValue(pawn);

                    if (cache.Initialized && cache.Version == _cacheVersion && !Mathf.Approximately(ClampFactor(cache.Value), 1f))
                    {
                        _validFactorCount--;
                    }

                    cache.Value = 1f;
                    cache.Initialized = false;
                }
            }
        }

        /// <summary>
        /// 刷新指定Pawn的缓存（如果Pawn无效则清除）
        /// </summary>
        public static void RefreshFromPawn(Pawn pawn)
        {
            if (pawn == null || pawn.Destroyed)
            {
                Clear(pawn);
                return;
            }

            SetFactor(pawn);
        }

        /// <summary>
        /// 手动清理所有已销毁的Pawn缓存（通常不需要调用）
        /// ConditionalWeakTable会自动处理，此方法仅作为安全网
        /// </summary>
        [Obsolete("ConditionalWeakTable会自动管理内存，此方法仅用于调试")]
        public static void CleanupInvalidPawns()
        {

        }

        #endregion

        #region 核心计算逻辑

        /// <summary>
        /// 手动计算Pawn的部位血量乘数
        /// 计算顺序：
        /// 1. 基础值 = 1.0
        /// 2. 累加所有特性的 statOffsets（加法叠加）
        /// 3. 应用所有健康状态的 statOffsets（继续累加）
        /// 4. 应用所有健康状态的 statFactors（乘法叠加）
        /// </summary>
        private static float CalculateFactor(Pawn pawn)
        {
            if (pawn == null) return 1f;

            float factor = 1f;

            ApplyTraitStatModifiers(ref factor, pawn);

            ApplyHediffStatModifiers(ref factor, pawn);

            return factor;
        }

        /// <summary>
        /// 应用所有特性的 statOffsets（加法）与 statFactors（乘法）到因子值
        /// 遍历所有特性，查找对 QING_BodyPartMaxHealthFactor 的修正
        ///
        /// 【I4 修复】原方法名为 ApplyTraitStatOffsets，只处理加法修正；
        /// 而 Hediff 侧（ApplyHediffStatModifiers）一直是 offsets + factors 双通道。
        /// 两侧不对称意味着「特性用 statFactors 写的部位血量倍率」会被静默忽略。
        ///
        /// 【为什么拆成两遍而不是逐个特性交替处理】
        /// 加法与乘法不满足交换律（先 +0.5 再 ×2 ≠ 先 ×2 再 +0.5），
        /// 逐个特性交替会让结果依赖特性在 allTraits 里的顺序 —— 洗特性、加模组都可能改变结果。
        /// 分两遍（先全部加法、再全部乘法）保证与遍历顺序无关。
        /// </summary>
        private static void ApplyTraitStatModifiers(ref float factor, Pawn pawn)
        {
            if (pawn.story?.traits == null) return;

            var allTraits = pawn.story.traits.allTraits;

            if (allTraits == null) return;

            // 第一遍：加法修正
            for (int i = 0; i < allTraits.Count; i++)
            {
                if (allTraits[i] is not { Suppressed: false } trait) continue;
                TraitDegreeData curData = trait.CurrentData;

                if (curData?.statOffsets == null) continue;

                for (int j = 0; j < curData.statOffsets.Count; j++)
                {
                    var offset = curData.statOffsets[j];

                    if (offset.stat != null && offset.stat.defName == StatDefName)
                    {
                        factor += offset.value;
                    }
                }
            }

            // 第二遍：乘法修正
            for (int i = 0; i < allTraits.Count; i++)
            {
                if (allTraits[i] is not { Suppressed: false } trait) continue;
                TraitDegreeData curData = trait.CurrentData;

                if (curData?.statFactors == null) continue;

                for (int j = 0; j < curData.statFactors.Count; j++)
                {
                    var modifier = curData.statFactors[j];

                    if (modifier.stat != null && modifier.stat.defName == StatDefName)
                    {
                        factor *= modifier.value;
                    }
                }
            }
        }

        /// <summary>
        /// 应用所有健康状态的statOffsets和statFactors到因子值
        /// 分别处理加法修正和乘法修正
        /// </summary>
        private static void ApplyHediffStatModifiers(ref float factor, Pawn pawn)
        {
            if (pawn.health?.hediffSet?.hediffs == null) return;

            var hediffs = pawn.health.hediffSet.hediffs;

            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff hediff = hediffs[i];

                if (hediff == null || hediff.def == null) continue;

                HediffStage stage = hediff.CurStage;

                if (stage == null) continue;

                ApplyStageStatOffsets(ref factor, stage);

                ApplyStageStatFactors(ref factor, stage);
            }
        }

        /// <summary>
        /// 应用单个健康状态阶段的statOffsets（加法）
        /// </summary>
        private static void ApplyStageStatOffsets(ref float factor, HediffStage stage)
        {
            if (stage.statOffsets == null) return;

            for (int j = 0; j < stage.statOffsets.Count; j++)
            {
                var offset = stage.statOffsets[j];

                if (offset.stat != null && offset.stat.defName == StatDefName)
                {
                    factor += offset.value;
                }
            }
        }

        /// <summary>
        /// 应用单个健康状态阶段的statFactors（乘法）
        /// </summary>
        private static void ApplyStageStatFactors(ref float factor, HediffStage stage)
        {
            if (stage.statFactors == null) return;

            for (int j = 0; j < stage.statFactors.Count; j++)
            {
                var fac = stage.statFactors[j];

                if (fac.stat != null && fac.stat.defName == StatDefName)
                {
                    factor *= fac.value;
                }
            }
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 更新有效因子计数（用于SetFactor强制重算时）
        /// 处理从无效变为有效、从有效变为无效、保持不变的情况
        /// </summary>
        private static void UpdateValidFactorCountForSet(float newValue, float oldValue, bool wasInitialized)
        {
            bool newIsValid = !Mathf.Approximately(ClampFactor(newValue), 1f);
            bool oldIsValid = wasInitialized && !Mathf.Approximately(ClampFactor(oldValue), 1f);

            if (newIsValid && !oldIsValid)
            {
                _validFactorCount++;
            }
            else if (!newIsValid && oldIsValid)
            {
                _validFactorCount--;
            }
        }

        /// <summary>
        /// 数值钳制和安全检查
        /// 确保返回的因子值在合法范围内
        /// </summary>
        private static float ClampFactor(float factor)
        {
            if (factor <= 0f || float.IsNaN(factor) || float.IsInfinity(factor)) return 1f;

            if (factor < MinFactor) return MinFactor;

            if (factor > MaxFactor) return MaxFactor;

            return factor;
        }

        #endregion
    }
}
