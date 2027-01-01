using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;
using Verse;
using QING_Traits.CacheSystem;

namespace QING_Traits.PatchSystem.UI
{
    /// <summary>
    /// 界面管理模块 - 统一处理所有与UI显示相关的补丁
    /// 包括：消息系统、特性颜色、标签显示等
    /// </summary>
    public class PatchManager_UI_界面管理 : IPatchModule
    {
        public string ModuleName => "UI";

    /// <summary>
    /// 模块描述：返回类型名作为英文标识（原中文描述属于死数据，已清理）
    /// </summary>
    public string ModuleDescription => GetType().Name;

        public void Patch(Harmony harmony)
        {
            // 注意：SpawnSetup补丁已统一移至Message模块（Pawn_SpawnSetup_UnifiedPatch）
            // 避免与VTE等mod产生冲突

            // 注册颜色相关补丁
            RegisterColorPatches(harmony);
            TraitMechanismHover.Install(harmony);

            // 注册特性TipString补丁
            harmony.Patch(
                AccessTools.Method(typeof(global::RimWorld.Trait), nameof(global::RimWorld.Trait.TipString)),
                postfix: new HarmonyMethod(typeof(Trait_TipString_Patch), nameof(Trait_TipString_Patch.Postfix))
            );

            // 注册模组设置补丁
            harmony.Patch(
                AccessTools.Method(typeof(ModSettings), nameof(ModSettings.ExposeData)),
                postfix: new HarmonyMethod(typeof(ModSettings_ExposeData_Patch), nameof(ModSettings_ExposeData_Patch.Postfix))
            );

            // 注册机械族面板「能量」列的空值保护
            harmony.Patch(
                AccessTools.Method(typeof(PawnColumnWorker_Energy), nameof(PawnColumnWorker_Energy.DoCell)),
                prefix: new HarmonyMethod(typeof(PawnColumnWorker_Energy_DoCell_Patch), nameof(PawnColumnWorker_Energy_DoCell_Patch.Prefix))
            );
        }

        public void Unpatch(Harmony harmony)
        {
            // 注意：SpawnSetup补丁的移除已在Message模块处理

            TraitMechanismHover.Remove(harmony);
            // 移除颜色相关补丁
            harmony.Unpatch(
                AccessTools.Property(typeof(global::RimWorld.Trait), "Label").GetGetMethod(),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Property(typeof(global::RimWorld.Trait), "LabelCap").GetGetMethod(),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Property(typeof(TraitDegreeData), "LabelCap").GetGetMethod(),
                HarmonyPatchType.Postfix,
                harmony.Id
            );

            // 移除特性TipString补丁
            harmony.Unpatch(
                AccessTools.Method(typeof(global::RimWorld.Trait), nameof(global::RimWorld.Trait.TipString)),
                HarmonyPatchType.Postfix,
                harmony.Id
            );

            harmony.Unpatch(
                AccessTools.Method(typeof(ModSettings), nameof(ModSettings.ExposeData)),
                HarmonyPatchType.Postfix,
                harmony.Id
            );

            // 移除机械族面板「能量」列的空值保护
            harmony.Unpatch(
                AccessTools.Method(typeof(PawnColumnWorker_Energy), nameof(PawnColumnWorker_Energy.DoCell)),
                HarmonyPatchType.Prefix,
                harmony.Id
            );
        }

        /// <summary>
        /// 注册颜色相关补丁
        /// </summary>
        private static void RegisterColorPatches(Harmony harmony)
        {
            try
            {
                // 关键修复：在游戏初始化阶段，如果Settings为null，跳过颜色补丁注册
                // 防止UsefulMarks等mod在静态构造函数中访问时补丁已注册但Settings为null
                if (Qing_Mod.Settings == null)
                {
                    LogUtil.Message("Settings未初始化，跳过颜色补丁注册");
                    return;
                }
                
                // 检查是否启用了强制染色
                if (!Qing_Mod.Settings.ForceColorOverride)
                {
                    LogUtil.Message("强制染色未启用，跳过颜色补丁注册");
                    return;
                }

                // 注册 Trait.Label 补丁
                harmony.Patch(
                    AccessTools.Property(typeof(global::RimWorld.Trait), "Label").GetGetMethod(),
                    postfix: new HarmonyMethod(typeof(Trait_Label_Patch), nameof(Trait_Label_Patch.Postfix))
                );

                // 注册 Trait.LabelCap 补丁
                harmony.Patch(
                    AccessTools.Property(typeof(global::RimWorld.Trait), "LabelCap").GetGetMethod(),
                    postfix: new HarmonyMethod(typeof(Trait_LabelCap_Patch), nameof(Trait_LabelCap_Patch.Postfix))
                );

                // 注册 TraitDegreeData.LabelCap 补丁
                harmony.Patch(
                    AccessTools.Property(typeof(TraitDegreeData), "LabelCap").GetGetMethod(),
                    postfix: new HarmonyMethod(typeof(TraitDegreeData_LabelCap_Patch), nameof(TraitDegreeData_LabelCap_Patch.Postfix))
                );
            }
            catch (Exception ex)
            {
                LogUtil.Error($"颜色补丁注册失败: {ex}");
            }
        }

