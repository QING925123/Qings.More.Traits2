using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Verse;
using RimWorld;
using HarmonyLib;

namespace QING_Traits.TraitRaritySystem
{
    /// <summary>
    /// 特性颜色加载器
    /// 在游戏启动时自动为特性标签添加颜色
    /// 
    /// 优先级：
    /// 1. 特性的 TraitRarityExtension（最高优先级）
    /// 2. TraitRarityListDef（列表定义）
    /// 3. 全局 TraitRarityDefaultDef（默认设置）
    /// 4. 不着色（最低优先级）
    /// 
    /// 执行顺序：
    /// 1. EnsureInitialized() 记录XML原始值
    /// 2. ApplyRaritySettings() 修改原始值记录（作为新的"原始值"）
    /// 3. ApplySettings() 应用控制面板的自定义设置（覆盖一切）
    /// </summary>
    internal static class TraitColorLoader
    {
        /// <summary>
        /// 表示"所有degree"的特殊值
        /// </summary>
        private const int ALL_DEGREES = int.MaxValue;

        /// <summary>
        /// 特性名称到稀有度的映射缓存（来自TraitRarityListDef）
        /// 结构：Dictionary<traitDefName, Dictionary<degree, (RarityType rarity, bool applyCommonality, bool applyMarketValue)>>
        /// 如果degree为ALL_DEGREES，表示该稀有度应用于所有degree
        /// </summary>
        private static Dictionary<string, Dictionary<int, (RarityType rarity, bool applyCommonality, bool applyMarketValue)>> listRarityCache;

        /// <summary>
        /// TraitDef.commonality 字段的反射访问器（私有字段）
        /// </summary>
        private static readonly FieldInfo fieldTraitDefCommonality = AccessTools.Field(typeof(TraitDef), "commonality");

