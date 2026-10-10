using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using QING_Traits.Utilities;
using UnityEngine;
using Verse;
using Verse.Sound;
using RimWorld;
using HarmonyLib;

namespace QING_Traits
{
    /// <summary>
    /// 特性排序模式（由角色界面“特性排序设置”按钮控制的全局设置）
    /// </summary>
    public enum TraitSortMode
    {
        /// <summary> 不排序：保持特性原始获得顺序（普通 → 被抑制 → 基因来源） </summary>
        None = 0,

        /// <summary> 等级由高到低：UR > SSR > SR > R > N > B > 未设置 </summary>
        RarityHighToLow = 1,

        /// <summary> 等级由低到高：未设置 > B > N > R > SR > SSR > UR </summary>
        RarityLowToHigh = 2,

        // 追加在末尾，避免改动已有枚举数值影响旧存档/旧设置
        /// <summary> 手动排序：不自动排序，玩家可在拖拽窗口中自行调整顺序 </summary>
        Manual = 3
    }

    public class Qing_ModSettings : ModSettings
    {
        // 存储的是绝对值 Commonality
        public Dictionary<string, float> TraitCommonalities = [];

        // 记录原始值用于重置和计算百分比
        public static Dictionary<TraitDegreeData, float> originalCommonalities = [];
        public static Dictionary<TraitDef, float> originalDefCommonalities = []; // 新增：存储 Def 的原始 commonality
        public static Dictionary<TraitDegreeData, float> originalMarketValues = []; // 新增：存储原始价格值
        public static Dictionary<TraitDegreeData, string> originalLabels = []; // 新增：存储原始标签（无颜色）
        public static Dictionary<QuestScriptDef, float> originalQuestWeights = []; // 记录本Mod任务（QuestScriptDef）的原始选择权重，用于开关恢复

        // 日志开关
        public bool ShowDebugLog = false;

        // 测试心情开关（默认关闭）
        public bool EnableTestMood = false;

        // 特性槽位设置
        public int minTraitSlots = 2;
        public int maxTraitSlots = 3;
        
        // 年龄分段特性设置（Biotech DLC）
        public bool NoTraitsForBabies = true; // 婴儿是否无特性（<1岁）- 默认关闭特性
        public bool NoTraitsForChildren = true; // 儿童是否无特性（1-12岁）- 默认关闭特性
        public int BabyTraitsMin = 1; // 婴儿最小特性数
        public int BabyTraitsMax = 2; // 婴儿最大特性数
        public int ChildrenTraitsMin = 1; // 儿童最小特性数
        public int ChildrenTraitsMax = 3; // 儿童最大特性数
        
        // 特性概率系统
        public Dictionary<int, float> TraitProbabilities = []; // 成人特性概率
        public Dictionary<int, float> ChildrenTraitProbabilities = []; // 儿童特性概率
        public Dictionary<int, float> BabyTraitProbabilities = []; // 婴儿特性概率
        public bool EnableTraitWeightSystem = false; // 是否启用权重系统 (默认关闭)

        // 特性颜色设置
        public Dictionary<string, Color> CustomTraitColors = [];
        public bool ColorSettingEnabled = false; // 是否开启颜色设置列

        // 特性价格设置
        public Dictionary<string, float> TraitMarketValues = [];
        public bool PriceSettingEnabled = false; // 是否开启价格设置列

        // 特性稀有度设置
        public bool RaritySettingEnabled = true; // 是否开启稀有度设置列（默认开启）
        public Dictionary<string, TraitRaritySystem.RarityType> CustomTraitRarities = []; // 存储用户设置的特性稀有度

        // 颜色预设系统 (新增)
        public List<ColorPreset> ColorPresets = [];

        // 特性通知设置
        public bool ShowTraitNotifications = true; // 是否显示特性通知
        public bool ShowLegendaryCraftNotifications = true; // 是否显示传奇品质制作/建造消息

        // ========== 限伤系统设置 ==========
        public bool ShowLimitDamageMote = true; // 限伤飘字显示（默认开启；关闭后限伤触发/次数恢复的头顶飘字全部不显示）

        // ========== 事件触发框架设置 ==========
        public bool RandomTraitSelection = false; // 事件特性随机选择：勾选后不再弹三选一对话框，直接随机获得特性并发信告知（默认关闭）

        // 特性价格偏移设置
        public bool DisableTraitPriceOffset = false; // 是否取消特性价格偏移

        // ========== 特性遗传设置 ==========
        public bool TraitInheritanceEnabled = true;            // 是否开启特性遗传功能 (默认开启)
        public int TraitInheritanceCount = 1;                  // 婴儿能够遗传的特质数量 (默认1，最大5)
        public bool TraitInheritanceFromMother = true;         // 遗传特质是否来自母亲
        public bool TraitInheritanceFromFather = true;         // 遗传特质是否来自父亲
        public bool TraitInheritanceSharedAlways = true;       // 共有特质是否必然遗传（不占用遗传数量）