        /// <summary>
        /// 运行时重新应用颜色补丁（用于设置变更时）
        /// </summary>
        public static void ReapplyColorPatches()
        {
            try
            {
                // 复用主干通道实例：本模块与主干共用同一个 Harmony ID，
                // 自行 new 出来的实例虽 ID 相同但对象不同，会让 Unpatch 的按 ID 语义出现歧义
                Harmony harmony = PatchRegistry.MainHarmony;

                // 先移除所有颜色补丁
                harmony.Unpatch(
                    AccessTools.Property(typeof(global::RimWorld.Trait), "Label").GetGetMethod(),
                    HarmonyPatchType.Postfix,
                    harmony.Id
                );
                harmony.Unpatch(
                    AccessTools.Property(typeof(global::RimWorld.Trait), "LabelCap").GetGetMethod(),
                    HarmonyPatchType.Postfix,
                    harmony.Id
                );
                harmony.Unpatch(
                    AccessTools.Property(typeof(TraitDegreeData), "LabelCap").GetGetMethod(),
                    HarmonyPatchType.Postfix,
                    harmony.Id
                );

                // 重新注册颜色补丁
                RegisterColorPatches(harmony);

                // 清除所有颜色缓存
                ClearAllColorCaches();

                LogUtil.Message("颜色补丁已重新应用");
            }
            catch (Exception ex)
            {
                LogUtil.Error($"重新应用颜色补丁失败: {ex}");
            }
        }

        /// <summary>
        /// 清除所有颜色相关缓存
        /// 当颜色设置变更时调用，确保所有UI都能立即显示新颜色
        /// </summary>
        public static void ClearAllColorCaches()
        {
            // 清除 Trait.Label 补丁的缓存
            Trait_Label_Patch.ClearColorCache();

            // 清除 Trait.LabelCap 补丁的缓存（角色面板等主要显示路径）
            Trait_LabelCap_Patch.ClearColorCache();

            // 清除 TraitDegreeData.LabelCap 补丁的缓存
            TraitDegreeData_LabelCap_Patch.ClearColorCache();

            // 清除 TraitColorCache 缓存
            TraitColorCache.ClearCache();

            // 清除特性排序的稀有度权重缓存与排序结果缓存（颜色/自定义稀有度变更后立即失效）
            TraitSortingPatch.ClearSortCaches();

            // 【I7 修复】TraitColorLoader 内部还有一份独立的 listRarityCache
            //（由 TraitRarityListDef 解析而来），上面三个 ClearColorCache / ClearCache 都不碰它。
            // 不清它就会出现「改了稀有度或染色设置，颜色不跟着变，必须重启游戏」。
            // 用全限定名调用，避免为本文件引入额外的 using 依赖。
            QING_Traits.TraitRaritySystem.TraitColorLoader.InvalidateRarityListCache();
        }

        /// <summary>
        /// 节流错误日志：用于GUI绘制栈内的补丁兜底
        /// 同类异常最多每5秒记录一次，避免异常刷屏影响日志可读性
        /// </summary>
        private static float _lastPatchErrorLogTime = -100f;
        private static void LogPatchError(string context, Exception ex)
        {
            if (Time.realtimeSinceStartup - _lastPatchErrorLogTime < 5f) return;
            _lastPatchErrorLogTime = Time.realtimeSinceStartup;
            LogUtil.Error($"{context} 异常已拦截（防止GUI绘制栈崩溃）：{ex}");
        }

        // 补丁可能在加载线程注册，不能用注册或首次调用的线程身份判定 UI 线程。
        private static bool IsOnUiThread() => UnityData.IsInMainThread;

        /// <summary>
        /// 补丁：在 ModSettings 读取完成后应用设置
        /// 注意：主要的设置应用逻辑已移至 Qing_Mod 构造函数中的 LongEventHandler.ExecuteWhenFinished()
        /// 此补丁作为备用，确保在存档加载时也能正确应用设置
        /// </summary>
        public static class ModSettings_ExposeData_Patch
        {
            public static void Postfix(ModSettings __instance)
            {
                // 确保是 Qing_ModSettings 类型
                if (__instance is not Qing_ModSettings qingSettings) return;

                // 在读取数据后应用设置
                // Scribe.mode 可能为 PostLoadInit 或 LoadingVars
                if (Scribe.mode == LoadSaveMode.PostLoadInit || Scribe.mode == LoadSaveMode.LoadingVars)
                {
                    // 存档加载时重新应用设置
                    qingSettings.ApplySettings();
                    qingSettings.ApplyPriceSettings();
                    qingSettings.ApplyColorSettings();

                    if (qingSettings.ShowDebugLog)
                        LogUtil.Message("存档加载完成，已重新应用控制面板设置");
                }
            }
        }