        /// <summary>
        /// 为所有特性应用稀有度设置
        /// 此方法在 EnsureInitialized() 之后、ApplySettings() 之前调用
        /// 修改 originalCommonalities 和 originalMarketValues，作为新的"原始值"
        /// </summary>
        public static void ApplyRaritySettings()
        {
            // 检查是否启用了强制染色
            bool applyColor = (Qing_Mod.Settings == null || Qing_Mod.Settings.ForceColorOverride);

            if (!applyColor)
            {
                LogUtil.Message("强制染色未启用，恢复原始标签");
                // 恢复所有特性的原始标签
                RestoreOriginalLabels();
            }

            // 初始化稀有度定义缓存
            TraitRarityDefCache.Initialize();

            // 构建列表稀有度缓存
            BuildListRarityCache();

            // 各稀有度统计
            Dictionary<RarityType, int> rarityCounts = new()
            {
                { RarityType.B, 0 },
                { RarityType.N, 0 },
                { RarityType.R, 0 },
                { RarityType.SR, 0 },
                { RarityType.SSR, 0 },
                { RarityType.UR, 0 }
            };

            int skippedCount = 0;

            // 获取全局默认稀有度设置
            TraitRarityDefaultDef defaultDef = TraitRarityDefaultDef.GetDefault();

            // 遍历所有特性定义
            foreach (TraitDef traitDef in DefDatabase<TraitDef>.AllDefs)
            {
                // 尝试获取特性的稀有度扩展
                TraitRarityExtension extension = traitDef.GetModExtension<TraitRarityExtension>();

                // 标记：是否已经通过degree级别处理过此特性
                bool handledByDegree = false;

                // 确定使用的稀有度设置
                RarityType rarityToUse = RarityType.N;
                bool shouldApplyCommonality = true;
                bool shouldApplyMarketValue = true;
                bool foundRarity = false;

                // 优先级1：特性自己的 TraitRarityExtension
                if (extension != null)
                {
                    rarityToUse = extension.rarity;
                    shouldApplyCommonality = extension.applyCommonality;
                    shouldApplyMarketValue = extension.applyMarketValue;
                    foundRarity = true;
                }
                // 优先级2：TraitRarityListDef 列表定义
                else if (listRarityCache.TryGetValue(traitDef.defName, out var degreeRarityMap))
                {
                    // 检查是否有特定degree的稀有度设置
                    bool foundDegreeRarity = false;
                    
                    // 遍历所有degree，为每个degree应用对应的稀有度
                    foreach (TraitDegreeData degreeData in traitDef.degreeDatas)
                    {
                        RarityType degreeRarityToUse = RarityType.N;
                        bool degreeShouldApplyCommonality = true;
                        bool degreeShouldApplyMarketValue = true;
                        bool foundDegreeSetting = false;

                        // 优先使用特定degree的稀有度
                        if (degreeRarityMap.TryGetValue(degreeData.degree, out var degreeRarity))
                        {
                            degreeRarityToUse = degreeRarity.rarity;
                            degreeShouldApplyCommonality = degreeRarity.applyCommonality;
                            degreeShouldApplyMarketValue = degreeRarity.applyMarketValue;
                            foundDegreeSetting = true;
                        }
                        // 如果没有特定degree的稀有度，使用默认稀有度（degree为ALL_DEGREES）
                        else if (degreeRarityMap.TryGetValue(ALL_DEGREES, out var defaultRarity))
                        {
                            degreeRarityToUse = defaultRarity.rarity;
                            degreeShouldApplyCommonality = defaultRarity.applyCommonality;
                            degreeShouldApplyMarketValue = defaultRarity.applyMarketValue;
                            foundDegreeSetting = true;
                        }

                        if (foundDegreeSetting)
                        {
                            foundDegreeRarity = true;
                            
                            // 获取稀有度定义
                            TraitRarityDef rarityDef = TraitRarityDefCache.GetRarityDef(degreeRarityToUse);
                            if (rarityDef == null)
                            {
                                LogUtil.Warning($"特性 {traitDef.defName} degree {degreeData.degree} 的稀有度 {degreeRarityToUse} 没有找到对应的TraitRarityDef定义");
                                continue;
                            }

                            // 统计各稀有度数量（只统计一次，使用第一个degree的稀有度）
                            if (degreeData == traitDef.degreeDatas[0])
                            {
                                rarityCounts[degreeRarityToUse]++;
                            }

                            // 获取颜色
                            Color color = rarityDef.GetColor();
                            string colorHex = ColorUtility.ToHtmlStringRGB(color);

                            // 为degree标签添加颜色（只在启用强制染色时）
                            if (applyColor && !degreeData.label.NullOrEmpty())
                            {
                                // 使用保存的原始标签，而不是当前可能被其他模组修改过的标签
                                string cleanLabel;
                                if (Qing_ModSettings.originalLabels.TryGetValue(degreeData, out string savedOriginalLabel))
                                {
                                    cleanLabel = savedOriginalLabel;
                                }
                                else
                                {
                                    // 如果没有保存的原始标签，则移除当前标签的颜色标签
                                    cleanLabel = StripColorTags(degreeData.label);
                                }

                                // 直接添加新的颜色标签（覆盖旧的）
                                degreeData.label = $"<color=#{colorHex}>{cleanLabel}</color>";
                            }

                            // 如果启用了应用commonality，修改原始值记录
                            if (degreeShouldApplyCommonality)
                            {
                                if (Qing_ModSettings.originalCommonalities.ContainsKey(degreeData))
                                {
                                    Qing_ModSettings.originalCommonalities[degreeData] = rarityDef.commonality;
                                }
                            }

                            // 如果启用了应用marketValueFactorOffset，修改原始值记录
                            if (degreeShouldApplyMarketValue)
                            {
                                if (Qing_ModSettings.originalMarketValues.ContainsKey(degreeData))
                                {
                                    Qing_ModSettings.originalMarketValues[degreeData] = rarityDef.marketValueFactorOffset;
                                }
                            }
                        }
                    }

                    if (foundDegreeRarity)
                    {
                        foundRarity = true;
                        handledByDegree = true;
                    }
                }
                // 优先级3：全局默认设置
                else if (defaultDef != null)
                {
                    rarityToUse = defaultDef.rarity;
                    shouldApplyCommonality = defaultDef.applyCommonality;
                    shouldApplyMarketValue = defaultDef.applyMarketValue;
                    foundRarity = true;
                }

                // 如果没有找到任何稀有度设置，跳过此特性
                if (!foundRarity)
                {
                    skippedCount++;
                    continue;
                }

                // 如果已经通过degree级别处理过此特性，跳过全局处理
                if (handledByDegree)
                {
                    continue;
                }

                // 获取稀有度定义
                TraitRarityDef globalRarityDef = TraitRarityDefCache.GetRarityDef(rarityToUse);
                if (globalRarityDef == null)
                {
                    LogUtil.Warning($"特性 {traitDef.defName} 的稀有度 {rarityToUse} 没有找到对应的TraitRarityDef定义");
                    continue;
                }

                // 统计各稀有度数量
                rarityCounts[rarityToUse]++;

                // 获取颜色
                Color globalColor = globalRarityDef.GetColor();
                string globalColorHex = ColorUtility.ToHtmlStringRGB(globalColor);

                // 为每个等级的标签添加颜色（只在启用强制染色时）
                foreach (TraitDegreeData degreeData in traitDef.degreeDatas)
                {
                    if (applyColor && !degreeData.label.NullOrEmpty())
                    {
                        // 使用保存的原始标签，而不是当前可能被其他模组修改过的标签
                        string cleanLabel;
                        if (Qing_ModSettings.originalLabels.TryGetValue(degreeData, out string savedOriginalLabel))
                        {
                            cleanLabel = savedOriginalLabel;
                        }
                        else
                        {
                            // 如果没有保存的原始标签，则移除当前标签的颜色标签
                            cleanLabel = StripColorTags(degreeData.label);
                        }

                        // 直接添加新的颜色标签（覆盖旧的）
                        degreeData.label = $"<color=#{globalColorHex}>{cleanLabel}</color>";
                    }
                }

                // 判断是否为单等级特性
                bool isSingleDegree = traitDef.degreeDatas.Count <= 1;

                // 如果启用了应用commonality，修改原始值记录
                if (shouldApplyCommonality && !TraitAvailability.IsInternal(traitDef))
                {
                    if (isSingleDegree)
                    {
                        // 单等级特性：同时修改 TraitDef 级别和 TraitDegreeData 级别的原始值记录
                        // 因为 ApplySettings() 会从 originalCommonalities[data] 获取值
                        if (Qing_ModSettings.originalDefCommonalities.ContainsKey(traitDef))
                        {
                            Qing_ModSettings.originalDefCommonalities[traitDef] = globalRarityDef.commonality;
                        }
                        foreach (TraitDegreeData degreeData in traitDef.degreeDatas)
                        {
                            if (Qing_ModSettings.originalCommonalities.ContainsKey(degreeData))
                            {
                                Qing_ModSettings.originalCommonalities[degreeData] = globalRarityDef.commonality;
                            }
                        }
                    }
                    else
                    {
                        // 多等级特性：修改 TraitDegreeData 级别的原始值记录
                        foreach (TraitDegreeData degreeData in traitDef.degreeDatas)
                        {
                            if (Qing_ModSettings.originalCommonalities.ContainsKey(degreeData))
                            {
                                Qing_ModSettings.originalCommonalities[degreeData] = globalRarityDef.commonality;
                            }
                        }
                    }
                }

                // 如果启用了应用marketValueFactorOffset，修改原始值记录
                if (shouldApplyMarketValue)
                {
                    foreach (TraitDegreeData degreeData in traitDef.degreeDatas)
                    {
                        if (Qing_ModSettings.originalMarketValues.ContainsKey(degreeData))
                        {
                            Qing_ModSettings.originalMarketValues[degreeData] = globalRarityDef.marketValueFactorOffset;
                        }
                    }
                }
            }

            // 输出简洁的统计日志
            string statsLog = $"特性稀有度系统已加载：";
            statsLog += $" B级{rarityCounts[RarityType.B]}个";
            statsLog += $" N级{rarityCounts[RarityType.N]}个";
            statsLog += $" R级{rarityCounts[RarityType.R]}个";
            statsLog += $" SR级{rarityCounts[RarityType.SR]}个";
            statsLog += $" SSR级{rarityCounts[RarityType.SSR]}个";
            statsLog += $" UR级{rarityCounts[RarityType.UR]}个";
            statsLog += $"，跳过{skippedCount}个未设置的特性。";
            LogUtil.Message(statsLog);
        }

