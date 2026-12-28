using RimWorld;
using Verse;
using System.Collections.Generic;
using UnityEngine;
using QING_Traits.CacheSystem;

namespace QING_Traits.PatchSystem.UI
{
    /// <summary>
    /// 特性颜色缓存 - 用于高效管理特性的颜色配置
    /// </summary>
    internal static class TraitColorCache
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

            public override string CacheName => "TraitColorCache";

            public override int ItemCount
            {
                get { lock (syncRoot) return traitColorCache?.Count ?? 0; }
            }

            /// <summary>
            /// 作用域：Settings
            /// 颜色数据本身来自 Def，但「是否启用自定义染色 / 覆盖规则」由模组设置决定，
            /// 因此设置变更时应当重建（原先是在 ModSettings 里手工调 UpdateCache(true)，
            /// 现在可以统一走 CacheRegistry.ClearByScope(CacheScope.Settings) 或 ClearByName）。
            /// </summary>
            public override CacheScope Scope => CacheScope.Settings;

            /// <summary>
            /// 清理优先级：20 —— 属于配置派生层，早于 GameState 层清理
            /// </summary>
            public override int ClearPriority => 20;

            public override void Initialize()
            {
                // 刻意留空（懒加载），与 TraitCache.Initialize() 保持一致。
                //
                // 全量预填的唯一入口是 UpdateCache()，它已在两处按需调用：
                //   · PatchManager_UI.Trait_Label_Patch.Postfix —— GUI 绘制栈内，靠版本号 + 兜底
                //     间隔的守卫做到 O(1) 早退（每帧只比两个 int）；
                //   · ModSettings_模组设置 —— 用户点「重新应用」时传 forceUpdate = true。
                // 再叠一层 GetTraitDefColor 的逐条懒加载，单条颜色最多算一次。
                //
                // 这里若调 UpdateCache()，任何走 Refresh()（= Clear + Initialize）的路径都会
                // 白重建上千条颜色（每个 TraitDef × 每个 degree 一次插值 + 一次稀有度解析），
                // 而重建出来的条目随后又被懒加载原样命中 —— 纯浪费。
            }

            public override void Clear()
            {
                // 统一走 ClearCache：它会递增配置版本号，让下一次访问必然重建
                // （避免「清了字典但没有版本标记」导致后续要等兜底轮询才恢复）
                ClearCache();
            }