        // ========== UI显示设置 ==========
        public bool ShowForcedPassions = true;                 // 是否显示附加热情 (默认开启)
        public bool ShowDisabledWorkTags = true;               // 是否显示禁用工作 (默认开启)
        public bool ShowImmuneHediffs = true;                  // 是否显示免疫健康状态 (默认开启)
        public bool ShowConflictingTraits = true;                // 是否显示互斥特性 (默认开启)
        public bool ShowSkillForgetRate = true;                // 是否显示技能遗忘速度 (默认开启)
        public bool showTraitSortButton = true;                // 是否显示角色界面特性排序按钮 (默认开启)
        public TraitSortMode traitSortMode = TraitSortMode.None; // 特性排序模式（不排序/等级由高到低/等级由低到高）
        public bool ShowTraitCompatTags = true;                // 是否显示「解锁于：DLC/联动Mod」标签 (默认开启)

        // ========== 染色覆盖设置 ==========
        public bool ForceColorOverride = true;                 // 强制特性染色，覆盖其他mod的颜色设置 (默认开启)

        // ========== 事件控制设置 ==========
        public Dictionary<string, bool> EventEnabledStatus = [];  // 事件启用状态字典

        // ========== 任务控制设置 ==========
        public Dictionary<string, bool> TaskEnabledStatus = [];   // 任务启用状态字典（默认开启，关闭后任务不再触发）

        // ========== 特性修饰工作台设置 ==========
        public bool StripApparelFromHumanCorpse = true; // 是否允许特性修饰工作台剥离人类衣服（默认开启）

        // ========== 稀有度系统设置 ==========
        public List<RarityCustomSettings> RarityCustomSettingsList = [];

        private static bool initialized = false;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref TraitCommonalities, "TraitCommonalities", LookMode.Value, LookMode.Value);
            Scribe_Values.Look(ref ShowDebugLog, "ShowDebugLog", false);
            Scribe_Values.Look(ref EnableTestMood, "EnableTestMood", false);
            Scribe_Values.Look(ref minTraitSlots, "minTraitSlots", 2);
            Scribe_Values.Look(ref maxTraitSlots, "maxTraitSlots", 3);
            Scribe_Values.Look(ref ColorSettingEnabled, "ColorSettingEnabled", false);
            Scribe_Values.Look(ref PriceSettingEnabled, "PriceSettingEnabled", false);
            Scribe_Values.Look(ref RaritySettingEnabled, "RaritySettingEnabled", false);
            Scribe_Values.Look(ref ShowTraitNotifications, "ShowTraitNotifications", true);
            Scribe_Values.Look(ref ShowLegendaryCraftNotifications, "ShowLegendaryCraftNotifications", true);
            // 限伤系统设置序列化
            Scribe_Values.Look(ref ShowLimitDamageMote, "ShowLimitDamageMote", true);
            Scribe_Values.Look(ref RandomTraitSelection, "RandomTraitSelection", false);
            Scribe_Values.Look(ref DisableTraitPriceOffset, "DisableTraitPriceOffset", false);
            
            // 年龄分段特性设置序列化
            Scribe_Values.Look(ref NoTraitsForBabies, "NoTraitsForBabies", false);
            Scribe_Values.Look(ref NoTraitsForChildren, "NoTraitsForChildren", false);
            Scribe_Values.Look(ref BabyTraitsMin, "BabyTraitsMin", 1);
            Scribe_Values.Look(ref BabyTraitsMax, "BabyTraitsMax", 2);
            Scribe_Values.Look(ref ChildrenTraitsMin, "ChildrenTraitsMin", 1);
            Scribe_Values.Look(ref ChildrenTraitsMax, "ChildrenTraitsMax", 3);
            
            // 特性概率系统序列化
            Scribe_Values.Look(ref EnableTraitWeightSystem, "EnableTraitWeightSystem", true);
            
            // 初始化概率字典如果为空
            TraitProbabilities ??= [];
            ChildrenTraitProbabilities ??= [];
            BabyTraitProbabilities ??= [];
            
            Scribe_Collections.Look(ref TraitProbabilities, "TraitProbabilities", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref ChildrenTraitProbabilities, "ChildrenTraitProbabilities", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref BabyTraitProbabilities, "BabyTraitProbabilities", LookMode.Value, LookMode.Value);

            // 特性遗传设置序列化
            Scribe_Values.Look(ref TraitInheritanceEnabled, "TraitInheritanceEnabled", true);
            Scribe_Values.Look(ref TraitInheritanceCount, "TraitInheritanceCount", 1);
            Scribe_Values.Look(ref TraitInheritanceFromMother, "TraitInheritanceFromMother", true);
            Scribe_Values.Look(ref TraitInheritanceFromFather, "TraitInheritanceFromFather", true);
            Scribe_Values.Look(ref TraitInheritanceSharedAlways, "TraitInheritanceSharedAlways", true);