        /// <summary>
        /// 构建列表稀有度缓存
        /// 支持解析"TraitDefName"、"TraitDefName:degree"和"TraitDefName_degree"三种格式
        /// 优先使用冒号分隔符，如果没有冒号则尝试下划线分隔符
        /// </summary>
        private static void BuildListRarityCache()
        {
            listRarityCache = [];

            foreach (TraitRarityListDef listDef in DefDatabase<TraitRarityListDef>.AllDefs)
            {
                if (listDef?.traitDefNames == null) continue;

                foreach (string traitEntry in listDef.traitDefNames)
                {
                    // 跳过空条目
                    if (string.IsNullOrEmpty(traitEntry)) continue;

                    // 解析特性条目，支持"TraitDefName"、"TraitDefName:degree"或"TraitDefName_degree"格式
                    string traitDefName = traitEntry.Trim();
                    int degree = ALL_DEGREES;

                    // 优先使用冒号分隔符（标准格式）
                    if (traitDefName.Contains(":"))
                    {
                        string[] parts = traitDefName.Split(':');
                        if (parts.Length >= 2 && !string.IsNullOrEmpty(parts[0]))
                        {
                            traitDefName = parts[0].Trim();
                            if (int.TryParse(parts[1].Trim(), out int parsedDegree))
                            {
                                degree = parsedDegree;
                            }
                        }
                    }
                    // 如果没有冒号，尝试使用下划线分隔符（兼容旧格式）
                    else if (traitDefName.Contains("_"))
                    {
                        // 检查是否是负数degree（如 SpeedOffset_-1）
                        int lastUnderscoreIndex = traitDefName.LastIndexOf('_');
                        string potentialDegreeStr = traitDefName.Substring(lastUnderscoreIndex + 1);

                        // 尝试解析为整数（支持负数）
                        if (int.TryParse(potentialDegreeStr, out int parsedDegree))
                        {
                            traitDefName = traitDefName.Substring(0, lastUnderscoreIndex);
                            degree = parsedDegree;
                        }
                    }

                    // 如果特性名或degree无效，跳过
                    if (string.IsNullOrEmpty(traitDefName)) continue;

                    // 如果特性不在缓存中，创建新的字典
                    if (!listRarityCache.ContainsKey(traitDefName))
                    {
                        listRarityCache[traitDefName] = [];
                    }

                    // 如果degree为ALL_DEGREES，设置默认稀有度（应用于所有degree）
                    // 如果degree不为ALL_DEGREES，设置特定degree的稀有度
                    // 注意：特定degree的稀有度会覆盖默认稀有度
                    listRarityCache[traitDefName][degree] = (listDef.rarity, listDef.applyCommonality, listDef.applyMarketValue);
                }
            }
        }

