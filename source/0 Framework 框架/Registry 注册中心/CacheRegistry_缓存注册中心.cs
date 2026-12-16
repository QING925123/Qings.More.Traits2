using System;
using System.Collections.Generic;
using System.Reflection;
using Verse;

namespace QING_Traits.CacheSystem
{
    /// <summary>
    /// 缓存注册中心 - 统一管理所有缓存的生命周期
    /// 
    /// 功能：
    /// 1. 自动发现并注册所有实现 ICacheManager 的缓存
    /// 2. 提供统一的 ClearAll 入口
    /// 3. 输出调试统计信息
    /// 
    /// 使用场景：
    /// - 世界加载时清除所有游戏相关缓存
    /// - 设置变更时刷新相关缓存
    /// - 调试时查看各缓存状态
    /// 
    /// ===== 新增一个缓存的标准规程（三步，缺一不可）=====
    ///   1. 在宿主类内写桥接：private sealed class CacheManagerImpl : QingCacheManagerBase，
    ///      覆写 CacheName / ItemCount / Clear()，按需覆写 Scope、ClearPriority；
    ///      只存值、不存在「命中 / 重算」二选一的「状态存储型」缓存，必须把
    ///      TracksStatistics 覆写为 false（否则设置面板会显示无意义的 0% 命中率）。
    ///      同时暴露 public static CacheManagerImpl Instance { get; } = new();
    ///   2. 把「宿主类型」（最外层那个类，不是嵌套的 CacheManagerImpl）登记到下面的 ExplicitCacheHosts。
    ///   3. 启动一次游戏看日志：若出现「有 N 个缓存通过反射兜底注册」的 Warning，
    ///      说明第 2 步漏了或类型名写错，按日志列出的名字补齐即可。
    /// </summary>
    internal static class CacheRegistry
    {
        #region 私有字段

        /// <summary>
        /// 已注册的缓存管理器列表
        /// </summary>
        private static readonly List<ICacheManager> registeredCaches = [];

        /// <summary>
        /// 是否已完成初始化
        /// volatile：双检锁的可见性保证。若缺少 volatile，锁外读取可能看到
        /// initialized == true 却读不到 registeredCaches 的内容（x64 上概率极低，但属于写法瑕疵）
        /// </summary>
        private static volatile bool initialized = false;

        /// <summary>
        /// 初始化是否已失败
        /// 失败后置位，避免每次调用都重新反射一遍并刷 Error 日志（降级运行）
        /// </summary>
        private static bool initFailed = false;

        /// <summary>
        /// 初始化锁（线程安全）
        /// </summary>
        private static readonly object initLock = new();

        /// <summary>
        /// 清理顺序缓冲列表
        /// 复用同一个实例，避免每次清理都分配新 List
        /// （清理本身是低频操作，但读档 / 开新档 / 批量设置变更会连续触发）
        /// </summary>
        private static readonly List<ICacheManager> clearBuffer = [];