        /// <summary>
        /// 补丁：特性标签颜色修改
        /// </summary>
        public static class Trait_Label_Patch
        {
            #region ICacheManager 桥接实现

            private sealed class CacheManagerImpl : QingCacheManagerBase
            {
                public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

                public override string CacheName => "TraitLabelCache";

                public override int ItemCount => labelFinalCache?.Count ?? 0;

                public override CacheScope Scope => CacheScope.DefDerived;

                public override int ClearPriority => 30;

                public override void Initialize()
                {
                }

                public override void Clear()
                {
                    // 替换新字典引用而非就地Clear，避免与其他线程/重入读取交错
                    labelFinalCache = [];
                }

                public override void Refresh()
                {
                    Clear();
                }
            }

            #endregion

            // 最终结果缓存：对象引用哈希 -> 着色后的完整字符串（与 Trait_LabelCap_Patch 同款策略）
            private static volatile Dictionary<int, string> labelFinalCache = [];

            public static void Postfix(global::RimWorld.Trait __instance, ref string __result)
            {
                // 兜底保护：此补丁运行在GUI绘制栈内，任何异常都会导致IMGUI状态失衡并逐帧刷屏
                try
                {
                    // 跨线程保护：与 Trait_LabelCap_Patch 相同，后台线程直接跳过，避免并发写字典
                    if (!IsOnUiThread())
                        return;

                    if (__instance == null || Qing_Mod.Settings == null)
                        return;

                    // 配置版本号守卫极轻（一次静态字段比较）；版本变化时才真正重建颜色表
                    TraitColorCache.UpdateCache();

                    int objHash = RuntimeHelpers.GetHashCode(__instance);
                    var finalCache = labelFinalCache;

                    // 快速路径：命中缓存直接返回，跳过 StripTags + Colorize 两次分配
                    if (finalCache.TryGetValue(objHash, out string finalResult))
                    {
                        CacheManagerImpl.Instance.RecordHit();
                        __result = finalResult;
                        return;
                    }

                    CacheManagerImpl.Instance.RecordMiss();

                    // 获取颜色
                    Color color = TraitColorCache.GetTraitColor(__instance);

                    // 检查是否需要颜色化（避免透明色的情况）
                    if (color != Color.clear)
                    {
                        string colored = __result.StripTags().Colorize(color);
                        finalCache[objHash] = colored;
                        __result = colored;
                    }
                }
                catch (Exception ex)
                {
                    // 拦截异常，绝不抛出GUI绘制栈（节流记录，避免刷屏）
                    LogPatchError(nameof(Trait_Label_Patch), ex);
                }
            }

            /// <summary>
            /// 清除特性标签颜色缓存
            /// 当颜色设置变更时调用
            /// </summary>
            public static void ClearColorCache()
            {
                labelFinalCache = [];
            }
        }

        /// <summary>
        /// 补丁：特性标签颜色修改（LabelCap）
        /// 
        /// 性能优化：
        /// 1. 基于对象哈希的永久缓存，避免重复 StripTags + Colorize
        /// 2. 设置状态缓存，减少每帧属性访问
        /// </summary>
        public static class Trait_LabelCap_Patch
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

                public override string CacheName => "TraitLabelCapCache";

                public override int ItemCount => labelFinalCache?.Count ?? 0;

                /// <summary>
                /// 作用域：DefDerived —— 缓存内容只取决于 TraitDef 的文本与颜色配置
                /// </summary>
                public override CacheScope Scope => CacheScope.DefDerived;

                /// <summary>
                /// 清理优先级：30 —— Def 派生层，排在稀有度缓存（10）之后
                /// </summary>
                public override int ClearPriority => 30;

                public override void Initialize()
                {
                    // 这个缓存是懒加载的，不需要主动初始化
                }

                public override void Clear()
                {
                    // 替换新字典引用而非就地Clear，避免与其他线程/重入读取交错
                    labelFinalCache = [];
                }

                public override void Refresh()
                {
                    Clear();
                }
            }

            #endregion

            // 最终结果缓存：对象哈希 -> 着色后的完整字符串
            // 注意：不就地Clear，清空时直接替换新字典引用（防止GUI绘制期间读写竞态）
            private static volatile Dictionary<int, string> labelFinalCache = [];
            
            // 设置状态缓存（使用真实时间，避免游戏暂停时TicksGame不走导致重检失效）
            private static bool cachedForceColor = false;
            private static float lastSettingsCheckRealTime = 0f;