        /// <summary>
        /// 移除字符串中的颜色标签
        /// </summary>
        /// <param name="text">原始文本</param>
        /// <returns>移除颜色标签后的文本</returns>
        public static string StripColorTags(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;

            // 移除 <color=...> 和 </color> 标签
            int startIndex = 0;
            while (startIndex < text.Length)
            {
                int openIndex = text.IndexOf("<color=", startIndex, StringComparison.OrdinalIgnoreCase);
                if (openIndex < 0) break;

                int closeIndex = text.IndexOf('>', openIndex);
                if (closeIndex < 0) break;

                // 找到对应的 </color>
                int endTagIndex = text.IndexOf("</color>", closeIndex, StringComparison.OrdinalIgnoreCase);
                if (endTagIndex < 0) break;

                // 提取中间的内容
                string innerContent = text.Substring(closeIndex + 1, endTagIndex - closeIndex - 1);
                text = text.Substring(0, openIndex) + innerContent + text.Substring(endTagIndex + 8);
                startIndex = openIndex + innerContent.Length;
            }

            return text;
        }

        /// <summary>
        /// 只让「列表稀有度缓存」失效（置空引用，下次访问时按需重建）
        ///
        /// 【I7 修复】listRarityCache 与 TraitColorCache 是两份独立的数据源：
        /// 前者由 TraitRarityListDef 解析而来，后者才是 defName→Color 的成品映射。
        /// 改颜色/稀有度设置时若只清 TraitColorCache，这里仍旧返回旧的稀有度 ——
        /// 表现为「设置改了不生效，非得重启游戏」。所以
        /// PatchManager_UI.ClearAllColorCaches() 必须连带调用本方法。
        ///
        /// 刻意**不**调 ApplyRaritySettings()：那是全量重建 + 刷日志的重活，
        /// 而 ClearAllColorCaches 会被 GUI 绘制路径触发，必须保持轻量。
        /// 置空后第一次 GetTraitRarityType 会自行 BuildListRarityCache()。
        /// </summary>
        public static void InvalidateRarityListCache()
        {
            // 置空引用而非就地 Clear，避免与 GUI 绘制期间正在遍历的旧字典交错
            listRarityCache = null;
        }