        /// <summary>
        /// 显式登记的缓存宿主类型清单
        ///
        /// 为什么需要它（与下面的反射发现是互补关系，不是替代）：
        ///   1. 反射发现依赖 Assembly.GetTypes()，一旦某个引用 DLL 缺失导致
        ///      ReflectionTypeLoadException，降级路径只能拿到「部分类型」，
        ///      而显式清单完全不依赖程序集扫描，保证核心缓存一定能注册上；
        ///   2. 注册顺序确定化：显式清单先注册，日志与统计面板的顺序稳定可预期；
        ///   3. 这里登记的是「宿主类型」—— 缓存桥接类大多是宿主内的私有嵌套类
        ///      （private sealed class CacheManagerImpl），由下面的
        ///      CollectAndRegisterNestedTypes 递归下探取出，所以只写最外层类型。
        ///
        /// 清单按各缓存的最小 ClearPriority 升序排列，与清理顺序一致，便于对照。
        /// 新增缓存时：推荐登记到这里；即使忘了，反射兜底仍能发现它（只是启动时会打 Warning）。
        /// </summary>
        private static readonly Type[] ExplicitCacheHosts =
        [
            typeof(QING_Traits.TraitRaritySystem.TraitRarityDefCache),              // 10
            typeof(QING_Traits.PatchSystem.UI.TraitColorCache),                     // 20
            typeof(QING_Traits.Patches.Patch_特性心情统一修正),                      // 25
            typeof(QING_Traits.PatchSystem.UI.PatchManager_UI_界面管理),            // 30 / 30
            typeof(QING_Traits.Qing_TraitManager),                                  // 100
            typeof(QING_Traits.Patches.BodyPartHealthFactorCache),                  // 100
            typeof(QING_Traits.Patches.Patch_CompPowerTrader_PowerOutput),          // 101
            typeof(QING_Traits.TraitAbilityUtility),                                // 103
            typeof(QING_Traits.EventBus.Qing_EventCounterCache),     // 105
            typeof(QING_Traits.Qing_DamageLimiterCache),                            // 106
            typeof(QING_Traits.QING_TraitCache),                                    // 110
            typeof(QING_Traits.CompTraitAttackEffect),                              // 112
            typeof(QING_Traits.BondStageState),                                     // 115
            typeof(QING_Traits.GlobalBondScanCache),                                // 120
            typeof(QING_Traits.ImmunityUtility_免疫工具类),                          // 130
            typeof(QING_Traits.QING_HoverRegistry),                                 // 131
            typeof(QING_Traits.QING_WaterStridingRegistry),                         // 149
            typeof(QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理),      // 132 / 133
            typeof(QING_Traits.DigitalGhostTrait),                                  // 134
            typeof(QING_Traits.DigitalGhost_Efficiency_Patch),                      // 135
            typeof(QING_Traits.ConditionCheckers.PawnRecentlyDamagedChecker),       // 136
            typeof(QING_Traits.DeathEffectTracker),                                 // 137
            typeof(QING_Traits.ExplosionTracker),                                   // 138
            typeof(QING_Traits.HediffComp_ProjectileReflection),                    // 139
            typeof(QING_Traits.Patch_肉仆双生妊娠),                                  // 140
            typeof(QING_Traits.ConditionCheckers.ConditionCheckerUtilities),        // 141
            typeof(QING_Traits.MechanistNetwork_NotificationCache),                 // 142
            typeof(QING_Traits.CompAbilityEffect_SelfClone),                        // 143
            typeof(QING_Traits.TechnicalFusion_EMPImmunityNotify),                  // 144
            typeof(QING_Traits.ConditionCheckers.ConditionCheckerBase),             // 145
            typeof(QING_Traits.ThoughtWorker_WZZY_Silver),                          // 146
            typeof(QING_Traits.TraitSortingPatch),                                  // 150
            typeof(QING_Traits.Utilities.ModDetectionUtility)                       // 200
        ];

        #endregion

        #region 公共属性

        /// <summary>
        /// 已注册的缓存数量
        /// </summary>
        public static int CacheCount => registeredCaches.Count;

        /// <summary>
        /// 已注册缓存的只读视图（供模组设置界面展示统计）
        /// 注意：返回的是内部列表本身 —— 调用方只读遍历，不要增删。
        /// 注册请统一走 RegisterCache，避免绕过其中的去重逻辑。
        /// </summary>
        public static IReadOnlyList<ICacheManager> RegisteredCaches => registeredCaches;

        #endregion

        #region 初始化与注册