            public override void Refresh()
            {
                Clear();
                UpdateCache();
            }
        }

        #endregion

        /// <summary>
        /// 特性颜色缓存
        /// </summary>
        private static readonly object syncRoot = new();
        private static Dictionary<string, Color> traitColorCache;

        /// <summary>
        /// 缓存是否已初始化
        /// </summary>
        private static bool cacheInitialized = false;

        /// <summary>
        /// 上一次更新缓存的游戏刻
        /// </summary>
        private static int lastCacheUpdateTick = 0;

        /// <summary>
        /// 配置版本号：颜色配置/设置发生任何变更时递增（1.7 修复 S2）
        ///
        /// 为什么要版本号：颜色是「模组设置 + TraitDef + 稀有度」的纯派生量，它自己不会随时间
        /// 变化。旧实现靠 60 tick 轮询判断过期，等于每秒无条件全量重建一次
        /// （mod 环境 300~1200 条 × 每条 2 次字符串插值 + 1 次 GetModExtension 反射），
        /// 而这些重建里绝大多数对应的是「颜色根本没改」。
        /// 改成版本号驱动后，只有 ClearCache() 被调用（颜色设置变更的唯一汇聚点
        /// PatchManager_UI_界面管理.ClearAllColorCaches）才会真正重建。
        /// </summary>
        private static int colorConfigVersion = 0;

        /// <summary>
        /// 当前缓存内容所对应的配置版本号（-1 表示尚未构建过）
        /// </summary>
        private static int builtConfigVersion = -1;

        /// <summary>
        /// 兜底重建间隔（6000 刻 = 游戏内 100 秒）
        ///
        /// 版本号是主通道；这里保留一个低频兜底，用于覆盖「设置对象被整体替换」
        /// 「Def 重载 / 模组热重载」等版本号感知不到的极端情况。
        /// 正常游玩时这条路径几乎不会命中。
        /// </summary>
        private const int FALLBACK_REBUILD_INTERVAL = 6000;

        /// <summary>
        /// 静态构造函数 - 确保字段正确初始化
        /// </summary>
        static TraitColorCache()
        {
            try
            {
                traitColorCache = [];
            }
            catch (System.Exception ex)
            {
                LogUtil.Warning($"颜色缓存初始化失败: {ex}");
                traitColorCache = [];
            }
        }

        /// <summary>
        /// 清除颜色缓存
        /// 当颜色设置变更时调用，确保下次访问时重新计算颜色
        /// </summary>
        public static void ClearCache()
        {
            lock (syncRoot)
            {
                // 递增配置版本号：这是让缓存报废的唯一开关（1.7 修复 S2）
                // 调用方不再需要关心「什么时候该重建」，UpdateCache 会自己发现版本不一致
                colorConfigVersion++;

                // 替换新字典引用而非就地Clear，避免与其他线程/重入读取交错
                traitColorCache = [];
                cacheInitialized = false;
                lastCacheUpdateTick = 0;
            }
        }

        /// <summary>
        /// 更新缓存
        /// </summary>
        public static void UpdateCache()
        {
            UpdateCache(false);
        }

        /// <summary>
        /// 更新缓存
        /// </summary>
        /// <param name="forceUpdate">是否强制更新，忽略时间间隔限制</param>
        public static void UpdateCache(bool forceUpdate)
        {
            lock (syncRoot)
            {
                try
                {
                    // 取当前游戏刻。
                    // 1.7 注意：Find.TickManager 已变成 `=> Current.Game.tickManager`（1.6 时代是静态字段），
                    // Current.Game 为空（主菜单、切档间隙）时直接抛 NullReferenceException，
                    // 所以 `if (Find.TickManager != null)` 这种判空在 1.7 已失效 ——
                    // 它会一路落到外层 catch，变成每次调用一条 Warning（而调用点在 GUI 绘制栈上）。
                    // GenTicks.TicksGame 内部先判 Current.Game 为空并返回 0，是 1.7 下安全的写法。
                    int currentTick = GenTicks.TicksGame;

                    // 需要重建的四种情形（1.7 修复 S2，版本号驱动）：
                    //   1. forceUpdate        显式强制
                    //   2. !cacheInitialized  从未构建
                    //   3. 版本号不一致       颜色配置/设置变更过（主通道）
                    //   4. 兜底间隔到期       版本号感知不到的极端情况
                    int version = colorConfigVersion;
                    bool versionChanged = builtConfigVersion != version;
                    bool fallbackDue = cacheInitialized
                        && currentTick - lastCacheUpdateTick >= FALLBACK_REBUILD_INTERVAL;

                    if (!forceUpdate && !versionChanged && cacheInitialized && !fallbackDue)
                        return;

                    // 本地构建新的缓存字典，构建完成后再原子替换共享引用
                    // 避免就地Clear+重建导致：绘制期间若发生重入/交错读取，字典状态被破坏
                    var newCache = new Dictionary<string, Color>();

                    try
                    {
                        // 遍历所有特性定义，缓存颜色配置
                        foreach (var traitDef in DefDatabase<TraitDef>.AllDefs)
                        {
                            if (traitDef == null || string.IsNullOrEmpty(traitDef.defName))
                                continue;

                            if (traitDef.degreeDatas == null || traitDef.degreeDatas.Count == 0)
                                continue;

                            // 为每个degree缓存颜色
                            foreach (var degreeData in traitDef.degreeDatas)
                            {
                                if (degreeData == null) continue;

                                string key = $"{traitDef.defName}_{degreeData.degree}";
                                Color color = GetTraitDefColorInternal(traitDef, degreeData.degree);
                                if (color != Color.clear)
                                {
                                    newCache[key] = color;
                                }
                            }
                        }
                    }
                    catch (System.Exception ex)
                    {
                        // 捕获DefDatabase不可用的异常
                        LogUtil.Warning($"无法访问DefDatabase: {ex}");
                        return;
                    }

                    // 原子替换共享引用（读取方捕获的旧引用不受影响）
                    // 构建期间若设置回调使旧版本失效，留待下次查询重建。
                    if (version != colorConfigVersion) return;
                    traitColorCache = newCache;

                    // 更新缓存状态：记录本次构建对应的配置版本，避免同一版本重复重建
                    cacheInitialized = true;
                    builtConfigVersion = version;
                    lastCacheUpdateTick = currentTick;
                }
                catch (System.Exception ex)
                {
                    // 捕获异常，防止设置页面崩溃
                    LogUtil.Warning($"颜色缓存更新失败: {ex}");
                }
            }
        }

        /// <summary>
        /// 获取特性的颜色
        /// </summary>
        public static Color GetTraitColor(global::RimWorld.Trait trait)
        {
            if (trait == null || trait.def == null)
                return Color.clear;

            return GetTraitDefColor(trait.def, trait.Degree);
        }

        /// <summary>
        /// 获取特性定义的颜色（使用第一个degree的颜色）
        /// </summary>
        public static Color GetTraitDefColor(TraitDef traitDef)
        {
            if (traitDef == null)
                return Color.clear;

            int degree = traitDef.degreeDatas?.Count > 0 ? traitDef.degreeDatas[0].degree : 0;
            return GetTraitDefColor(traitDef, degree);
        }

        /// <summary>
        /// 获取特性定义指定degree的颜色
        /// </summary>
        public static Color GetTraitDefColor(TraitDef traitDef, int degree)
        {
            lock (syncRoot)
            {
                if (traitDef == null)
                    return Color.clear;

                try
                {
                    // 捕获局部引用后再读/写，避免与缓存重建（换引用）操作交错
                    var cache = traitColorCache ??= [];

                    string key = $"{traitDef.defName}_{degree}";

                    // 先尝试从缓存获取
                    if (cache.TryGetValue(key, out Color cachedColor))
                    {
                        CacheManagerImpl.Instance.RecordHit();
                        return cachedColor;
                    }

                    CacheManagerImpl.Instance.RecordMiss();
                    // 从特性定义中获取颜色
                    Color color = GetTraitDefColorInternal(traitDef, degree);

                    // 缓存结果（写入局部引用，若缓存已被替换则写入孤儿字典，无副作用）
                    if (color != Color.clear)
                    {
                        cache[key] = color;
                    }

                    return color;
                }
                catch (System.Exception ex)
                {
                    // 捕获异常，防止设置页面崩溃
                    LogUtil.Warning($"获取特性颜色失败: {ex}");
                    return Color.clear;
                }
            }
        }

        /// <summary>
        /// 内部方法：获取特性定义指定degree的颜色（不经过缓存）
        /// 优先级：用户自定义颜色 > 稀有度颜色
        /// </summary>
        private static Color GetTraitDefColorInternal(TraitDef traitDef, int degree)
        {
            if (traitDef == null)
                return Color.clear;

            string key = $"{traitDef.defName}_{degree}";

            // 优先级1：用户自定义颜色
            if (Qing_Mod.Settings != null)
            {
                var customColors = Qing_Mod.Settings.CustomTraitColors;
                if (customColors != null && customColors.TryGetValue(key, out Color customColor))
                {
                    return customColor;
                }
            }

            // 优先级2：稀有度颜色
            TraitRaritySystem.RarityType rarity = TraitRaritySystem.TraitColorLoader.GetTraitRarityType(traitDef, degree);
            if (rarity != TraitRaritySystem.RarityType.Unset)
            {
                var rarityDef = TraitRaritySystem.TraitRarityDefCache.GetRarityDef(rarity);
                if (rarityDef != null)
                {
                    return rarityDef.GetColor();
                }
            }

            return Color.clear;
        }
    }
}