        /// <summary>
        /// 重新加载所有特性颜色（用于热重载或设置变更后）
        /// </summary>
        public static void ReloadColors()
        {
            // 清除缓存（置空引用而非就地Clear，避免与GUI绘制期间读取交错）
            TraitRarityDefCache.Clear();
            InvalidateRarityListCache();

            // 重新应用颜色
            ApplyRaritySettings();
        }

        /// <summary>
        /// 获取指定特性的稀有度类型
        /// </summary>
        /// <param name="traitDef">特性定义</param>
        /// <param name="degree">特性等级</param>
        /// <returns>稀有度类型，如果未找到则返回RarityType.Unset</returns>
        public static RarityType GetTraitRarityType(RimWorld.TraitDef traitDef, int degree)
        {
            // 优先级0：用户通过等级设置修改的自定义稀有度（最高优先级）
            string key = $"{traitDef.defName}_{degree}";
            if (Qing_Mod.Settings.CustomTraitRarities.TryGetValue(key, out var customRarity))
            {
                // 如果用户设置为未设置，则跳过后续检查，直接使用原始配置
                if (customRarity == RarityType.Unset)
                {
                    return GetOriginalRarityType(traitDef, degree);
                }
                return customRarity;
            }

            // 确保缓存已初始化
            if (listRarityCache == null)
            {
                BuildListRarityCache();
            }

            // 优先级1：特性自己的 TraitRarityExtension
            TraitRarityExtension extension = traitDef.GetModExtension<TraitRarityExtension>();
            if (extension != null)
            {
                return extension.rarity;
            }

            // 优先级2：TraitRarityListDef 列表定义
            if (listRarityCache.TryGetValue(traitDef.defName, out var degreeRarityMap))
            {
                // 检查是否有特定degree的稀有度设置
                if (degreeRarityMap.TryGetValue(degree, out var degreeRarity))
                {
                    return degreeRarity.rarity;
                }
                // 如果没有特定degree的稀有度，使用默认稀有度（degree为ALL_DEGREES）
                else if (degreeRarityMap.TryGetValue(ALL_DEGREES, out var defaultRarity))
                {
                    return defaultRarity.rarity;
                }
            }

            // 优先级3：全局默认设置
            TraitRarityDefaultDef defaultDef = TraitRarityDefaultDef.GetDefault();
            if (defaultDef != null)
            {
                return defaultDef.rarity;
            }

            // 默认返回未设置
            return RarityType.Unset;
        }

