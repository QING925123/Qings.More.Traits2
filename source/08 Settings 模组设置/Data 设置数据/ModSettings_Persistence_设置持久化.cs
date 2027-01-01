using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>设置的读写与旧配置恢复。颜色和稀有度记录保留原嵌套类型和存档键。</summary>
    public partial class Qing_ModSettings
    {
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
            Scribe_Values.Look(ref RaritySettingEnabled, "RaritySettingEnabled", true);
            Scribe_Values.Look(ref ShowTraitNotifications, "ShowTraitNotifications", true);
            Scribe_Values.Look(ref ShowLegendaryCraftNotifications, "ShowLegendaryCraftNotifications", true);
            Scribe_Values.Look(ref ShowDataGeneratorNotifications, "ShowDataGeneratorNotifications", true);
            // 限伤系统设置序列化
            Scribe_Values.Look(ref ShowPassiveFx, "ShowPassiveFx", true);
            Scribe_Values.Look(ref ShowDeathFx, "ShowDeathFx", true);
            Scribe_Values.Look(ref ShowActiveFx, "ShowActiveFx", true);
            Scribe_Values.Look(ref ShowAllFx, "ShowAllFx", true);
            Scribe_Values.Look(ref AdvancedFx, "AdvancedFx", true);
            Scribe_Values.Look(ref CustomShaderFx, "CustomShaderFx", false);
            Scribe_Values.Look(ref FxQuality, "FxQuality", 1);
            FxQuality = AbilityFxQuality.Normalize(FxQuality);
            Scribe_Values.Look(ref EnableSkillAudio, "EnableSkillAudio", true);
            Scribe_Values.Look(ref SkillAudioVolume, "SkillAudioVolume", 100);
            Scribe_Values.Look(ref SkillChargeVolume, "SkillChargeVolume", 80);
            Scribe_Collections.Look(ref MutedSkillSounds, "MutedSkillSounds", LookMode.Value);
            MutedSkillSounds ??= [];
            Scribe_Collections.Look(ref VisualChoices, "VisualChoices", LookMode.Value, LookMode.Value);
            VisualChoices ??= [];
            Scribe_Values.Look(ref ShowLimitDamageMote, "ShowLimitDamageMote", true);
            Scribe_Values.Look(ref RandomTraitSelection, "RandomTraitSelection", false);
            Scribe_Values.Look(ref DisableTraitPriceOffset, "DisableTraitPriceOffset", false);
            
            // 年龄分段特性设置序列化
            // 注意：Scribe_Values.Look 的 defaultValue **只在存档里缺这个键时**才生效，
            // 因此它必须与字段初值保持一致，否则「新装玩家」和「从旧版本升级上来的玩家」
            // 会拿到两套不同的默认行为（1.7 的 ScribeExtractor.ValueFromNode 缺键即返回 defaultValue）。
            // 本文件约定：字段初值 = 新装默认值 = 这里的 defaultValue，三处同改。
            Scribe_Values.Look(ref NoTraitsForBabies, "NoTraitsForBabies", true);
            Scribe_Values.Look(ref NoTraitsForChildren, "NoTraitsForChildren", true);
            Scribe_Values.Look(ref BabyTraitsMin, "BabyTraitsMin", 1);
            Scribe_Values.Look(ref BabyTraitsMax, "BabyTraitsMax", 2);
            Scribe_Values.Look(ref ChildrenTraitsMin, "ChildrenTraitsMin", 1);
            Scribe_Values.Look(ref ChildrenTraitsMax, "ChildrenTraitsMax", 3);
            
            // 特性概率系统序列化（缺键默认值须与字段初值 false 一致）
            Scribe_Values.Look(ref EnableTraitWeightSystem, "EnableTraitWeightSystem", false);
            
            // 初始化概率字典如果为空
            Scribe_Collections.Look(ref TraitProbabilities, "TraitProbabilities", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref ChildrenTraitProbabilities, "ChildrenTraitProbabilities", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref BabyTraitProbabilities, "BabyTraitProbabilities", LookMode.Value, LookMode.Value);
            TraitProbabilities ??= [];
            ChildrenTraitProbabilities ??= [];
            BabyTraitProbabilities ??= [];

            // 特性遗传设置序列化
            Scribe_Values.Look(ref TraitInheritanceEnabled, "TraitInheritanceEnabled", true);
            Scribe_Values.Look(ref TraitInheritanceCount, "TraitInheritanceCount", 1);
            Scribe_Values.Look(ref TraitInheritanceFromMother, "TraitInheritanceFromMother", true);
            Scribe_Values.Look(ref TraitInheritanceFromFather, "TraitInheritanceFromFather", true);
            Scribe_Values.Look(ref TraitInheritanceSharedAlways, "TraitInheritanceSharedAlways", true);

            // UI显示设置序列化
            Scribe_Values.Look(ref ShowForcedPassions, "ShowForcedPassions", true);
            Scribe_Values.Look(ref ShowDisabledWorkTags, "ShowDisabledWorkTags", true);
            Scribe_Values.Look(ref ShowTraitMarkers, "ShowTraitMarkers", true);
            Scribe_Values.Look(ref MarkHostiles, "MarkHostiles", true);
            Scribe_Values.Look(ref MarkPlayerPawns, "MarkPlayerPawns", false);
            Scribe_Values.Look(ref MarkNeutrals, "MarkNeutrals", true);
            Scribe_Values.Look(ref TraitMarkerSize, "TraitMarkerSize", 22);
            TraitMarkerSize = System.Math.Clamp(TraitMarkerSize, 14, 36);
            Scribe_Collections.Look(ref TraitMarkerOverrides, "TraitMarkerOverrides", LookMode.Value, LookMode.Value);
            TraitMarkerOverrides ??= [];
            Scribe_Collections.Look(ref MarkerRules, "TraitMarkerRules", LookMode.Deep);
            MarkerRules ??= [];
            Scribe_Values.Look(ref ShowImmuneHediffs, "ShowImmuneHediffs", true);
            Scribe_Values.Look(ref ShowConflictingTraits, "ShowConflictingTraits", true);
            Scribe_Values.Look(ref ShowSkillForgetRate, "ShowSkillForgetRate", true);
            Scribe_Values.Look(ref showTraitSortButton, "showTraitSortButton", true);
            Scribe_Values.Look(ref traitSortMode, "traitSortMode", TraitSortMode.None);
            Scribe_Values.Look(ref ExpandTraitMechanisms, "ExpandTraitMechanisms", false);
            Scribe_Values.Look(ref PinTraitMechanismsByDefault, "PinTraitMechanismsByDefault", false);
            Scribe_Values.Look(ref MechanismDelay, "MechanismDelay", 0.45f);
            Scribe_Values.Look(ref ShowTraitCompatTags, "ShowTraitCompatTags", true);
            Scribe_Values.Look(ref ShowTraitPoolTags, "ShowTraitPoolTags", true);
            Scribe_Values.Look(ref ExcludeExperienceTraitsFromGrowth, "ExcludeExperienceTraitsFromGrowth", true);
            Scribe_Values.Look(ref EnableUIAnimations, "EnableUIAnimations", false);
            Scribe_Values.Look(ref ShowBioChamberOccupants, "ShowBioChamberOccupants", true);
            Scribe_Values.Look(ref NoticeAutoPopupOnStart, "NoticeAutoPopupOnStart", true);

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

            // 特性池开关（池 defName → 是否启用）
            Scribe_Collections.Look(ref TraitPoolStates, "TraitPoolStates", LookMode.Value, LookMode.Value);
            TraitPoolStates ??= [];

            // 玩家自定义标签（最多 3 个）与手动打标记录
            Scribe_Collections.Look(ref CustomTraitTags, "CustomTraitTags", LookMode.Deep);
            CustomTraitTags ??= [];
            Scribe_Collections.Look(ref EventTagSlots, "EventTagSlots", LookMode.Value, LookMode.Value);
            EventTagSlots ??= [];

            Scribe_Collections.Look(ref TraitTagAssignments, "TraitTagAssignments", LookMode.Deep);
            TraitTagAssignments ??= [];

            TraitCommonalities ??= [];
            TraitMarketValues ??= [];
            EventEnabledStatus ??= [];
            TaskEnabledStatus ??= [];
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
    }
}