        /// <summary>
        /// 确保缓存注册中心已初始化
        /// 自动发现程序集中所有实现 ICacheManager 的类并注册
        /// </summary>
        public static void EnsureInitialized()
        {
            // 已成功 或 已确认失败（降级）都直接返回
            if (initialized || initFailed) return;

            lock (initLock)
            {
                if (initialized || initFailed) return;

                try
                {
                    DiscoverAndRegisterCaches();
                    initialized = true;
                }
                catch (Exception ex)
                {
                    // 关键修复：失败必须置位。
                    // 否则每次调用都会重新反射 + 刷一条 Error，
                    // 且因为 initialized 永远为 false，缓存注册保持为空，
                    // ClearAllCaches 变成空转 —— 读档污染防护整体失效且无人察觉。
                    initFailed = true;
                    LogUtil.Error($"[QING_CacheRegistry] 初始化失败，缓存体系降级运行（后续不再重试）: {ex}");
                }
            }
        }

        /// <summary>
        /// 手动注册一个缓存管理器
        /// 注意：RegisterCache 总是从 EnsureInitialized 内部调用，
        /// 因此不在此处再次调用 EnsureInitialized，避免无限递归栈溢出
        /// </summary>
        /// <param name="cache">缓存管理器实例</param>
        public static void RegisterCache(ICacheManager cache)
        {
            if (cache == null) return;

            if (!registeredCaches.Contains(cache))
            {
                registeredCaches.Add(cache);
            }
        }

        /// <summary>
        /// 自动发现并注册所有缓存
        /// 通过反射查找所有实现 ICacheManager 的类型
        /// 
        /// 约定的注册方式（二选一）：
        /// 1. 静态属性 public static ICacheManager Instance（推荐，本项目全部缓存桥接类都用这种）
        /// 2. public 无参构造函数 + Activator.CreateInstance
        /// 两种方式都不满足的类型会在日志中输出 Warning（不再静默漏注册）
        /// </summary>
        private static void DiscoverAndRegisterCaches()
        {
            var assembly = typeof(CacheRegistry).Assembly;
            var cacheInterface = typeof(ICacheManager);

            // ===== 第一轮：显式清单 =====
            // 不依赖程序集扫描 —— 即使下面的 GetTypes 整体失败，核心缓存也已完成注册。
            // 清单里登记的是宿主类型，缓存桥接类作为私有嵌套类由递归下探取出。
            for (int i = 0; i < ExplicitCacheHosts.Length; i++)
            {
                CollectAndRegisterNestedTypes(ExplicitCacheHosts[i], 0);
            }

            int explicitCount = registeredCaches.Count;

            // ===== 第二轮：全程序集反射兜底 =====
            // 目的：发现显式清单里漏登记的缓存（第三方扩展，或本模组将来新增却忘了登记的类型）。
            // GetTypes 本身可能抛 ReflectionTypeLoadException，因此不能写在 foreach 表达式位置
            foreach (var type in GetLoadableTypes(assembly))
            {
                if (type == null) continue;
                if (!cacheInterface.IsAssignableFrom(type)) continue;
                if (type.IsInterface || type.IsAbstract) continue;
                if (type.IsGenericTypeDefinition) continue;

                // 已在显式轮注册过的实例会被 RegisterCache 按引用去重，这里直接跳过告警
                if (TryRegisterFromType(type, cacheInterface)) continue;

                // 走到这里说明两种注册方式都不可用，该缓存会被漏掉。
                // 必须显式告警：否则新增缓存时忘了写 Instance，注册中心不会报错，
                // 只是悄悄少一个 —— 该缓存永远不会被 ClearAllCaches 清空。
                LogUtil.Warning($"[QING_CacheRegistry] {type.FullName} 未提供可用的静态 Instance 属性，" +
                                "已跳过注册（此缓存不会被统一清除，请补充 Instance 或 public 无参构造）");
            }

            // ===== 注册结果自检 =====
            // 「反射补充 > 0」意味着有人新增了缓存桥接类却没登记进 ExplicitCacheHosts。
            // 功能上没问题（反射兜住了），但显式清单也就失去了意义：
            // 一旦该桥接类被重命名 / 搬移，或将来某个引用 DLL 缺失导致反射降级，
            // 它就会静默漏注册 —— 而这个缓存将永远不会被 ClearAllCaches 清空。
            // 因此用 Warning 级别的可见日志（Message 受 ShowDebugLog 门控，默认看不到）。
            int reflectedCount = registeredCaches.Count - explicitCount;
            if (reflectedCount > 0)
            {
                LogUtil.Warning($"[QING_CacheRegistry] 有 {reflectedCount} 个缓存通过反射兜底注册、未登记进 ExplicitCacheHosts：" +
                                $"{CollectReflectedNames(explicitCount)}；请把它们补进显式清单（见类注释的三步规程）");
            }
            else
            {
                LogUtil.Message($"[QING_CacheRegistry] 已注册 {registeredCaches.Count} 个缓存管理器" +
                                $"（显式清单 {explicitCount} 个，反射补充 0 个）");
            }
        }