        // 面板按当前程度判断来源。全局默认档位不代表外部作者或玩家明确指定的稀有度。
        internal static bool HasPanelRarity(RimWorld.TraitDef def, int degree)
        {
            if (Qing_Mod.Settings?.CustomTraitRarities?.TryGetValue($"{def.defName}_{degree}", out var custom) == true &&
                custom != RarityType.Unset) return true;
            if (def.HasModExtension<TraitRarityExtension>()) return true;
            if (listRarityCache == null) BuildListRarityCache();
            return listRarityCache.TryGetValue(def.defName, out var map) &&
                (map.ContainsKey(degree) || map.ContainsKey(ALL_DEGREES));
        }

        /// <summary>
        /// 判定一个特性是否「显式标注过」稀有度：
        /// 自己带 TraitRarityExtension，或在任意 TraitRarityListDef 里被列出。
        ///
        /// 与 <see cref="GetTraitRarityType"/> 的区别必须分清：
        /// GetTraitRarityType 在完全没标注时会用「全局默认稀有度」兜底，
        /// 所以「算得出一个档位」并不等于「作者或玩家真的给这个特性定过档」。
        /// 特性磁盘要的是后者 —— 抽出来的货必须能明确显示稀有度，
        /// 不能是全局默认兜下来的糊弄值。
        /// </summary>
        public static bool DeclaresRarity(RimWorld.TraitDef traitDef)
        {
            if (traitDef == null) return false;

            // 通路①：特性自己挂了 TraitRarityExtension
            if (traitDef.HasModExtension<TraitRarityExtension>()) return true;

            // 通路②：某个 TraitRarityListDef 里列了它（BuildListRarityCache 已把 "Name:degree" 归一成 defName 作 key）
            if (listRarityCache == null)
            {
                BuildListRarityCache();
            }
            return listRarityCache.ContainsKey(traitDef.defName);
        }

        /// <summary>
        /// 获取特性的原始稀有度类型（跳过用户自定义设置）
        /// </summary>
        /// <param name="traitDef">特性定义</param>
        /// <param name="degree">特性等级</param>
        /// <returns>稀有度类型，如果未找到则返回RarityType.Unset</returns>
        public static RarityType GetOriginalRarityType(RimWorld.TraitDef traitDef, int degree)
        {
            // 确保缓存已初始化
            if (listRarityCache == null)
            {
                BuildListRarityCache();
            }

            // 优先级1：特性自己的 TraitRarityExtension
            TraitRarityExtension extension = traitDef.GetModExtension<TraitRarityExtension>();
            if (extension != null)
            {
                return extension.rarity;
            }

            // 优先级2：TraitRarityListDef 列表定义
            if (listRarityCache.TryGetValue(traitDef.defName, out var degreeRarityMap))
            {
                // 检查是否有特定degree的稀有度设置
                if (degreeRarityMap.TryGetValue(degree, out var degreeRarity))
                {
                    return degreeRarity.rarity;
                }
                // 如果没有特定degree的稀有度，使用默认稀有度（degree为ALL_DEGREES）
                else if (degreeRarityMap.TryGetValue(ALL_DEGREES, out var defaultRarity))
                {
                    return defaultRarity.rarity;
                }
            }

            // 优先级3：全局默认设置
            TraitRarityDefaultDef defaultDef = TraitRarityDefaultDef.GetDefault();
            if (defaultDef != null)
            {
                return defaultDef.rarity;
            }

            // 默认返回未设置
            return RarityType.Unset;
        }

        /// <summary>
        /// 恢复所有特性的原始标签
        /// </summary>
        public static void RestoreOriginalLabels()
        {
            try
            {
                foreach (TraitDef traitDef in DefDatabase<TraitDef>.AllDefs)
                {
                    foreach (TraitDegreeData degreeData in traitDef.degreeDatas)
                    {
                        // 从 originalLabels 字典中恢复原始标签
                        if (Qing_ModSettings.originalLabels.TryGetValue(degreeData, out string originalLabel))
                        {
                            degreeData.label = originalLabel;
                        }
                    }
                }
                LogUtil.Message("已恢复所有特性的原始标签");
            }
            catch (Exception ex)
            {
                LogUtil.Error($"恢复原始标签失败: {ex}");
            }
        }
    }
}