            public static void Postfix(global::RimWorld.Trait __instance, ref string __result)
            {
                // 兜底保护：此补丁运行在GUI绘制栈内，任何异常都会导致IMGUI状态失衡并逐帧刷屏
                try
                {
                    // 跨线程保护：颜色缓存字典非线程安全，只允许UI主线程读写。
                    // RimTalk等模组会在后台线程读取 Trait.LabelCap，若在此着色会与主线程并发
                    // 写字典，撕裂Dictionary内部结构抛NullReferenceException，故后台线程直接跳过着色。
                    if (!IsOnUiThread())
                        return;

                    // 关键修复：在游戏初始化阶段，如果Settings为null，直接返回
                    // 防止UsefulMarks等mod在初始化阶段访问时抛出NullReferenceException
                    if (Qing_Mod.Settings == null)
                        return;

                    // 每1秒（真实时间）检查一次设置缓存
                    // 使用真实时间而非TicksGame：游戏暂停时TicksGame不走，会导致设置变更后缓存不刷新
                    if (Time.realtimeSinceStartup - lastSettingsCheckRealTime > 1f)
                    {
                        cachedForceColor = Qing_Mod.Settings?.ForceColorOverride == true;
                        lastSettingsCheckRealTime = Time.realtimeSinceStartup;
                        // 关闭强制染色时，直接替换新字典（而非就地Clear，避免读写竞态）
                        if (!cachedForceColor) labelFinalCache = [];
                    }

                    if (!cachedForceColor) return;

                    // 基于对象引用的快速查找键
                    int objHash = RuntimeHelpers.GetHashCode(__instance);

                    // 捕获局部引用后再读，避免与清空（换引用）操作交错
                    var finalCache = labelFinalCache;

                    // 快速路径：从缓存获取最终结果
                    if (finalCache.TryGetValue(objHash, out string finalResult))
                    {
                        CacheManagerImpl.Instance.RecordHit();
                        __result = finalResult;
                        return;
                    }

                    CacheManagerImpl.Instance.RecordMiss();
                    // 获取颜色并应用
                    Color color = TraitColorCache.GetTraitColor(__instance);

                    if (color != Color.clear)
                    {
                        string colored = __result.StripTags().Colorize(color);
                        finalCache[objHash] = colored;
                        __result = colored;
                    }
                }
                catch (Exception ex)
                {
                    // 拦截异常，绝不抛出GUI绘制栈（节流记录，避免刷屏）
                    LogPatchError(nameof(Trait_LabelCap_Patch), ex);
                }
            }