        /// <summary>
        /// 拼接「显式轮之后才注册进来的缓存名」，供上面的自检告警使用。
        /// 显式轮之后注册的必然是反射兜底补上的（显式轮已按引用去重）。
        /// 用 StringBuilder + 索引循环，避免 LINQ 的 Skip/Select 分配。
        /// </summary>
        /// <param name="startIndex">显式轮结束时的注册数量</param>
        private static string CollectReflectedNames(int startIndex)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = startIndex; i < registeredCaches.Count; i++)
            {
                if (i > startIndex) sb.Append('、');
                sb.Append(registeredCaches[i]?.CacheName ?? "?");
            }
            return sb.ToString();
        }

        /// <summary>
        /// 尝试把一个类型按其约定的单例方式注册为缓存
        ///
        /// 两种约定（二选一）：
        ///   1. 静态属性 Instance（推荐，本项目 32 个桥接类都用这种）
        ///   2. public 无参构造函数（几乎不会命中，因为桥接类都是私有嵌套类）
        /// </summary>
        /// <param name="type">候选类型</param>
        /// <param name="cacheInterface">ICacheManager 类型（避免每轮重复 typeof）</param>
        /// <returns>是否成功注册（或该实例已在册）</returns>
        private static bool TryRegisterFromType(Type type, Type cacheInterface)
        {
            if (type == null)
                return false;

            try
            {
                if (!cacheInterface.IsAssignableFrom(type)) return false;
                if (type.IsInterface || type.IsAbstract) return false;
                if (type.IsGenericTypeDefinition) return false;

                // 优先查找静态 Instance 属性（用于静态缓存类的单例模式）
                var instanceProp = type.GetProperty("Instance",
                    BindingFlags.Static |
                    BindingFlags.Public |
                    BindingFlags.NonPublic);

                if (instanceProp != null && cacheInterface.IsAssignableFrom(instanceProp.PropertyType))
                {
                    var instance = instanceProp.GetValue(null);
                    if (instance is ICacheManager cache)
                    {
                        RegisterCache(cache);
                        return true;
                    }
                }

                // 否则尝试创建实例
                // 注意：GetConstructor(Type.EmptyTypes) 只查找 public 实例构造函数，
                // 本项目各缓存桥接类均为私有嵌套类，私有构造取不到 → 该分支通常会失败
                if (type.GetConstructor(Type.EmptyTypes) != null)
                {
                    var instance = Activator.CreateInstance(type);
                    if (instance is ICacheManager cache)
                    {
                        RegisterCache(cache);
                        return true;
                    }
                }

                return false;
            }
            catch (Exception ex)
            {
                LogUtil.Warning($"[QING_CacheRegistry] 注册缓存 {type.Name} 失败: {ex}");
                return false;
            }
        }

        /// <summary>
        /// 递归下探一个类型的所有嵌套类型，对其中的缓存桥接类逐一尝试注册
        ///
        /// 背景：本项目所有缓存桥接类都是宿主类内的私有嵌套类
        /// （private sealed class CacheManagerImpl），显式清单只登记最外层宿主，
        /// 由本方法把嵌套的第 1、2 层挖出来（实际嵌套深度最深 2 层）。
        /// 深度上限 3 只是防御性措施，避免异常类型图导致无限递归。
        /// </summary>
        /// <param name="host">宿主类型</param>
        /// <param name="depth">当前递归深度</param>
        private static void CollectAndRegisterNestedTypes(Type host, int depth)
        {
            if (host == null || depth > 3)
                return;

            Type[] nestedTypes;
            try
            {
                nestedTypes = host.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic);
            }
            catch (Exception ex)
            {
                LogUtil.Warning($"[QING_CacheRegistry] 枚举 {host.Name} 的嵌套类型失败: {ex}");
                return;
            }

            for (int i = 0; i < nestedTypes.Length; i++)
            {
                TryRegisterFromType(nestedTypes[i], typeof(ICacheManager));
                CollectAndRegisterNestedTypes(nestedTypes[i], depth + 1);
            }
        }

        /// <summary>
        /// 获取程序集中的类型列表，容错处理 ReflectionTypeLoadException
        /// 
        /// 背景：某个引用 DLL 缺失时，Assembly.GetTypes() 会整体抛出异常，
        /// 若不做降级处理，注册中心会一个缓存都注册不上（静默降级为无缓存体系）。
        /// 这里退化为「使用能加载出来的那部分类型」，保证其余缓存仍正常工作。
        /// </summary>
        /// <param name="assembly">目标程序集</param>
        /// <returns>可加载的类型数组（可能少于程序集实际类型数）</returns>
        private static Type[] GetLoadableTypes(Assembly assembly)
        {
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                LogUtil.Warning($"[QING_CacheRegistry] 程序集类型加载不完整，已降级处理: {ex}");

                var loadedTypes = new List<Type>();
                var partialTypes = ex.Types;
                if (partialTypes != null)
                {
                    for (int i = 0; i < partialTypes.Length; i++)
                    {
                        // 加载失败的位置为 null，直接跳过
                        if (partialTypes[i] != null) loadedTypes.Add(partialTypes[i]);
                    }
                }
                return loadedTypes.ToArray();
            }
        }

        #endregion

        #region 统一生命周期管理

        /// <summary>
        /// 清除所有缓存
        /// 在世界加载/新游戏/清档时调用
        /// </summary>
        /// <param name="resetStatistics">
        /// 是否同时重置命中统计，默认 true。
        /// 读档/新游戏时统计应当归零，否则调试面板上看到的命中率是多个存档的累计值。
        /// </param>
        public static void ClearAllCaches(bool resetStatistics = true)
        {
            EnsureInitialized();

            int cleared = ClearMatched(null, resetStatistics);

            if (Qing_Mod.Settings?.ShowDebugLog == true)
            {
                LogUtil.Message($"[QING_CacheRegistry] 已清除 {cleared}/{registeredCaches.Count} 个缓存" +
                                (resetStatistics ? "（统计已重置）" : string.Empty));
            }
        }

        /// <summary>
        /// 按作用域清除缓存
        ///
        /// 用途：只清掉受影响的那一类缓存，而不是全清。
        /// 例：玩家改动模组设置时，只需清 Settings + DefDerived 两类，
        /// 没必要连带丢掉 GameState 里昂贵的全局扫描结果。
        /// </summary>
        /// <param name="scope">目标作用域</param>
        /// <param name="resetStatistics">是否同时重置命中统计</param>
        /// <returns>实际清除的缓存数量</returns>
        public static int ClearByScope(CacheScope scope, bool resetStatistics = true)
        {
            EnsureInitialized();

            int cleared = ClearMatched(cache => cache.Scope == scope, resetStatistics);

            if (Qing_Mod.Settings?.ShowDebugLog == true)
            {
                LogUtil.Message($"[QING_CacheRegistry] 已清除作用域 {scope} 下的 {cleared} 个缓存" +
                                (resetStatistics ? "（统计已重置）" : string.Empty));
            }

            return cleared;
        }

        /// <summary>
        /// 按名称清除单个缓存
        /// 用于替代「代码里手工写 XxxCache.Clear()」这种散落的特例调用
        /// </summary>
        /// <param name="cacheName">缓存名称（ICacheManager.CacheName，全项目需唯一）</param>
        /// <param name="resetStatistics">是否同时重置命中统计</param>
        /// <returns>是否成功找到并清除</returns>
        public static bool ClearByName(string cacheName, bool resetStatistics = true)
        {
            if (string.IsNullOrEmpty(cacheName)) return false;

            EnsureInitialized();

            int cleared = ClearMatched(
                cache => string.Equals(cache.CacheName, cacheName, StringComparison.Ordinal),
                resetStatistics);

            if (cleared == 0)
            {
                LogUtil.Warning($"[QING_CacheRegistry] ClearByName 未找到名为 {cacheName} 的缓存" +
                                "（名称拼错，或该缓存未注册）");
                return false;
            }

            return true;
        }

        /// <summary>
        /// 按清理优先级顺序，对满足条件的缓存执行清除
        ///
        /// 顺序保证：ClearPriority 升序；同优先级保持注册顺序（稳定排序）。
        /// 这样清理顺序不再是「反射返回类型的顺序」这种偶然结果。
        /// </summary>
        /// <param name="predicate">筛选条件，null 表示全部</param>
        /// <param name="resetStatistics">是否同时重置命中统计</param>
        /// <returns>实际清除的缓存数量</returns>
        private static int ClearMatched(Predicate<ICacheManager> predicate, bool resetStatistics)
        {
            BuildClearOrder();

            int cleared = 0;

            try
            {
                for (int i = 0; i < clearBuffer.Count; i++)
                {
                    var cache = clearBuffer[i];
                    if (cache == null) continue;

                    if (predicate != null)
                    {
                        bool matched;
                        try
                        {
                            matched = predicate(cache);
                        }
                        catch (Exception ex)
                        {
                            LogUtil.Warning($"[QING_CacheRegistry] 缓存 {cache.CacheName} 筛选失败: {ex}");
                            continue;
                        }

                        if (!matched) continue;
                    }

                    try
                    {
                        cache.Clear();
                        if (resetStatistics) cache.ResetStatistics();
                        cleared++;
                    }
                    catch (Exception ex)
                    {
                        LogUtil.Warning($"[QING_CacheRegistry] 清除缓存 {cache.CacheName} 失败: {ex}");
                    }
                }
            }
            finally
            {
                // 无论中间是否抛异常都要清空缓冲，避免脏数据影响下一次清理
                clearBuffer.Clear();
            }

            return cleared;
        }

        /// <summary>
        /// 构建本次清理的顺序（ClearPriority 升序）
        ///
        /// 为什么用插入排序：缓存数量是个位数，插入排序天然稳定（同优先级保持注册顺序）且零分配；
        /// List.Sort 用的是不稳定排序，会让同优先级缓存的相对顺序变得不确定。
        /// </summary>
        private static void BuildClearOrder()
        {
            clearBuffer.Clear();
            for (int i = 0; i < registeredCaches.Count; i++)
            {
                clearBuffer.Add(registeredCaches[i]);
            }

            for (int i = 1; i < clearBuffer.Count; i++)
            {
                var current = clearBuffer[i];
                int currentPriority = GetClearPriority(current);
                int j = i - 1;

                while (j >= 0 && GetClearPriority(clearBuffer[j]) > currentPriority)
                {
                    clearBuffer[j + 1] = clearBuffer[j];
                    j--;
                }

                clearBuffer[j + 1] = current;
            }
        }

        /// <summary>
        /// 读取缓存的清理优先级
        /// 未继承 QingCacheManagerBase 的实现没有优先级概念，排到最后（int.MaxValue），
        /// 避免它们插进已排序的缓存之间、打断既有顺序
        /// </summary>
        private static int GetClearPriority(ICacheManager cache)
        {
            return cache is QingCacheManagerBase qingCache ? qingCache.ClearPriority : int.MaxValue;
        }

        #endregion

        #region 调试与统计

        /// <summary>
        /// 重置所有缓存的命中统计（不清除缓存内容）
        ///
        /// 与 ClearAllCaches(resetStatistics: true) 的区别：
        /// 这里只把计数归零，缓存内容原样保留 —— 用于「从此刻开始观察命中率」这类调试场景。
        /// </summary>
        public static void ResetAllStatistics()
        {
            EnsureInitialized();

            for (int i = 0; i < registeredCaches.Count; i++)
            {
                var cache = registeredCaches[i];
                if (cache == null) continue;

                try
                {
                    cache.ResetStatistics();
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"[QING_CacheRegistry] 重置缓存 {cache.CacheName} 统计失败: {ex}");
                }
            }
        }

        /// <summary>
        /// 输出所有缓存的统计信息
        /// </summary>
        public static void LogCacheStatistics()
        {
            EnsureInitialized();

            LogUtil.Message("[QING_CacheRegistry] ===== 缓存统计 =====");
            LogUtil.Message($"[QING_CacheRegistry] 已注册缓存数量: {registeredCaches.Count}");

            long totalHits = 0;
            long totalMisses = 0;
            int trackedCount = 0;

            // 同样使用索引遍历，避免遍历期间集合被修改
            for (int i = 0; i < registeredCaches.Count; i++)
            {
                var cache = registeredCaches[i];
                if (cache == null) continue;

                try
                {
                    int count = cache.ItemCount;
                    string countStr = count >= 0 ? count.ToString() : "N/A";

                    // 【I2 修复】TracksStatistics == false 的缓存根本没有打点
                    //（多为「值存储型，命中率天然 100%」或「挂在超热路径上，记账纯属浪费」两种）。
                    // 旧实现照常输出了「命中 0, 未命中 0, 命中率 N/A」，读者极易误读成
                    // 「这个缓存命中率是 0」；更糟的是它们会把总计的命中率往下拉。
                    // 现在显式标注「统计已关闭」，并且不计入总计。
                    if (!cache.TracksStatistics)
                    {
                        LogUtil.Message($"[QING_CacheRegistry]   {cache.CacheName} [{cache.Scope}]: {countStr} 项, 命中统计已关闭");
                        continue;
                    }

                    long hits = cache.HitCount;
                    long misses = cache.MissCount;
                    double rate = cache.HitRate;

                    totalHits += hits;
                    totalMisses += misses;
                    trackedCount++;

                    string rateStr = (hits + misses) > 0 ? $"{rate:P1}" : "N/A";
                    LogUtil.Message($"[QING_CacheRegistry]   {cache.CacheName} [{cache.Scope}]: {countStr} 项, 命中 {hits}, 未命中 {misses}, 命中率 {rateStr}");
                }
                catch (Exception ex)
                {
                    LogUtil.Message($"[QING_CacheRegistry]   {cache.CacheName}: 统计失败 ({ex})");
                }
            }

            long total = totalHits + totalMisses;
            string totalRateStr = total > 0 ? $"{(double)totalHits / total:P1}" : "N/A";
            // 【I2 修复】明确标出统计覆盖范围 —— 关掉打点的缓存不参与总计，
            // 不标清楚的话，读者会以为这个总命中率覆盖了全部缓存
            LogUtil.Message($"[QING_CacheRegistry] 总计: 命中 {totalHits}, 未命中 {totalMisses}, 总命中率 {totalRateStr}（统计覆盖 {trackedCount}/{registeredCaches.Count} 个缓存，其余未打点）");
            LogUtil.Message("[QING_CacheRegistry] =====================");
        }

        #endregion
    }
}