            // UI显示设置序列化
            Scribe_Values.Look(ref ShowForcedPassions, "ShowForcedPassions", true);
            Scribe_Values.Look(ref ShowDisabledWorkTags, "ShowDisabledWorkTags", true);
            Scribe_Values.Look(ref ShowImmuneHediffs, "ShowImmuneHediffs", true);
            Scribe_Values.Look(ref ShowConflictingTraits, "ShowConflictingTraits", true);
            Scribe_Values.Look(ref ShowSkillForgetRate, "ShowSkillForgetRate", true);
            Scribe_Values.Look(ref showTraitSortButton, "showTraitSortButton", true);
            Scribe_Values.Look(ref traitSortMode, "traitSortMode", TraitSortMode.None);
            Scribe_Values.Look(ref ShowTraitCompatTags, "ShowTraitCompatTags", true);

            // 染色覆盖设置序列化
            Scribe_Values.Look(ref ForceColorOverride, "ForceColorOverride", true);

            // 事件控制设置序列化
            Scribe_Collections.Look(ref EventEnabledStatus, "EventEnabledStatus", LookMode.Value, LookMode.Value);

            // 任务控制设置序列化
            Scribe_Collections.Look(ref TaskEnabledStatus, "TaskEnabledStatus", LookMode.Value, LookMode.Value);

            // 特性修饰工作台设置序列化
            Scribe_Values.Look(ref StripApparelFromHumanCorpse, "StripApparelFromHumanCorpse", true);

            // 处理价格字典序列化
            Scribe_Collections.Look(ref TraitMarketValues, "TraitMarketValues", LookMode.Value, LookMode.Value);

