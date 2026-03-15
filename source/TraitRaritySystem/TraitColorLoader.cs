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
    public static class TraitColorLoader
    {
        /// <summary>
        /// 特性名称到稀有度的映射缓存（来自TraitRarityListDef）
        /// </summary>
        private static Dictionary<string, (RarityType rarity, bool applyCommonality, bool applyMarketValue)> listRarityCache;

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
            // 初始化稀有度定义缓存
            TraitRarityDefCache.Initialize();

            // 构建列表稀有度缓存
            BuildListRarityCache();

            // 各稀有度统计
            Dictionary<RarityType, int> rarityCounts = new Dictionary<RarityType, int>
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
                else if (listRarityCache.TryGetValue(traitDef.defName, out var listRarity))
                {
                    rarityToUse = listRarity.rarity;
                    shouldApplyCommonality = listRarity.applyCommonality;
                    shouldApplyMarketValue = listRarity.applyMarketValue;
                    foundRarity = true;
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

                // 获取稀有度定义
                TraitRarityDef rarityDef = TraitRarityDefCache.GetRarityDef(rarityToUse);
                if (rarityDef == null)
                {
                    Log.Warning($"[QING_Traits] 特性 {traitDef.defName} 的稀有度 {rarityToUse} 没有找到对应的TraitRarityDef定义");
                    continue;
                }

                // 统计各稀有度数量
                rarityCounts[rarityToUse]++;

                // 获取颜色
                Color color = rarityDef.GetColor();
                string colorHex = ColorUtility.ToHtmlStringRGB(color);

                // 为每个等级的标签添加颜色
                foreach (TraitDegreeData degreeData in traitDef.degreeDatas)
                {
                    if (!degreeData.label.NullOrEmpty())
                    {
                        // 检查是否已经有颜色标签（避免重复添加）
                        if (!degreeData.label.StartsWith("<color=", StringComparison.OrdinalIgnoreCase))
                        {
                            // 移除可能存在的旧颜色标签
                            string cleanLabel = StripColorTags(degreeData.label);

                            // 添加新的颜色标签
                            degreeData.label = $"<color=#{colorHex}>{cleanLabel}</color>";
                        }
                    }
                }

                // 判断是否为单等级特性
                bool isSingleDegree = traitDef.degreeDatas.Count <= 1;

                // 如果启用了应用commonality，修改原始值记录
                if (shouldApplyCommonality)
                {
                    if (isSingleDegree)
                    {
                        // 单等级特性：同时修改 TraitDef 级别和 TraitDegreeData 级别的原始值记录
                        // 因为 ApplySettings() 会从 originalCommonalities[data] 获取值
                        if (Qing_ModSettings.originalDefCommonalities.ContainsKey(traitDef))
                        {
                            Qing_ModSettings.originalDefCommonalities[traitDef] = rarityDef.commonality;
                        }
                        foreach (TraitDegreeData degreeData in traitDef.degreeDatas)
                        {
                            if (Qing_ModSettings.originalCommonalities.ContainsKey(degreeData))
                            {
                                Qing_ModSettings.originalCommonalities[degreeData] = rarityDef.commonality;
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
                                Qing_ModSettings.originalCommonalities[degreeData] = rarityDef.commonality;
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
                            Qing_ModSettings.originalMarketValues[degreeData] = rarityDef.marketValueFactorOffset;
                        }
                    }
                }
            }

            // 输出简洁的统计日志
            string statsLog = $"[QING_Traits] 特性稀有度系统已加载：";
            statsLog += $" B级{rarityCounts[RarityType.B]}个";
            statsLog += $" N级{rarityCounts[RarityType.N]}个";
            statsLog += $" R级{rarityCounts[RarityType.R]}个";
            statsLog += $" SR级{rarityCounts[RarityType.SR]}个";
            statsLog += $" SSR级{rarityCounts[RarityType.SSR]}个";
            statsLog += $" UR级{rarityCounts[RarityType.UR]}个";
            statsLog += $"，跳过{skippedCount}个未设置的特性。";
            Log.Message(statsLog);
        }

        /// <summary>
        /// 构建列表稀有度缓存
        /// </summary>
        private static void BuildListRarityCache()
        {
            listRarityCache = new Dictionary<string, (RarityType rarity, bool applyCommonality, bool applyMarketValue)>();

            foreach (TraitRarityListDef listDef in DefDatabase<TraitRarityListDef>.AllDefs)
            {
                foreach (string traitDefName in listDef.traitDefNames)
                {
                    // 如果特性已经在缓存中，跳过（保留第一个定义）
                    if (!listRarityCache.ContainsKey(traitDefName))
                    {
                        listRarityCache[traitDefName] = (listDef.rarity, listDef.applyCommonality, listDef.applyMarketValue);
                    }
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
        /// 重新加载所有特性颜色（用于热重载或设置变更后）
        /// </summary>
        public static void ReloadColors()
        {
            // 清除缓存
            TraitRarityDefCache.Clear();
            listRarityCache?.Clear();

            // 重新应用颜色
            ApplyRaritySettings();
        }
    }
}
