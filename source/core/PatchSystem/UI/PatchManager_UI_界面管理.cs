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
        public string ModuleDescription => "处理UI相关事件，包括消息系统、特性颜色、标签显示等";

        public void Patch(Harmony harmony)
        {
            // 注意：SpawnSetup补丁已统一移至Message模块（Pawn_SpawnSetup_UnifiedPatch）
            // 避免与VTE等mod产生冲突

            // 注册颜色相关补丁
            RegisterColorPatches(harmony);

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
        }

        public void Unpatch(Harmony harmony)
        {
            // 注意：SpawnSetup补丁的移除已在Message模块处理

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
                    LogUtil.Message("[QING_Traits] Settings未初始化，跳过颜色补丁注册");
                    return;
                }
                
                // 检查是否启用了强制染色
                if (!Qing_Mod.Settings.ForceColorOverride)
                {
                    LogUtil.Message("[QING_Traits] 强制染色未启用，跳过颜色补丁注册");
                    return;
                }

                LogUtil.Message("[QING_Traits] 强制染色已启用，注册颜色补丁");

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
                LogUtil.Error($"[QING_Traits] 颜色补丁注册失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 运行时重新应用颜色补丁（用于设置变更时）
        /// </summary>
        public static void ReapplyColorPatches()
        {
            try
            {
                Harmony harmony = new("Q.M.Patch");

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

                LogUtil.Message("[QING_Traits] 颜色补丁已重新应用");
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] 重新应用颜色补丁失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 清除所有颜色相关缓存
        /// 当颜色设置变更时调用，确保所有UI都能立即显示新颜色
        /// </summary>
        public static void ClearAllColorCaches()
        {
            // 清除 Trait.Label 补丁的缓存
            // 注意：Trait_Label_Patch 没有缓存，每次都重新计算

            // 清除 Trait.LabelCap 补丁的缓存（角色面板等主要显示路径）
            Trait_LabelCap_Patch.ClearColorCache();

            // 清除 TraitDegreeData.LabelCap 补丁的缓存
            TraitDegreeData_LabelCap_Patch.ClearColorCache();

            // 清除 TraitColorCache 缓存
            TraitColorCache.ClearCache();
        }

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
                        LogUtil.Message("[QING_Traits] 存档加载完成，已重新应用控制面板设置");
                }
            }
        }

        /// <summary>
        /// 补丁：特性标签颜色修改
        /// </summary>
        public static class Trait_Label_Patch
        {
            public static void Postfix(global::RimWorld.Trait __instance, ref string __result)
            {
                // 更新缓存
                TraitColorCache.UpdateCache();

                // 获取颜色
                Color color = TraitColorCache.GetTraitColor(__instance);

                // 检查是否需要颜色化（避免透明色的情况）
                if (color != Color.clear)
                {
                    __result = __result.StripTags().Colorize(color);
                }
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
            /// </summary>
            private class CacheManagerImpl : ICacheManager
            {
                /// <summary>
                /// ICacheManager 单例实例（必须在嵌套类自身，供 CacheRegistry 反射发现）
                /// </summary>
                public static ICacheManager Instance { get; } = new CacheManagerImpl();

                public string CacheName => "TraitLabelCapCache";

                public int ItemCount => labelFinalCache?.Count ?? 0;

                public long HitCount => _hitCount;

                public long MissCount => _missCount;

                public double HitRate
                {
                    get
                    {
                        long total = _hitCount + _missCount;
                        return total == 0 ? 0 : (double)_hitCount / total;
                    }
                }

                public void Initialize()
                {
                    // 这个缓存是懒加载的，不需要主动初始化
                }

                public void Clear()
                {
                    labelFinalCache?.Clear();
                }

                public void Refresh()
                {
                    Clear();
                }

                public void ResetStatistics()
                {
                    _hitCount = 0;
                    _missCount = 0;
                }
            }

            #endregion

            #region 统计字段

            /// <summary>
            /// 缓存命中次数
            /// </summary>
            private static long _hitCount = 0;

            /// <summary>
            /// 缓存未命中次数
            /// </summary>
            private static long _missCount = 0;

            #endregion

            // 最终结果缓存：对象哈希 -> 着色后的完整字符串
            private static readonly Dictionary<int, string> labelFinalCache = [];
            
            // 设置状态缓存
            private static bool cachedForceColor = false;
            private static int lastSettingsCheckTick = 0;

            public static void Postfix(global::RimWorld.Trait __instance, ref string __result)
            {
                // 关键修复：在游戏初始化阶段，如果Settings为null，直接返回
                // 防止UsefulMarks等mod在初始化阶段访问时抛出NullReferenceException
                if (Qing_Mod.Settings == null)
                    return;
                
                // 每60tick更新一次设置缓存（安全访问TickManager，防止主菜单设置页面崩溃）
                if (Find.TickManager != null && Find.TickManager.TicksGame - lastSettingsCheckTick > 60)
                {
                    cachedForceColor = Qing_Mod.Settings?.ForceColorOverride == true;
                    lastSettingsCheckTick = Find.TickManager.TicksGame;
                    if (!cachedForceColor) labelFinalCache.Clear();
                }

                if (!cachedForceColor) return;

                // 基于对象引用的快速查找键
                int objHash = RuntimeHelpers.GetHashCode(__instance);

                // 快速路径：从缓存获取最终结果
                if (labelFinalCache.TryGetValue(objHash, out string finalResult))
                {
                    _hitCount++;
                    __result = finalResult;
                    return;
                }

                _missCount++;
                // 获取颜色并应用
                Color color = TraitColorCache.GetTraitColor(__instance);
                
                if (color != Color.clear)
                {
                    string colored = __result.StripTags().Colorize(color);
                    labelFinalCache[objHash] = colored;
                    __result = colored;
                }
            }

            /// <summary>
            /// 清除特性标签颜色缓存
            /// 当颜色设置变更时调用
            /// </summary>
            public static void ClearColorCache()
            {
                labelFinalCache.Clear();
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
            /// </summary>
            private class CacheManagerImpl : ICacheManager
            {
                /// <summary>
                /// ICacheManager 单例实例（必须在嵌套类自身，供 CacheRegistry 反射发现）
                /// </summary>
                public static ICacheManager Instance { get; } = new CacheManagerImpl();

                public string CacheName => "TraitDegreeLabelCapCache";

                public int ItemCount => degreeLabelFinalCache?.Count ?? 0;

                public long HitCount => _hitCount;

                public long MissCount => _missCount;

                public double HitRate
                {
                    get
                    {
                        long total = _hitCount + _missCount;
                        return total == 0 ? 0 : (double)_hitCount / total;
                    }
                }

                public void Initialize()
                {
                    // 这个缓存是懒加载的，不需要主动初始化
                }

                public void Clear()
                {
                    degreeLabelFinalCache?.Clear();
                    degreeDataToTraitDefCache?.Clear();
                    degreeDataCacheInitialized = false;
                }

                public void Refresh()
                {
                    Clear();
                }

                public void ResetStatistics()
                {
                    _hitCount = 0;
                    _missCount = 0;
                }
            }

            #endregion

            #region 统计字段

            /// <summary>
            /// 缓存命中次数
            /// </summary>
            private static long _hitCount = 0;

            /// <summary>
            /// 缓存未命中次数
            /// </summary>
            private static long _missCount = 0;

            #endregion

            // 最终结果缓存：对象哈希 -> 着色后的完整字符串
            private static readonly Dictionary<int, string> degreeLabelFinalCache = [];
            
            // TraitDegreeData -> TraitDef 映射缓存（避免每次调用都遍历所有Def）
            private static readonly Dictionary<TraitDegreeData, TraitDef> degreeDataToTraitDefCache = [];
            private static bool degreeDataCacheInitialized = false;

            // 设置状态缓存（减少每帧属性访问）
            private static bool cachedForceColor = false;
            private static int lastSettingsCheckTick = 0;

            public static void Postfix(TraitDegreeData __instance, ref string __result)
            {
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
                
                // 每60tick更新一次设置缓存（安全访问TickManager，防止主菜单设置页面崩溃）
                if (Find.TickManager != null && Find.TickManager.TicksGame - lastSettingsCheckTick > 60)
                {
                    cachedForceColor = Qing_Mod.Settings?.ForceColorOverride == true;
                    lastSettingsCheckTick = Find.TickManager.TicksGame;
                    // 设置变更时清空缓存
                    if (!cachedForceColor) degreeLabelFinalCache.Clear();
                }

                // 快速返回：如果强制染色关闭
                if (!cachedForceColor) return;

                // 生成快速查找键（基于对象引用，稳定唯一）
                int objHash = RuntimeHelpers.GetHashCode(__instance);

                // 快速路径1：从最终结果缓存获取（O(1)，完全跳过后续逻辑）
                if (degreeLabelFinalCache.TryGetValue(objHash, out string finalResult))
                {
                    _hitCount++;
                    __result = finalResult;
                    return;
                }

                _missCount++;
                // 初始化映射缓存（只执行一次）
                if (!degreeDataCacheInitialized) InitializeDegreeDataCache();
                
                if (!degreeDataToTraitDefCache.TryGetValue(__instance, out TraitDef traitDef)) return;

                // 获取目标颜色
                Color color = GetTargetColor(traitDef.defName, __instance.degree);

                // 应用颜色并缓存
                if (color != Color.clear)
                {
                    string colored = __result.StripTags().Colorize(color);
                    degreeLabelFinalCache[objHash] = colored;
                    __result = colored;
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
                degreeDataToTraitDefCache.Clear();
                
                // 防御性检查：确保Def数据库已加载
                // 防止在游戏初始化阶段DefDatabase<TraitDef>.AllDefs为空或未完全加载
                if (!DefDatabase<TraitDef>.AllDefs.Any())
                {
                    degreeDataCacheInitialized = false; // 标记为未初始化，下次再尝试
                    return;
                }
                
                foreach (TraitDef traitDef in DefDatabase<TraitDef>.AllDefs)
                {
                    if (traitDef?.degreeDatas == null) continue;
                    
                    foreach (TraitDegreeData data in traitDef.degreeDatas)
                    {
                        if (data != null && !degreeDataToTraitDefCache.ContainsKey(data))
                            degreeDataToTraitDefCache[data] = traitDef;
                    }
                }
                
                degreeDataCacheInitialized = true;
            }

            /// <summary>
            /// 清除特性标签颜色缓存
            /// 当颜色设置变更时调用
            /// </summary>
            public static void ClearColorCache()
            {
                degreeLabelFinalCache.Clear();
                degreeDataToTraitDefCache.Clear();
                degreeDataCacheInitialized = false;
            }
        }

        /// <summary>
        /// 补丁：特性UI显示增强
        /// 为特性的鼠标悬停信息添加附加的热情、被禁用的技能和免疫的健康状态
        /// </summary>
        public static class Trait_TipString_Patch
        {
            /// <summary>
            /// 缓存所有WorkTags枚举值，避免Enum.GetValues每次分配数组
            /// </summary>
            private static readonly WorkTags[] CachedWorkTags = (WorkTags[])Enum.GetValues(typeof(WorkTags));

            /// <summary>
            /// 特性提示字符串的后置补丁
            /// </summary>
            /// <param name="__instance">特性实例</param>
            /// <param name="__result">原始提示字符串</param>
            [HarmonyPostfix]
            public static void Postfix(global::RimWorld.Trait __instance, ref string __result)
            {
                if (__instance == null)
                    return;

                TraitDef traitDef = __instance.def;
                if (traitDef == null)
                    return;

                // 检查设置是否启用显示
                if (Qing_Mod.Settings == null)
                    return;

                // 防止重复添加：检查结果中是否已经包含我们的翻译键
                if (__result.Contains("QING_Trait_"))
                    return;

                StringBuilder sb = new();
                sb.Append(__result);

                bool addedAnyContent = false;

                // 添加附加的热情信息
                if (Qing_Mod.Settings.ShowForcedPassions && !traitDef.forcedPassions.NullOrEmpty())
                {
                    sb.AppendLine();
                    sb.AppendLine();
                    sb.AppendLine("QING_Trait_ForcedPassions".Translate().AsTipTitle());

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
                if (Qing_Mod.Settings.ShowDisabledWorkTags && traitDef.disabledWorkTags != WorkTags.None)
                {
                    if (addedAnyContent)
                    {
                        sb.AppendLine();
                    }
                    else
                    {
                        sb.AppendLine();
                        sb.AppendLine();
                    }
                    sb.AppendLine("QING_Trait_DisabledWorkTags".Translate().AsTipTitle());

                    // 遍历所有可能的WorkTags值
                    foreach (WorkTags workTag in CachedWorkTags)
                    {
                        if (workTag != WorkTags.None && traitDef.disabledWorkTags.HasFlag(workTag))
                        {
                            // 使用WorkTags的翻译键获取中文名称
                            string workTagLabel = ("WorkTag_" + workTag).Translate();
                            sb.AppendLine(" - " + workTagLabel);
                        }
                    }
                    addedAnyContent = true;
                }

                // 添加免疫健康状态信息
                if (Qing_Mod.Settings.ShowImmuneHediffs)
                {
                    var immunityExtension = traitDef.GetModExtension<TraitHediffImmunityExtension>();
                    if (immunityExtension != null && immunityExtension.immuneHediffs != null && immunityExtension.immuneHediffs.Count > 0)
                    {
                        if (addedAnyContent)
                        {
                            sb.AppendLine();
                        }
                        else
                        {
                            sb.AppendLine();
                            sb.AppendLine();
                        }
                        sb.AppendLine("QING_Trait_ImmuneHediffs".Translate().AsTipTitle());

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
                if (Qing_Mod.Settings.ShowConflictingTraits && traitDef.conflictingTraits != null && traitDef.conflictingTraits.Count > 0)
                {
                    if (addedAnyContent)
                    {
                        sb.AppendLine();
                    }
                    else
                    {
                        sb.AppendLine();
                        sb.AppendLine();
                    }
                    sb.AppendLine("QING_Trait_ConflictingTraits".Translate().AsTipTitle());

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

                __result = sb.ToString();
            }
        }
    }
}