            // 处理颜色字典序列化
            List<TraitColorEntry> colorEntries = null;
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                colorEntries = [];
                if (CustomTraitColors != null)
                {
                    foreach (var kvp in CustomTraitColors)
                        colorEntries.Add(new TraitColorEntry { key = kvp.Key, color = kvp.Value });
                }
            }

            Scribe_Collections.Look(ref colorEntries, "CustomTraitColors", LookMode.Deep);

            if (Scribe.mode == LoadSaveMode.LoadingVars || Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                CustomTraitColors ??= [];
                if (colorEntries != null)
                {
                    CustomTraitColors.Clear();
                    foreach (var entry in colorEntries)
                    {
                        if (!string.IsNullOrEmpty(entry.key)) CustomTraitColors[entry.key] = entry.color;
                    }
                }
            }

            // 处理颜色预设序列化
            Scribe_Collections.Look(ref ColorPresets, "ColorPresets", LookMode.Deep);
            ColorPresets ??= [];

            // 处理稀有度系统设置序列化
            Scribe_Collections.Look(ref RarityCustomSettingsList, "RarityCustomSettingsList", LookMode.Deep);
            RarityCustomSettingsList ??= [];

            // 处理自定义特性稀有度序列化
            Scribe_Collections.Look(ref CustomTraitRarities, "CustomTraitRarities", LookMode.Value, LookMode.Value);
            CustomTraitRarities ??= [];

            TraitCommonalities ??= [];
            TraitMarketValues ??= [];
            EventEnabledStatus ??= [];
            TaskEnabledStatus ??= [];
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

        /// <summary>
        /// 颜色预设类
        /// </summary>
        public class ColorPreset : IExposable
        {
            public string name;
            public Color color;
            public void ExposeData()
            {
                Scribe_Values.Look(ref name, "name");
                Scribe_Values.Look(ref color, "color");
            }
        }

        /// <summary>
        /// 颜色存档包装类
        /// </summary>
        public class TraitColorEntry : IExposable
        {
            public string key;
            public Color color;
            public void ExposeData()
            {
                Scribe_Values.Look(ref key, "key");
                Scribe_Values.Look(ref color, "color");
            }
        }

        /// <summary>
        /// 稀有度系统自定义设置类
        /// </summary>
        public class RarityCustomSettings : IExposable
        {
            public TraitRaritySystem.RarityType rarityType;
            public Color? customColor;
            public float? customCommonality;
            public float? customMarketValueOffset;

            public void ExposeData()
            {
                Scribe_Values.Look(ref rarityType, "rarityType");
                Scribe_Values.Look(ref customColor, "customColor");
                Scribe_Values.Look(ref customCommonality, "customCommonality");
                Scribe_Values.Look(ref customMarketValueOffset, "customMarketValueOffset");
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
            EnsureInitialized();

            // 获取 TraitDef 的私有字段 commonality
            var fieldCommonality = HarmonyLib.AccessTools.Field(typeof(TraitDef), "commonality");

            foreach (TraitDef def in DefDatabase<TraitDef>.AllDefs)
            {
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
            // 优先从设置中获取，保证 UI 响应即时修改
            string key = $"{def.defName}_{data.degree}";
            if (TraitCommonalities.TryGetValue(key, out float val)) return val;

            // 如果没有设置，返回原始值
            // 注意：此时不能直接读 def.commonality，因为可能已经被 ApplySettings 修改了
            if (originalCommonalities.TryGetValue(data, out float original)) return original;

            // Fallback (通常不会执行到这里)
            return def.degreeDatas.Count <= 1 ? def.GetGenderSpecificCommonality(Gender.None) : data.commonality;
        }

        public bool SetCommonality(TraitDef def, TraitDegreeData data, float val, bool notify = true)
        {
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
            if (notify) ApplySettings();
            return true;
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

        #region 特性概率系统方法

        /// <summary>
        /// 更新概率分布，确保所有概率之和为1
        /// </summary>
        public void UpdateProbabilities()
        {
            UpdateProbabilities(TraitProbabilities, minTraitSlots, maxTraitSlots);
            UpdateProbabilities(ChildrenTraitProbabilities, ChildrenTraitsMin, ChildrenTraitsMax);
            UpdateProbabilities(BabyTraitProbabilities, BabyTraitsMin, BabyTraitsMax);
        }

        /// <summary>
        /// 更新指定概率字典的分布
        /// </summary>
        private void UpdateProbabilities(Dictionary<int, float> probabilities, int min, int max)
        {
            // 如果字典为空，初始化并平均分配概率
            if (probabilities.Count == 0)
            {
                float equalProb = 1f / (max - min + 1);
                for (int i = min; i <= max; i++)
                {
                    probabilities[i] = equalProb;
                }
            }
            
            // 确保所有概率之和为1
            NormalizeProbabilities(probabilities);
        }

        /// <summary>
        /// 归一化概率，确保总和为1
        /// </summary>
        public void NormalizeProbabilities(Dictionary<int, float> probabilities)
        {
            if (probabilities.Count == 0) return;
            
            float total = probabilities.Sum(kvp => kvp.Value);
            if (total <= 0f)
            {
                // 如果总和为0或负数，重新平均分配
                float equalProb = 1f / probabilities.Count;
                foreach (int key in probabilities.Keys.ToList())
                {
                    probabilities[key] = equalProb;
                }
            }
            else
            {
                // 归一化所有概率
                foreach (int key in probabilities.Keys.ToList())
                {
                    probabilities[key] /= total;
                }
            }
        }

        /// <summary>
        /// 根据概率分布选择特性数量
        /// 联机兼容：内部随机全部改为确定性随机（MPSafeRandom），种子绑定正在生成的角色。
        /// </summary>
        /// <param name="age">角色年龄</param>
        /// <param name="pawn">正在生成的角色（可选）；传入后同 tick 内多次抽取也不会退化为同值</param>
        public int PickTraitCount(int age, Pawn pawn = null)
        {
            int min, max;
            Dictionary<int, float> probabilities;
            
            // 根据年龄选择对应的设置
            if (ModDetectionUtility.IsBiotechActive)
            {
                if (age < 1)
                {
                    // 婴儿：固定生成数量，无波动
                    if (!NoTraitsForBabies) return 0;
                    return BabyTraitsMin;
                }
                else if (age >= 1 && age < 13)
                {
                    // 儿童：固定生成数量，无波动
                    if (!NoTraitsForChildren) return 0;
                    return ChildrenTraitsMin;
                }
                else
                {
                    // 成人
                    min = minTraitSlots;
                    max = maxTraitSlots;
                    probabilities = TraitProbabilities;
                }
            }
            else
            {
                // 没有Biotech DLC，只使用成人设置
                min = minTraitSlots;
                max = maxTraitSlots;
                probabilities = TraitProbabilities;
            }
            
            // 确保最小值和最大值的有效性
            min = Math.Max(0, min);
            max = Math.Max(min, max);
            max = Math.Min(10, max); // 限制最大特性数为10
            
            // 如果禁用权重系统，使用简单随机
            if (!EnableTraitWeightSystem)
            {
                // 联机兼容：替换 Rand.RangeInclusive
                return MPSafeRandom.RangeInclusive(min, max, pawn, "PickTraitCountUnweighted");
            }
            
            // 更新概率分布
            UpdateProbabilities(probabilities, min, max);
            
            // 过滤出在min和max范围内且概率>0的项
            var validProbabilities = probabilities
                .Where(kvp => kvp.Key >= min && kvp.Key <= max && kvp.Value > 0f)
                .OrderBy(kvp => kvp.Key)
                .ToList();
            
            if (validProbabilities.Count == 0)
            {
                // 如果没有有效概率项（全部设为0或超出范围），回退到均匀随机
                // 联机兼容：替换 Rand.RangeInclusive（context 与上面分支区分开）
                return MPSafeRandom.RangeInclusive(min, max, pawn, "PickTraitCountNoValidProb");
            }
            
            // 使用权重随机选择特性数量
            // 联机兼容：替换 Rand.Value
            float randomValue = MPSafeRandom.Value(pawn, "PickTraitCountWeighted");
            float cumulativeProbability = 0f;
            
            foreach (var kvp in validProbabilities)
            {
                cumulativeProbability += kvp.Value;
                if (randomValue < cumulativeProbability)
                {
                    return kvp.Key;
                }
            }
            
            // 兜底返回最大值
            return validProbabilities.Last().Key;
        }

        #endregion
    }

    [StaticConstructorOnStartup]
    public partial class Qing_Mod : Mod
    {
        public static Qing_ModSettings Settings;

        // 自定义纹理 (懒加载，防止非主线程加载报错)
        private static Texture2D _texCheckboxOn;
        private static Texture2D TexCheckboxOn => _texCheckboxOn ??= ContentFinder<Texture2D>.Get("UI/Settings/CheckboxOn");

        private static Texture2D _texCheckboxOff;
        private static Texture2D TexCheckboxOff => _texCheckboxOff ??= ContentFinder<Texture2D>.Get("UI/Settings/CheckboxOff");

        private static Texture2D _texCheckboxPartial;
        private static Texture2D TexCheckboxPartial => _texCheckboxPartial ??= ContentFinder<Texture2D>.Get("UI/Settings/CheckboxPartial");

        private Vector2 scrollPosition;
        private string searchKey = "";
        private string selectedModSource = "All";

        private bool showActiveOnly = false;
        private bool showDisabledOnly = false;

        // 拖动相关状态
        private bool isDragging = false;
        private bool dragTargetState = true;
        private bool isDraggingPasteColor = false;
        private bool isDraggingPasteCommonality = false;
        private bool isDraggingPastePrice = false;
        private bool isDraggingPasteRarity = false;
        private bool isDraggingResetRow = false;

        private enum SettingsTab { General, Traits, Events, Other, AuthorNote }
        private SettingsTab currentTab = SettingsTab.General;

        /// <summary>
        /// 事件控制页面的二级标签页 - 任务 / 游戏事件
        /// </summary>
        private enum EventsSubTab { Tasks, GameEvents }
        private EventsSubTab currentEventsSubTab = EventsSubTab.Tasks;

        /// <summary>
        /// 特性设置页面的子模式 - 用于切换不同的编辑视图
        /// </summary>
        public enum TraitEditMode
        {
            Probability,  // 概率调节模式（默认）
            Color,        // 颜色设置模式
            Price,        // 价格设置模式
            Rarity        // 稀有度设置模式
        }

        /// <summary>
        /// 当前特性编辑模式
        /// </summary>
        public TraitEditMode currentTraitEditMode = TraitEditMode.Probability;

        // 排序模式
        private enum SortMode { Fixed, RefreshRate, Level, Value }
        private SortMode currentSortMode = SortMode.Fixed;

        private Vector2 scrollPositionAuthor;
        private Vector2 scrollPositionOther;
        private Vector2 scrollPositionEvents;
        private Vector2 scrollPositionTasks;

        public Qing_Mod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<Qing_ModSettings>();

            // 在 Mod 初始化完成后应用设置
            // 使用延迟执行确保 DefDatabase 已加载
            LongEventHandler.ExecuteWhenFinished(() =>
            {
                // 执行顺序：
                // 1. EnsureInitialized() 记录XML原始值
                // 2. ApplyRaritySettings() 修改原始值记录（作为新的"原始值"）
                // 3. ApplySettings() 应用控制面板的自定义设置（覆盖一切）

                // 先确保原始值已记录
                Qing_ModSettings.EnsureInitialized();

                // 应用特性稀有度设置（修改原始值记录）
                TraitRaritySystem.TraitColorLoader.ApplyRaritySettings();

                // 应用控制面板的自定义设置（覆盖一切）
                Settings.ApplySettings();
                // 应用价格偏移设置
                Settings.ApplyPriceSettings();
                // 应用特性修饰工作台设置
                ApplyTraitWorkbenchSettings();

                // 应用任务开关设置（禁用任务将其 rootSelectionWeight 置 0，不再被游戏生成）
                Settings.ApplyTaskSettings();

                if (Settings.ShowDebugLog)
                    LogUtil.Message("[QING_Traits] Mod 初始化完成，已应用所有模组设置");
            });
        }

        public override string SettingsCategory() => "QING_Settings_Category".Translate();

        /// <summary>
        /// 设置窗口关闭时调用（学习自 Vanilla Events Expanded：DefsAlterer.DoAlteration 在 WriteSettings 时执行）
        /// 确保任务开关的修改在关闭设置窗口时立即生效，无需重启游戏
        /// </summary>
        public override void WriteSettings()
        {
            base.WriteSettings();
            Settings?.ApplyTaskSettings();

            // ✅ 设置类缓存统一失效（CacheScope.Settings）
            // 关闭设置窗口是本模组唯一会「改变静态设置缓存」的时机，例如：
            //   - TraitSortSettingsCache：排序按钮显示开关
            //   - ModDetectionUtility_模组检测缓存：模组检测结果
            // 之所以集中放在这里、而不是写进每个控件，是为了避免拖动滑块时反复重建昂贵缓存
            // （模组检测缓存重建需要重扫全部已加载程序集）。
            // 用完全限定名调用，避免本文件为一行代码新增 using。
            QING_Traits.CacheSystem.CacheRegistry.EnsureInitialized();
            QING_Traits.CacheSystem.CacheRegistry.ClearByScope(QING_Traits.CacheSystem.CacheScope.Settings);
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Qing_ModSettings.EnsureInitialized();

            // 为原版标题留出 45 像素的空间
            float topMargin = 45f;
            Rect tabRect = new(inRect.x, inRect.y + topMargin, inRect.width, 40f);
            List<TabRecord> tabs =
            [
                new TabRecord("QING_Settings_Tab_General".Translate(), () => currentTab = SettingsTab.General, currentTab == SettingsTab.General),
                new TabRecord("QING_Settings_Tab_Traits".Translate(), () => currentTab = SettingsTab.Traits, currentTab == SettingsTab.Traits),
                new TabRecord("QING_Settings_Tab_Events".Translate(), () => currentTab = SettingsTab.Events, currentTab == SettingsTab.Events),
                new TabRecord("QING_Settings_Tab_Other".Translate(), () => currentTab = SettingsTab.Other, currentTab == SettingsTab.Other),
                new TabRecord("QING_Settings_Tab_AuthorNote".Translate(), () => currentTab = SettingsTab.AuthorNote, currentTab == SettingsTab.AuthorNote)
            ];
            TabDrawer.DrawTabs(tabRect, tabs);

            // 压缩 Tab 栏与内容区的缝隙（从 12 增加到 15 以达到更近的 2 像素间距）
            Rect contentRect = new(inRect.x, tabRect.yMax - 15f, inRect.width, inRect.height - topMargin - 25f);

            Widgets.DrawMenuSection(contentRect);

            if (currentTab == SettingsTab.General) DoGeneralSettings(contentRect.ContractedBy(20f));
            else if (currentTab == SettingsTab.Traits) DoTraitSettings(contentRect.ContractedBy(10f));
            else if (currentTab == SettingsTab.Events) DoEventsSettings(contentRect.ContractedBy(15f));
            else if (currentTab == SettingsTab.Other) DoOtherSettings(contentRect.ContractedBy(15f));
            else DoAuthorNoteSettings(contentRect.ContractedBy(15f));
        }

        /// <summary>
        /// 绘制事件控制设置页面（含 任务 / 游戏事件 二级标签页）
        /// </summary>
        private void DoEventsSettings(Rect inRect)
        {
            // 二级标签页：任务 / 游戏事件
            float tabHeight = 40f;
            Rect subTabRect = new(inRect.x, inRect.y, inRect.width, tabHeight);
            List<TabRecord> subTabs =
            [
                new TabRecord("QING_Settings_Events_Tab_Tasks".Translate(), () => currentEventsSubTab = EventsSubTab.Tasks, currentEventsSubTab == EventsSubTab.Tasks),
                new TabRecord("QING_Settings_Events_Tab_GameEvents".Translate(), () => currentEventsSubTab = EventsSubTab.GameEvents, currentEventsSubTab == EventsSubTab.GameEvents)
            ];
            TabDrawer.DrawTabs(subTabRect, subTabs);

            // 内容区：紧贴标签栏下方（与主标签页相同的布局手法）
            Rect contentRect = new(inRect.x, subTabRect.yMax - 15f, inRect.width, inRect.height - tabHeight + 15f);

            if (currentEventsSubTab == EventsSubTab.Tasks)
                DoTasksSettings(contentRect);
            else
                DoGameEventsSettings(contentRect);
        }

        /// <summary>
        /// 绘制任务列表（本Mod的 QuestScriptDef），行高按描述文本长度自适应，保证描述完整显示
        /// </summary>
        private void DoTasksSettings(Rect inRect)
        {
            var allModTasks = Qing_ModSettings.GetAllModTasks();
            if (allModTasks == null || allModTasks.Count == 0)
            {
                Widgets.Label(inRect, "QING_Settings_Tasks_NoTasks".Translate());
                return;
            }

            // 计算总高度：每个任务一行，行高由标题 + 自动换行后的描述高度决定
            float rowWidth = inRect.width - 20f;
            float totalHeight = 0f;
            foreach (var questDef in allModTasks)
            {
                totalHeight += GetTaskRowHeight(questDef, rowWidth) + 5f;
            }

            Rect viewRect = new(0f, 0f, rowWidth, totalHeight);
            Widgets.BeginScrollView(inRect, ref scrollPositionTasks, viewRect);

            float y = 0f;
            foreach (var questDef in allModTasks)
            {
                float rowHeight = GetTaskRowHeight(questDef, rowWidth);
                Rect rowRect = new(0f, y, rowWidth, rowHeight);
                DrawTaskRow(rowRect, questDef);
                y += rowHeight + 5f;
            }

            Widgets.EndScrollView();
        }

        /// <summary>
        /// 计算任务行高度（标题区 + 自动换行后的描述高度 + 底部留白），确保描述不被截断
        /// </summary>
        private float GetTaskRowHeight(QuestScriptDef questDef, float rowWidth)
        {
            float descWidth = rowWidth - 45f; // 与描述绘制宽度保持一致
            float descHeight = 0f;
            if (!string.IsNullOrEmpty(questDef.description))
            {
                descHeight = Text.CalcHeight(questDef.description, descWidth);
            }
            // 标题区 30 + 描述高度 + 底部留白 5，最小行高 50
            return Mathf.Max(50f, 30f + descHeight + 5f);
        }

        /// <summary>
        /// 绘制单个任务行
        /// </summary>
        private void DrawTaskRow(Rect rowRect, QuestScriptDef questDef)
        {
            // 背景
            if (Mouse.IsOver(rowRect))
            {
                Widgets.DrawHighlight(rowRect);
            }

            // 悬停提示
            TooltipHandler.TipRegion(rowRect, "QING_Settings_Task_Tooltip".Translate());

            // 任务启用开关
            Rect checkBoxRect = new(rowRect.x, rowRect.y + 10f, 30f, 25f);
            bool isEnabled = Settings.IsTaskEnabled(questDef.defName);
            bool newEnabled = isEnabled;
            Widgets.Checkbox(checkBoxRect.x, checkBoxRect.y, ref newEnabled, 24f);
            if (newEnabled != isEnabled)
            {
                Settings.SetTaskEnabled(questDef.defName, newEnabled);
                // 立即生效：禁用后任务不再被游戏自然任务选择器生成
                Settings.ApplyTaskSettings();
            }

            // 任务名称
            Rect labelRect = new(rowRect.x + 40f, rowRect.y + 5f, rowRect.width - 45f, 25f);
            Widgets.Label(labelRect, questDef.LabelCap);

            // 任务描述（自动换行，占满剩余行高，确保完整显示）
            if (!string.IsNullOrEmpty(questDef.description))
            {
                Rect descRect = new(rowRect.x + 40f, rowRect.y + 30f, rowRect.width - 45f, rowRect.height - 35f);
                GUI.color = Color.grey;
                Widgets.Label(descRect, questDef.description);
                GUI.color = Color.white;
            }
        }

        /// <summary>
        /// 绘制游戏事件列表（按来源Mod分组展示，学习自 Vanilla Events Expanded）
        /// 包含：原版事件系统（IncidentDef）+ 本Mod自定义事件框架（QING_EventDef）
        /// </summary>
        private void DoGameEventsSettings(Rect inRect)
        {
            var allModEvents = Qing_ModSettings.GetAllModEvents();
            var allQingEvents = Qing_ModSettings.GetAllQingEvents();
            bool hasIncidents = allModEvents != null && allModEvents.Count > 0;
            bool hasQingEvents = allQingEvents != null && allQingEvents.Count > 0;

            if (!hasIncidents && !hasQingEvents)
            {
                Widgets.Label(inRect, "QING_Settings_Events_NoEvents".Translate());
                return;
            }

            // 计算总行高：每个事件一行 + 每个来源Mod一个分组标题 + QING事件分组标题
            const float rowHeight = 50f;
            const float headerHeight = 26f;
            float totalHeight = 0f;
            if (hasIncidents)
            {
                string lastMod = null;
                foreach (var incidentDef in allModEvents)
                {
                    string modName = incidentDef.modContentPack?.Name ?? "QING_Traits";
                    if (lastMod != modName)
                    {
                        totalHeight += headerHeight;
                        lastMod = modName;
                    }
                    totalHeight += rowHeight;
                }
            }
            if (hasQingEvents)
            {
                foreach (var qingEvent in allQingEvents)
                {
                    totalHeight += GetQingEventRowHeight(qingEvent, inRect.width - 20f) + 5f;
                }
            }

            Rect viewRect = new(0f, 0f, inRect.width - 20f, totalHeight);
            Widgets.BeginScrollView(inRect, ref scrollPositionEvents, viewRect);

            float y = 0f;

            // ---- 原版事件系统（IncidentDef） ----
            if (hasIncidents)
            {
                string groupMod = null;
                foreach (var incidentDef in allModEvents)
                {
                    string modName = incidentDef.modContentPack?.Name ?? "QING_Traits";
                    if (groupMod != modName)
                    {
                        // 分组标题（来源Mod名称）
                        Rect headerRect = new(0f, y, viewRect.width, headerHeight);
                        Text.Font = GameFont.Tiny;
                        GUI.color = Color.grey;
                        Text.Anchor = TextAnchor.MiddleCenter;
                        Widgets.Label(headerRect, modName);
                        Text.Anchor = TextAnchor.UpperLeft;
                        GUI.color = Color.white;
                        Text.Font = GameFont.Small;
                        y += headerHeight;
                        groupMod = modName;
                    }

                    Rect rowRect = new(0f, y, viewRect.width, 45f);
                    DrawEventRow(rowRect, incidentDef);
                    y += rowHeight;
                }
            }

            // ---- 本Mod自定义事件框架（QING_EventDef，直接平铺，不设分组标题） ----
            if (hasQingEvents)
            {
                foreach (var qingEvent in allQingEvents)
                {
                    float qingRowHeight = GetQingEventRowHeight(qingEvent, viewRect.width);
                    Rect rowRect = new(0f, y, viewRect.width, qingRowHeight);
                    DrawQingEventRow(rowRect, qingEvent);
                    y += qingRowHeight + 5f;
                }
            }

            Widgets.EndScrollView();
        }

        /// <summary>
        /// 绘制单个自定义事件行（QING_EventDef，事件触发框架）
        /// 布局对齐任务列表：开关 + 标题 + 描述（描述自动换行，行高动态）
        /// 开关状态复用 EventEnabledStatus（与 IncidentDef 事件同一套开关数据）
        /// </summary>
        private void DrawQingEventRow(Rect rowRect, QING_Traits.EventSystem.QING_EventDef eventDef)
        {
            if (eventDef == null) return;

            // 背景
            if (Mouse.IsOver(rowRect))
            {
                Widgets.DrawHighlight(rowRect);
            }

            // 事件启用开关
            Rect checkBoxRect = new(rowRect.x, rowRect.y + 10f, 30f, 25f);
            bool isEnabled = Settings.IsEventEnabled(eventDef.defName);
            bool newEnabled = isEnabled;
            Widgets.Checkbox(checkBoxRect.x, checkBoxRect.y, ref newEnabled, 24f);
            if (newEnabled != isEnabled)
            {
                Settings.SetEventEnabled(eventDef.defName, newEnabled);
            }

            // 事件名称（label 为空时回退到 defName）
            Rect labelRect = new(rowRect.x + 40f, rowRect.y + 5f, rowRect.width - 45f, 25f);
            string displayLabel = !eventDef.label.NullOrEmpty() ? eventDef.label : eventDef.defName;
            Widgets.Label(labelRect, displayLabel);

            // 事件描述（可选，自动换行，行高已由 GetQingEventRowHeight 动态计算）
            if (!string.IsNullOrEmpty(eventDef.description))
            {
                Rect descRect = new(rowRect.x + 40f, rowRect.y + 30f, rowRect.width - 45f, rowRect.height - 35f);
                GUI.color = Color.grey;
                Widgets.Label(descRect, eventDef.description);
                GUI.color = Color.white;
            }
        }

        /// <summary>
        /// 计算自定义事件行高度（标题区 + 自动换行后的描述高度 + 底部留白），
        /// 与任务列表 GetTaskRowHeight 保持一致，保证描述完整显示不被截断
        /// </summary>
        private float GetQingEventRowHeight(QING_Traits.EventSystem.QING_EventDef eventDef, float rowWidth)
        {
            float descWidth = rowWidth - 45f; // 与描述绘制宽度保持一致
            float descHeight = 0f;
            if (!string.IsNullOrEmpty(eventDef.description))
            {
                descHeight = Text.CalcHeight(eventDef.description, descWidth);
            }
            // 标题区 30 + 描述高度 + 底部留白 5，最小行高 50
            return Mathf.Max(50f, 30f + descHeight + 5f);
        }

        /// <summary>
        /// 绘制单个事件行
        /// </summary>
        private void DrawEventRow(Rect rowRect, IncidentDef incidentDef)
        {
            // 背景
            if (Mouse.IsOver(rowRect))
            {
                Widgets.DrawHighlight(rowRect);
            }

            // 事件启用开关
            Rect checkBoxRect = new(rowRect.x, rowRect.y + 10f, 30f, 25f);
            bool isEnabled = Settings.IsEventEnabled(incidentDef.defName);
            bool newEnabled = isEnabled;
            Widgets.Checkbox(checkBoxRect.x, checkBoxRect.y, ref newEnabled, 24f);
            if (newEnabled != isEnabled)
            {
                Settings.SetEventEnabled(incidentDef.defName, newEnabled);
            }

            // 事件名称
            Rect labelRect = new(rowRect.x + 40f, rowRect.y + 5f, rowRect.width - 45f, 25f);
            Widgets.Label(labelRect, incidentDef.LabelCap);

            // 事件描述
            if (!string.IsNullOrEmpty(incidentDef.description))
            {
                Rect descRect = new(rowRect.x + 40f, rowRect.y + 28f, rowRect.width - 45f, 15f);
                GUI.color = Color.grey;
                Widgets.Label(descRect, incidentDef.description);
                GUI.color = Color.white;
            }
        }
    }
}