            /// <summary>
            /// 清除特性标签颜色缓存
            /// 当颜色设置变更时调用
            /// </summary>
            public static void ClearColorCache()
            {
                labelFinalCache = [];
            }
        }

        /// <summary>
        /// 补丁：TraitDegreeData.LabelCap 属性颜色修改
        /// 用于支持 Character Editor 等直接访问 TraitDegreeData.LabelCap 的模组
        /// 
        /// 性能优化说明：
        /// 1. 使用静态字典缓存 degreeData -> TraitDef 映射，避免 O(n×m) 遍历
        /// 2. 缓存着色后的最终结果，避免重复的 StripTags + Colorize 操作
        /// 3. 快速路径：如果 __result 已包含颜色标签且匹配缓存，直接返回
        /// </summary>
        public static class TraitDegreeData_LabelCap_Patch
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

                public override string CacheName => "TraitDegreeLabelCapCache";

                /// <summary>
                /// 条目数口径：与其它缓存统一为「缓存当前持有的记录总条数」。
                /// 本缓存持有两个并行字典（着色文本 + degree→TraitDef 映射），
                /// 因此两者相加，而不是只统计其中一个。
                /// </summary>
                public override int ItemCount =>
                    (degreeLabelFinalCache?.Count ?? 0) +
                    (degreeDataToTraitDefCache?.Count ?? 0);

                /// <summary>
                /// 作用域：DefDerived —— degreeData 到 TraitDef 的映射与着色文本都只取决于 Def
                /// </summary>
                public override CacheScope Scope => CacheScope.DefDerived;

                /// <summary>
                /// 清理优先级：30 —— Def 派生层，排在稀有度缓存（10）之后
                /// </summary>
                public override int ClearPriority => 30;

                public override void Initialize()
                {
                    // 这个缓存是懒加载的，不需要主动初始化
                }

                public override void Clear()
                {
                    // 替换新字典引用而非就地Clear，避免与其他线程/重入读取交错
                    degreeLabelFinalCache = [];
                    degreeDataToTraitDefCache = null;
                }

                public override void Refresh()
                {
                    Clear();
                }
            }

            #endregion

            // 最终结果缓存：对象哈希 -> 着色后的完整字符串
            // 注意：不就地Clear，清空时直接替换新字典引用（防止GUI绘制期间读写竞态）
            private static volatile Dictionary<int, string> degreeLabelFinalCache = [];

            // TraitDegreeData -> TraitDef 映射缓存（避免每次调用都遍历所有Def）
            private static volatile Dictionary<TraitDegreeData, TraitDef> degreeDataToTraitDefCache;

            // 设置状态缓存（使用真实时间，避免游戏暂停时TicksGame不走导致重检失效）
            private static bool cachedForceColor = false;
            private static float lastSettingsCheckRealTime = 0f;

            public static void Postfix(TraitDegreeData __instance, ref string __result)
            {
                // 兜底保护：此补丁运行在GUI绘制栈内，任何异常都会导致IMGUI状态失衡并逐帧刷屏
                try
                {
                    // 跨线程保护：颜色缓存字典非线程安全，只允许UI主线程读写。
                    // 崩溃日志确认：RimTalkMoodReactions的后台任务经 Trait.LabelCap →
                    // TraitDegreeData.LabelCap 进入本补丁，与主线程并发写字典导致
                    // Dictionary.TryInsert 抛NullReferenceException，后台线程直接跳过着色。
                    if (!IsOnUiThread())
                        return;

                    // 关键修复：在游戏初始化阶段，如果Settings为null，直接返回
                    // 防止UsefulMarks等mod在初始化阶段访问时抛出NullReferenceException
                    if (Qing_Mod.Settings == null)
                        return;

                    // 关键修复：在剧本编辑器等非游戏运行状态下，直接返回
                    // 避免在非游戏状态下访问可能为 null 的游戏对象
                    if (Current.ProgramState != ProgramState.Playing)
                    {
                        return;
                    }

                    // 每1秒（真实时间）检查一次设置缓存
                    // 使用真实时间而非TicksGame：游戏暂停时TicksGame不走，会导致设置变更后缓存不刷新
                    if (Time.realtimeSinceStartup - lastSettingsCheckRealTime > 1f)
                    {
                        cachedForceColor = Qing_Mod.Settings?.ForceColorOverride == true;
                        lastSettingsCheckRealTime = Time.realtimeSinceStartup;
                        // 关闭强制染色时，直接替换新字典（而非就地Clear，避免读写竞态）
                        if (!cachedForceColor) degreeLabelFinalCache = [];
                    }

                    // 快速返回：如果强制染色关闭
                    if (!cachedForceColor) return;

                    // 生成快速查找键（基于对象引用，稳定唯一）
                    int objHash = RuntimeHelpers.GetHashCode(__instance);

                    // 捕获局部引用后再读，避免与清空（换引用）操作交错
                    var finalCache = degreeLabelFinalCache;

                    // 快速路径1：从最终结果缓存获取（O(1)，完全跳过后续逻辑）
                    if (finalCache.TryGetValue(objHash, out string finalResult))
                    {
                        CacheManagerImpl.Instance.RecordHit();
                        __result = finalResult;
                        return;
                    }

                    CacheManagerImpl.Instance.RecordMiss();
                    // 初始化映射缓存（只执行一次；构建失败会保留未初始化状态，下次重试）
                    if (degreeDataToTraitDefCache == null) InitializeDegreeDataCache();

                    // 捕获局部引用后再读，避免与重建（换引用）操作交错
                    var mappingCache = degreeDataToTraitDefCache;
                    if (mappingCache == null || !mappingCache.TryGetValue(__instance, out TraitDef traitDef)) return;

                    // 获取目标颜色
                    Color color = GetTargetColor(traitDef.defName, __instance.degree);

                    // 应用颜色并缓存
                    if (color != Color.clear)
                    {
                        string colored = __result.StripTags().Colorize(color);
                        finalCache[objHash] = colored;
                        __result = colored;
                    }
                }
                catch (Exception ex)
                {
                    // 拦截异常，绝不抛出GUI绘制栈（节流记录，避免刷屏）
                    LogPatchError(nameof(TraitDegreeData_LabelCap_Patch), ex);
                }
            }

            /// <summary>
            /// 获取特性的目标颜色（内联方法避免方法调用开销）
            /// </summary>
            private static Color GetTargetColor(string defName, int degree)
            {
                string colorKey = $"{defName}_{degree}";

                // 优先级1：用户自定义颜色（添加空值检查）
                // 修复UsefulMarks兼容性问题：在游戏初始化阶段Qing_Mod.Settings可能为null
                if (Qing_Mod.Settings != null)
                {
                    var customColors = Qing_Mod.Settings.CustomTraitColors;
                    if (customColors != null && customColors.TryGetValue(colorKey, out Color customColor))
                        return customColor;
                }

                // 优先级2：稀有度颜色
                TraitRaritySystem.RarityType rarity = TraitRaritySystem.TraitColorLoader.GetTraitRarityType(
                    DefDatabase<TraitDef>.GetNamedSilentFail(defName), degree);
                
                if (rarity != TraitRaritySystem.RarityType.Unset)
                {
                    var rarityDef = TraitRaritySystem.TraitRarityDefCache.GetRarityDef(rarity);
                    return rarityDef?.GetColor() ?? Color.clear;
                }

                return Color.clear;
            }

            /// <summary>
            /// 初始化 TraitDegreeData -> TraitDef 映射缓存
            /// </summary>
            private static void InitializeDegreeDataCache()
            {
                try
                {
                    // 本地构建新的映射，构建完成后再原子替换共享引用
                    // 避免就地Clear+重建导致：GUI绘制期间若发生重入/交错读取，字典状态被破坏
                    var newMapping = new Dictionary<TraitDegreeData, TraitDef>();

                    // 防御性检查：确保Def数据库已加载
                    // 防止在游戏初始化阶段DefDatabase<TraitDef>.AllDefs为空或未完全加载
                    if (!DefDatabase<TraitDef>.AllDefs.Any())
                    {
                        return;
                    }

                    foreach (TraitDef traitDef in DefDatabase<TraitDef>.AllDefs)
                    {
                        if (traitDef?.degreeDatas == null) continue;

                        foreach (TraitDegreeData data in traitDef.degreeDatas)
                        {
                            if (data != null && !newMapping.ContainsKey(data))
                                newMapping[data] = traitDef;
                        }
                    }

                    // 原子替换引用（读取方捕获的旧引用不受影响）
                    degreeDataToTraitDefCache = newMapping;
                }
                catch (Exception ex)
                {
                    // DefDatabase 可能尚未完全加载或正在被其他mod修改，保留未初始化状态下次重试
                    LogPatchError("InitializeDegreeDataCache", ex);
                }
            }

            /// <summary>
            /// 清除特性标签颜色缓存
            /// 当颜色设置变更时调用
            /// </summary>
            public static void ClearColorCache()
            {
                // 替换新字典引用而非就地Clear，避免与其他线程/重入读取交错
                degreeLabelFinalCache = [];
                degreeDataToTraitDefCache = null;
            }
        }

        /// <summary>
        /// 补丁：特性UI显示增强
        /// 为特性的鼠标悬停信息添加附加的热情、被禁用的技能和免疫的健康状态
        /// </summary>
        public static class Trait_TipString_Patch
        {
            // 默认关闭时不分配列表。只读指标，绝不调用 Check 或派发奖励。
            private static void AppendProgress(TraitDef traitDef, Pawn pawn, ref string text)
            {
                var apps = traitDef.GetModExtension<TraitHediffExtension>()?.hediffApplications;
                if (apps == null) return;
                List<ConditionCheckers.CheckerProgress> rows = null;
                foreach (var app in apps)
                {
                    if (app?.showCheckerProgress != true) continue;
                    foreach (var cfg in app.GetCheckerConfigs())
                    {
                        if (string.IsNullOrEmpty(cfg.CheckerId)) continue;
                        var checker = ConditionCheckers.CheckerParameterFactory.Handles(cfg.CheckerId)
                            ? ConditionCheckers.CheckerParameterFactory.Create(cfg.CheckerId, cfg.Parameters, cfg.MixedParameters)
                            : ConditionCheckers.ConditionCheckerRegistry.GetChecker(cfg.CheckerId) as ConditionCheckers.ConditionCheckerBase;
                        if (checker is ConditionCheckers.ICheckerProgress progress && checker.IsEnabled && checker.PassesFilter(pawn))
                            progress.CollectProgress(pawn, rows ??= []);
                    }
                }
                if (rows == null || rows.Count == 0) return;
                var buffer = new StringBuilder(text);
                buffer.AppendLine().AppendLine().Append("QING_CheckProgress_Title".Translate().AsTipTitle().ToString());
                foreach (var row in rows)
                {
                    buffer.AppendLine().Append(("QING_CheckProgress_" + row.Metric).Translate().ToString());
                    if (row.Subject != null)
                        buffer.Append(' ').Append(row.Subject.label.NullOrEmpty() ? row.Subject.defName : row.Subject.LabelCap.ToString());
                    int filled = row.Reached ? 10 : Math.Min(9, (int)(row.Fraction * 10));
                    buffer.AppendLine().Append('[').Append('=', filled).Append('.', 10 - filled).Append("] ")
                        .Append(row.Value.ToString("0.##")).Append(" / ").Append(row.Target.ToString("0.##"));
                }
                text = buffer.ToString();
            }

            /// <summary>
            /// 缓存所有WorkTags枚举值，避免Enum.GetValues每次分配数组
            /// </summary>
            private static readonly WorkTags[] CachedWorkTags = (WorkTags[])Enum.GetValues(typeof(WorkTags));

            /// <summary>
            /// 特性提示字符串的后置补丁
            /// </summary>
            /// <param name="__instance">特性实例</param>
            /// <param name="__0">原版 TipString 的角色参数，预览可能为空。</param>
            /// <param name="__result">原始提示字符串</param>
            [HarmonyPostfix]
            public static void Postfix(global::RimWorld.Trait __instance, Pawn __0, ref string __result)
            {
                if (__instance == null)
                    return;

                TraitDef traitDef = __instance.def;
                if (traitDef == null)
                    return;

                // 进度由特性 XML 单独开启，不依赖额外信息五项开关。
                if (__0 != null && Current.Game != null)
                    AppendProgress(traitDef, __0, ref __result);

                // 检查设置是否启用显示
                Qing_ModSettings settings = Qing_Mod.Settings;
                if (settings == null)
                    return;

                // 优化：五个附加项全关时直接返回，不再分配 StringBuilder
                bool anyEnabled = settings.ShowForcedPassions
                    || settings.ShowDisabledWorkTags
                    || settings.ShowImmuneHediffs
                    || settings.ShowConflictingTraits
                    || settings.ShowTraitPoolTags;
                if (!anyEnabled)
                    return;

                // 防止重复添加：检查结果中是否已经包含我们的翻译键
                if (__result.Contains("QING_Trait_"))
                    return;

                // 优化：惰性创建 StringBuilder，仅在确实要追加内容时才分配
                StringBuilder sb = null;
                bool addedAnyContent = false;

                // 添加附加的热情信息
                if (settings.ShowForcedPassions && !traitDef.forcedPassions.NullOrEmpty())
                {
                    sb ??= new StringBuilder(__result);
                    sb.AppendLine();
                    sb.AppendLine();
                    sb.AppendLine("QING_Trait_ForcedPassions".Translate().AsTipTitle().ToString());

                    foreach (SkillDef skillDef in traitDef.forcedPassions)
                    {
                        if (skillDef != null)
                        {
                            sb.AppendLine(" - " + skillDef.LabelCap);
                        }
                    }
                    addedAnyContent = true;
                }

                // 添加被禁用的技能信息
                if (settings.ShowDisabledWorkTags && traitDef.disabledWorkTags != WorkTags.None)
                {
                    sb ??= new StringBuilder(__result);
                    if (addedAnyContent)
                    {
                        sb.AppendLine();
                    }
                    else
                    {
                        sb.AppendLine();
                        sb.AppendLine();
                    }
                    sb.AppendLine("QING_Trait_DisabledWorkTags".Translate().AsTipTitle().ToString());

                    // 遍历所有可能的WorkTags值
                    foreach (WorkTags workTag in CachedWorkTags)
                    {
                        if (workTag != WorkTags.None && traitDef.disabledWorkTags.HasFlag(workTag))
                        {
                            // 使用WorkTags的翻译键获取中文名称
                            string workTagLabel = ("WorkTag_" + workTag).Translate().ToString();
                            sb.AppendLine(" - " + workTagLabel);
                        }
                    }
                    addedAnyContent = true;
                }

                // 添加免疫健康状态信息
                if (settings.ShowImmuneHediffs)
                {
                    var immunityExtension = traitDef.GetModExtension<TraitHediffImmunityExtension>();
                    if (immunityExtension != null && immunityExtension.immuneHediffs != null && immunityExtension.immuneHediffs.Count > 0)
                    {
                        sb ??= new StringBuilder(__result);
                        if (addedAnyContent)
                        {
                            sb.AppendLine();
                        }
                        else
                        {
                            sb.AppendLine();
                            sb.AppendLine();
                        }
                        sb.AppendLine("QING_Trait_ImmuneHediffs".Translate().AsTipTitle().ToString());

                        // 直接写入StringBuilder，避免中间List分配
                        foreach (HediffDef hediffDef in immunityExtension.immuneHediffs)
                        {
                            if (hediffDef != null)
                            {
                                if (sb.Length > 0 && sb[sb.Length - 1] != '\n')
                                    sb.AppendLine();
                                sb.Append(hediffDef.LabelCap);
                            }
                        }
                    }
                }

                // 添加互斥特性信息
                if (settings.ShowConflictingTraits && traitDef.conflictingTraits != null && traitDef.conflictingTraits.Count > 0)
                {
                    sb ??= new StringBuilder(__result);
                    if (addedAnyContent)
                    {
                        sb.AppendLine();
                    }
                    else
                    {
                        sb.AppendLine();
                        sb.AppendLine();
                    }
                    sb.AppendLine("QING_Trait_ConflictingTraits".Translate().AsTipTitle().ToString());

                    // 直接写入StringBuilder，避免中间List分配
                    bool firstConflict = true;
                    foreach (TraitDef conflictingDef in traitDef.conflictingTraits)
                    {
                        if (conflictingDef != null)
                        {
                            // 尝试获取第一个degree的标签
                            if (conflictingDef.degreeDatas != null && conflictingDef.degreeDatas.Count > 0)
                            {
                                string label = conflictingDef.degreeDatas[0].LabelCap;
                                if (!string.IsNullOrEmpty(label))
                                {
                                    if (!firstConflict) sb.AppendLine();
                                    sb.Append(" - " + label);
                                    firstConflict = false;
                                    continue;
                                }
                            }

                            // 如果degree标签为空，使用特性定义的标签
                            string traitLabel = conflictingDef.LabelCap;

                            // 如果特性标签也为空，使用defName
                            if (string.IsNullOrEmpty(traitLabel))
                            {
                                traitLabel = conflictingDef.defName;
                            }

                            if (!firstConflict) sb.AppendLine();
                            sb.Append(" - " + traitLabel);
                            firstConflict = false;
                        }
                    }
                }

                // 添加特性池标签（注入式展示）
                // 某个特性属于哪些池，是由 TraitPoolRegistry 建索引时从三条通路收集出来的
                // （QING_ 前缀 → 仅 QING 池 / TraitPoolTagsExtension / QING_TraitTagDef.traitDefNames），
                // TraitDef 本身一个字段都不用改，所以只能在拼提示文本的最后补这一行。
                // 标签行自己就带「特性池：」前缀，这里不再加标题，免得读起来像两段。
                if (settings.ShowTraitPoolTags)
                {
                    string tagLine = QING_Traits.TraitPool.TraitPoolUtility.GetTagLine(traitDef);
                    if (!tagLine.NullOrEmpty())
                    {
                        sb ??= new StringBuilder(__result);
                        sb.AppendLine();
                        if (!addedAnyContent)
                        {
                            sb.AppendLine();
                        }
                        sb.Append(tagLine.Colorize(ColoredText.SubtleGrayColor).ToString());
                    }
                }

                if (sb == null)
                    return;

                __result = sb.ToString();
            }
        }

        /// <summary>
        /// 补丁：机械族面板「能量」列空值保护
        ///
        /// 背景（1.7 反编译实证）：
        /// 本 mod 的万机一枢（QING_WJYS）通过 TraitHediffExtension 给机械体挂上
        /// QING_Hediff_Builtinenergy，该 hediff 用 disablesNeeds 关掉了 MechEnergy 需求，
        /// 于是 pawn.needs.energy 恒为 null —— 不是 0，而是根本没有这个需求实例。
        /// 而原版 RimWorld.PawnColumnWorker_Energy.DoCell 完全没有判空：
        /// <code>
        /// Widgets.FillableBar(rect.ContractedBy(4f), pawn.needs.energy.CurLevelPercentage, ...);
        /// Widgets.Label(rect, Mathf.RoundToInt(pawn.needs.energy.CurLevel) + " / " + Mathf.RoundToInt(pawn.needs.energy.MaxLevel));
        /// </code>
        ///
        /// 崩坏链条：MainTabWindow_Mechs → PawnTable.PawnTableOnGUI 是「外层按列、内层按行」
        /// 调用各列 Worker.DoCell，且循环里没有 try/catch。Energy 列在 Mechs 表里排在第二，
        /// 一崩就中断整个列循环，排在它后面的 AllowedAreaMech（活动区下拉）根本不会被绘制
        /// → 玩家看到「机械族面板打开后空白、无法划分活动区」。
        ///
        /// 处置：仅当目标机械体「有 needs 但没有 energy」时接管，自绘一条满格能量条
        /// 并跳过原方法；其余情况一律返回 true 交还原版，绝不改变正常机械体的显示。
        /// </summary>
        public static class PawnColumnWorker_Energy_DoCell_Patch
        {
            /// <summary>
            /// 前置补丁：返回 false 表示跳过原版 DoCell
            /// </summary>
            /// <param name="rect">单元格矩形</param>
            /// <param name="pawn">该行对应的机械体</param>
            /// <param name="table">所属机械族表格</param>
            public static bool Prefix(Rect rect, Pawn pawn, PawnTable table)
            {
                try
                {
                    // 有能源需求 → 原版的事；连 needs 都没有的畸形 Pawn 也交回原版
                    if (pawn?.needs == null || pawn.needs.energy != null)
                    {
                        return true;
                    }

                    // 自绘：满格条 + 说明文字，视觉上与正常机械体的满电一致
                    Widgets.FillableBar(
                        rect.ContractedBy(4f),
                        1f,
                        PawnColumnWorker_Energy.EnergyBarTex,
                        BaseContent.ClearTex,
                        doBorder: false);

                    // 保存并恢复 IMGUI 文本状态，避免污染后续列与其它窗口的绘制
                    GameFont prevFont = Text.Font;
                    TextAnchor prevAnchor = Text.Anchor;
                    Text.Font = GameFont.Small;
                    Text.Anchor = TextAnchor.MiddleCenter;
                    Widgets.Label(rect, "QING_MechPanel_BuiltinPower".Translate());
                    Text.Anchor = prevAnchor;
                    Text.Font = prevFont;

                    return false;
                }
                catch (Exception ex)
                {
                    // 这里运行在 GUI 绘制栈内，异常绝不能再冒出去；吞掉后该格留空即可
                    LogPatchError(nameof(PawnColumnWorker_Energy_DoCell_Patch), ex);
                    return false;
                }
            }
        }
    }
}