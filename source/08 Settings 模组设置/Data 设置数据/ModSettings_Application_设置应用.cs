using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>查询事件和任务开关，记录原始定义值，并应用特性、价格、颜色与任务配置。</summary>
    public partial class Qing_ModSettings
    {
        /// <summary>在 Def 加载后及设置保存时更新所有数据生成站共用的产出通知开关。</summary>
        internal void ApplyDataGeneratorNotifications()
        {
            var station = DefDatabase<ThingDef>.GetNamedSilentFail("QING_TraitDataGenerator");
            var spawner = station?.comps?.OfType<CompProperties_Spawner>()
                .FirstOrDefault(comp => comp.thingToSpawn?.defName == "QING_TraitModificationData");
            if (spawner != null)
            {
                spawner.showMessageIfOwned = ShowDataGeneratorNotifications;
            }
        }

        /// <summary>
        /// 检查事件是否启用
        /// </summary>
        public bool IsEventEnabled(string eventDefName)
        {
            if (EventEnabledStatus.TryGetValue(eventDefName, out bool enabled))
            {
                return enabled;
            }
            return true;
        }

        /// <summary>
        /// 设置事件启用状态
        /// </summary>
        public void SetEventEnabled(string eventDefName, bool enabled)
        {
            EventEnabledStatus[eventDefName] = enabled;
        }

        /// <summary>
        /// 获取所有本Mod的事件定义（按来源Mod分组排序，便于UI分组展示）
        /// </summary>
        public static List<IncidentDef> GetAllModEvents()
        {
            return [..DefDatabase<IncidentDef>.AllDefsListForReading
                .Where(def => def.defName.StartsWith("QING_"))
                .OrderBy(def => def.modContentPack?.Name)
                .ThenBy(def => def.defName)];
        }

        /// <summary>
        /// 获取所有本Mod的自定义事件（QING_EventDef，事件触发框架用）
        /// 用于事件控制页面的"QING 事件"分组展示与开关控制
        /// </summary>
        public static List<QING_Traits.EventSystem.QING_EventDef> GetAllQingEvents()
        {
            return [..DefDatabase<QING_Traits.EventSystem.QING_EventDef>.AllDefsListForReading
                .OrderBy(def => def.defName)];
        }

        /// <summary>
        /// 检查任务是否启用
        /// </summary>
        public bool IsTaskEnabled(string taskDefName)
        {
            if (TaskEnabledStatus.TryGetValue(taskDefName, out bool enabled))
            {
                return enabled;
            }
            return true;
        }

        /// <summary>
        /// 设置任务启用状态
        /// </summary>
        public void SetTaskEnabled(string taskDefName, bool enabled)
        {
            TaskEnabledStatus[taskDefName] = enabled;
        }

        /// <summary>
        /// 获取所有本Mod的任务定义（QuestScriptDef）
        /// </summary>
        public static List<QuestScriptDef> GetAllModTasks()
        {
            return [..DefDatabase<QuestScriptDef>.AllDefsListForReading
                .Where(def => def.defName.StartsWith("QING_"))
                .OrderBy(def => def.defName)];
        }

        /// <summary>
        /// 应用任务设置（学习自 Vanilla Events Expanded：直接修改 Def 数据实现开关）
        /// 禁用 → 将 rootSelectionWeight 置 0，原版自然任务选择器（NaturalRandomQuestChooser）将不再选中该任务；
        /// 启用 → 恢复记录的原始权重。
        /// 需在 DefDatabase 加载完成后调用（Mod 初始化 / WriteSettings / UI 切换时）。
        /// </summary>
        public void ApplyTaskSettings()
        {
            EnsureInitialized();
            foreach (QuestScriptDef quest in DefDatabase<QuestScriptDef>.AllDefs)
            {
                if (!quest.defName.StartsWith("QING_")) continue;

                if (IsTaskEnabled(quest.defName))
                {
                    if (originalQuestWeights.TryGetValue(quest, out float originalWeight))
                        quest.rootSelectionWeight = originalWeight;
                }
                else
                {
                    quest.rootSelectionWeight = 0f;
                }
            }
        }

        public static void EnsureInitialized()
        {
            if (initialized) return;

            // 获取 TraitDegreeData 的 marketValueFactorOffset 字段
            var fieldMarketValueFactorOffset = HarmonyLib.AccessTools.Field(typeof(TraitDegreeData), "marketValueFactorOffset");

            foreach (TraitDef def in DefDatabase<TraitDef>.AllDefs)
            {
                // 判断是否为单等级特性
                bool isSingleDegree = def.degreeDatas.Count <= 1;

                if (!originalDefCommonalities.ContainsKey(def))
                {
                    originalDefCommonalities[def] = def.GetGenderSpecificCommonality(Gender.None);
                }

                foreach (var data in def.degreeDatas)
                {
                    if (!originalCommonalities.ContainsKey(data))
                    {
                        if (isSingleDegree)
                        {
                            // 单等级：记录 TraitDef 的 commonality
                            originalCommonalities[data] = def.GetGenderSpecificCommonality(Gender.None);
                        }
                        else
                        {
                            // 多等级：记录 TraitDegreeData 的 commonality (权重)
                            originalCommonalities[data] = data.commonality;
                        }
                    }

                    // 记录原始价格值
                    if (!originalMarketValues.ContainsKey(data))
                    {
                        object priceValue = fieldMarketValueFactorOffset.GetValue(data);
                        if (priceValue != null)
                        {
                            originalMarketValues[data] = (float)priceValue;
                        }
                        else
                        {
                            originalMarketValues[data] = 0f;
                        }
                    }

                    // 记录原始标签（移除可能存在的颜色标签）
                    if (!originalLabels.ContainsKey(data))
                    {
                        originalLabels[data] = TraitRaritySystem.TraitColorLoader.StripColorTags(data.label);
                    }
                }
            }

            // 记录本Mod任务（QuestScriptDef）的原始选择权重，用于任务开关恢复
            foreach (QuestScriptDef quest in DefDatabase<QuestScriptDef>.AllDefs)
            {
                if (!originalQuestWeights.ContainsKey(quest))
                {
                    originalQuestWeights[quest] = quest.rootSelectionWeight;
                }
            }

            initialized = true;
        }

        public void ApplySettings()
        {
            DisplayRevision++;
            EnsureInitialized();

            // 获取 TraitDef 的私有字段 commonality
            var fieldCommonality = HarmonyLib.AccessTools.Field(typeof(TraitDef), "commonality");

            foreach (TraitDef def in DefDatabase<TraitDef>.AllDefs)
            {
                // 旧设置可能给空白或测试项保存过正权重。保留配置数据，只覆盖实际生成权重。
                if (TraitAvailability.IsInternal(def))
                {
                    fieldCommonality.SetValue(def, 0f);
                    continue;
                }

                bool isSingleDegree = def.degreeDatas.Count <= 1;
                float multiDegreeTotalWeight = 0f;

                foreach (var data in def.degreeDatas)
                {
                    string key = $"{def.defName}_{data.degree}";

                    float targetVal;
                    if (TraitCommonalities.TryGetValue(key, out float savedVal))
                    {
                        targetVal = savedVal;
                    }
                    else if (originalCommonalities.TryGetValue(data, out float originalVal))
                    {
                        targetVal = originalVal;
                    }
                    else
                    {
                        continue; // Should not happen
                    }

                    if (isSingleDegree)
                    {
                        // 单等级：直接修改 TraitDef.commonality
                        fieldCommonality.SetValue(def, targetVal);
                    }
                    else
                    {
                        // 多等级：修改 TraitDegreeData.commonality (权重)
                        data.commonality = targetVal;
                        multiDegreeTotalWeight += targetVal;
                    }
                }

                // 多等级特性的特殊处理：如果所有等级的总权重 <= 0，则禁用 Def
                if (!isSingleDegree)
                {
                    if (multiDegreeTotalWeight <= 0f)
                    {
                        fieldCommonality.SetValue(def, 0f);
                    }
                    else
                    {
                        // 恢复原始 Def 几率 (如果之前被禁用了)
                        if (originalDefCommonalities.TryGetValue(def, out float origDefVal))
                        {
                            fieldCommonality.SetValue(def, origDefVal);
                        }
                    }
                }
            }
        }

        public void ApplyPriceSettings()
        {
            DisplayRevision++;
            EnsureInitialized();

            // 获取 TraitDegreeData 的 marketValueFactorOffset 字段
            var fieldMarketValueFactorOffset = HarmonyLib.AccessTools.Field(typeof(TraitDegreeData), "marketValueFactorOffset");

            foreach (TraitDef def in DefDatabase<TraitDef>.AllDefs)
            {
                foreach (var data in def.degreeDatas)
                {
                    // 如果取消价格偏移，则直接设置为 0
                    if (DisableTraitPriceOffset)
                    {
                        fieldMarketValueFactorOffset.SetValue(data, 0f);
                        continue;
                    }

                    string key = $"{def.defName}_{data.degree}";

                    bool hasCustomPrice = TraitMarketValues.TryGetValue(key, out float targetPrice);

                    if (!hasCustomPrice)
                    {
                        // 如果没有自定义价格，从保存的原始值获取
                        if (originalMarketValues.TryGetValue(data, out float originalPrice))
                        {
                            targetPrice = originalPrice;
                        }
                        else
                        {
                            // 后备：从当前数据获取
                            object priceValue = fieldMarketValueFactorOffset.GetValue(data);
                            if (priceValue != null)
                            {
                                targetPrice = (float)priceValue;
                            }
                        }
                    }

                    // 应用价格偏移
                    fieldMarketValueFactorOffset.SetValue(data, targetPrice);
                }
            }
        }

        /// <summary>
        /// 应用颜色设置
        /// 将 CustomTraitColors 中的用户自定义颜色直接应用到 degreeData.label 上
        /// 确保颜色修改即时生效，无需重启游戏
        /// </summary>
        public void ApplyColorSettings()
        {
            DisplayRevision++;
            EnsureInitialized();

            foreach (TraitDef def in DefDatabase<TraitDef>.AllDefs)
            {
                if (def?.degreeDatas == null) continue;

                foreach (var data in def.degreeDatas)
                {
                    if (data == null) continue;

                    string key = $"{def.defName}_{data.degree}";

                    // 获取基础标签（移除所有颜色标签）
                    string baseLabel;
                    if (originalLabels.TryGetValue(data, out string savedOriginalLabel))
                    {
                        baseLabel = savedOriginalLabel;
                    }
                    else
                    {
                        baseLabel = TraitRaritySystem.TraitColorLoader.StripColorTags(data.label);
                    }

                    // 检查是否有用户自定义颜色
                    bool hasCustomColor = CustomTraitColors.TryGetValue(key, out Color customColor);

                    if (hasCustomColor)
                    {
                        // 有自定义颜色：应用自定义颜色
                        string colorHex = ColorUtility.ToHtmlStringRGB(customColor);
                        data.label = $"<color=#{colorHex}>{baseLabel}</color>";
                    }
                    else
                    {
                        // 没有自定义颜色：使用稀有度系统的颜色
                        // 先尝试获取稀有度
                        TraitRaritySystem.RarityType rarity = TraitRaritySystem.TraitColorLoader.GetTraitRarityType(def, data.degree);
                        if (rarity != TraitRaritySystem.RarityType.Unset)
                        {
                            var rarityDef = TraitRaritySystem.TraitRarityDefCache.GetRarityDef(rarity);
                            if (rarityDef != null)
                            {
                                Color rarityColor = rarityDef.GetColor();
                                string colorHex = ColorUtility.ToHtmlStringRGB(rarityColor);
                                data.label = $"<color=#{colorHex}>{baseLabel}</color>";
                            }
                            else
                            {
                                // 稀有度定义不存在，恢复原始标签
                                data.label = baseLabel;
                            }
                        }
                        else
                        {
                            // 没有稀有度设置，恢复原始标签
                            data.label = baseLabel;
                        }
                    }
                }
            }

            // 清除所有颜色缓存，确保下次访问时使用新颜色
            Qing_PatchManager.ClearAllColorCaches();
            // 强制刷新 TraitColorCache，确保补丁路径也使用最新颜色
            PatchSystem.UI.TraitColorCache.UpdateCache(true);
        }

        public float GetCommonality(TraitDef def, TraitDegreeData data)
        {
            return GetCommonalityForKey(def, data, null);
        }

        // 行键在列表重建时生成。无覆盖项时，其他调用者也不必构造临时字符串。
        internal float GetCommonalityForKey(TraitDef def, TraitDegreeData data, string key)
        {
            if (TraitAvailability.IsInternal(def)) return 0f;
            if (TraitCommonalities.Count != 0 &&
                TraitCommonalities.TryGetValue(key ?? $"{def.defName}_{data.degree}", out float val)) return val;

            // 如果没有设置，返回原始值
            // 注意：此时不能直接读 def.commonality，因为可能已经被 ApplySettings 修改了
            if (originalCommonalities.TryGetValue(data, out float original)) return original;

            // Fallback (通常不会执行到这里)
            return def.degreeDatas.Count <= 1 ? def.GetGenderSpecificCommonality(Gender.None) : data.commonality;
        }

        public bool SetCommonality(TraitDef def, TraitDegreeData data, float val, bool notify = true)
        {
            if (TraitAvailability.IsInternal(def)) return false;
            if (val <= 0f)
            {
                int activeCount = CountActiveTraits();
                // 确保至少有5个特性处于启用状态，防止生成器崩溃
                if (GetCommonality(def, data) > 0f && activeCount <= 5)
                {
                    Messages.Message("QING_Settings_MinActiveWarning".Translate(), MessageTypeDefOf.RejectInput, false);
                    return false;
                }
            }

            string key = $"{def.defName}_{data.degree}";
            TraitCommonalities[key] = val;

            // commonality 变了，池的缓存内容也随之失效
            TraitPool.TraitPoolRegistry.InvalidateCache();
            if (notify) ApplySettings();
            return true;
        }

        /// <summary>按显示顺序批量切换，返回因最低启用数量而保留的行数。一个等级只处理一次。</summary>
        internal int ToggleCommonalities(
            IEnumerable<(TraitDef Def, TraitDegreeData Data, string Key, float Original)> rows, bool turnOn)
        {
            EnsureInitialized();
            HashSet<string> seen = [];
            List<(string Key, float Value)> changes = [];
            foreach (var row in rows)
            {
                if (TraitAvailability.IsInternal(row.Def)) continue;
                string key = row.Key ?? $"{row.Def.defName}_{row.Data.degree}";
                if (!seen.Add(key)) continue;
                float current = GetCommonalityForKey(row.Def, row.Data, key);
                float target = turnOn ? (row.Original > 0f ? row.Original : 1f) : 0f;
                if (turnOn ? current == target : current <= 0f) continue;
                changes.Add((key, target));
            }

            if (changes.Count == 0) return 0;
            // 先算全库能关闭多少，从列表开头保留不足的部分，筛选外的启用行也算在内。
            int keep = turnOn ? 0 : Math.Max(0, changes.Count - Math.Max(0, CountActiveTraits() - 5));
            if (keep == changes.Count) return keep;
            for (int i = keep; i < changes.Count; i++)
                TraitCommonalities[changes[i].Key] = changes[i].Value;

            TraitPool.TraitPoolRegistry.InvalidateCache();
            ApplySettings();
            return keep;
        }

        public int CountActiveTraits()
        {
            int count = 0;
            EnsureInitialized();
            foreach (TraitDef def in DefDatabase<TraitDef>.AllDefs)
            {
                foreach (var data in def.degreeDatas)
                {
                    if (GetCommonality(def, data) > 0f) count++;
                }
            }
            return count;
        }

        public bool IsTraitFullyDisabled(TraitDef def)
        {
            if (def.degreeDatas == null || def.degreeDatas.Count == 0) return false;
            foreach (var data in def.degreeDatas)
            {
                if (GetCommonality(def, data) > 0f) return false;
            }
            return true;
        }
    }
}
