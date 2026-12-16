using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using Verse;
using Verse.Sound;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 特性设置页面模块 - 操作方法
    /// </summary>
    public partial class Qing_Mod
    {
        /// <summary>
        /// 批量切换特性状态
        /// </summary>
        /// <param name="rows">特性行数据列表</param>
        /// <param name="turnOn">是否开启</param>
        private void ToggleAll(List<TraitRowData> rows, bool turnOn)
        {
            if (turnOn)
            {
                foreach (var row in rows)
                {
                    float targetVal = row.OriginalCommonality > 0 ? row.OriginalCommonality : 1.0f;
                    // 如果原本就是0（极少见），设为默认值
                    Settings.SetCommonality(row.Def, row.Data, targetVal, notify: false);
                }
            }
            else
            {
                // 关闭逻辑：需要确保全局至少保留 5 个特性
                int totalActive = Settings.CountActiveTraits();

                // 计算当前列表中有多少是开启的（即即将被关闭的数量）
                int activeInList = rows.Count(r => Settings.GetCommonality(r.Def, r.Data) > 0);

                // 如果全部关闭后剩余数量不足 5 个
                int remaining = totalActive - activeInList;
                int keptCount = 0;

                foreach (var row in rows)
                {
                    if (Settings.GetCommonality(row.Def, row.Data) <= 0) continue; // 已经是关闭的，跳过

                    if (remaining < 5)
                    {
                        // 必须保留，不能关闭
                        remaining++;
                        keptCount++;
                        continue;
                    }

                    Settings.SetCommonality(row.Def, row.Data, 0f, notify: false);
                }

                if (keptCount > 0)
                {
                    Messages.Message("QING_Settings_BulkDisableSafetyMsg".Translate(keptCount), MessageTypeDefOf.NeutralEvent, false);
                }
            }

            Settings.ApplySettings();
            SoundDefOf.Click.PlayOneShotOnCamera();
        }

        /// <summary>
        /// 根据当前排序模式对特性行进行排序
        /// </summary>
        private void SortTraitRows()
        {
            if (allRows == null) return;
            if (currentSortMode == SortMode.Fixed)
                return;

            // 优化：预计算每行的主排序键，一次 O(n) 计算 + 一次排序，
            // 避免比较器里反复插值 key / 反射读价格。排序只在脏标记触发时执行。
            int count = allRows.Count;
            SortEntry[] entries = new SortEntry[count];
            for (int i = 0; i < count; i++)
            {
                TraitRowData row = allRows[i];
                float primary = currentSortMode switch
                {
                    SortMode.RefreshRate => Settings.GetCommonality(row.Def, row.Data),
                    SortMode.Level => GetTraitLevelValue(row.Def, row.Data),
                    SortMode.Value => GetTraitValue(row.Def, row.Data),
                    _ => 0f
                };
                entries[i] = new SortEntry { Row = row, Primary = primary, Label = row.PlainLabel };
            }

            Array.Sort(entries, (a, b) =>
            {
                int cmp = b.Primary.CompareTo(a.Primary);
                if (cmp != 0) return cmp;
                return string.Compare(a.Label, b.Label, StringComparison.Ordinal);
            });

            for (int i = 0; i < count; i++)
            {
                allRows[i] = entries[i].Row;
            }
        }

        private struct SortEntry
        {
            public TraitRowData Row;
            public float Primary;
            public string Label;
        }

        /// <summary>
        /// 获取特性等级值（用于排序）
        /// </summary>
        /// <param name="def">特性定义</param>
        /// <param name="data">特性等级数据</param>
        /// <returns>等级值，越高表示等级越高</returns>
        private float GetTraitLevelValue(RimWorld.TraitDef def, TraitDegreeData data)
        {
            // 从稀有度系统获取等级值
            var rarityType = TraitRaritySystem.TraitColorLoader.GetTraitRarityType(def, data.degree);
            return rarityType switch
            {
                TraitRaritySystem.RarityType.UR => 6f,
                TraitRaritySystem.RarityType.SSR => 5f,
                TraitRaritySystem.RarityType.SR => 4f,
                TraitRaritySystem.RarityType.R => 3f,
                TraitRaritySystem.RarityType.N => 2f,
                TraitRaritySystem.RarityType.B => 1f,
                TraitRaritySystem.RarityType.Unset => 0f,
                _ => 0f
            };
        }

        /// <summary>
        /// 获取特性价值值（用于排序）
        /// </summary>
        /// <param name="def">特性定义</param>
        /// <param name="data">特性等级数据</param>
        /// <returns>价值值，越高表示价值越高</returns>
        /// <summary>TraitDegreeData.marketValueFactorOffset 的 FieldInfo 缓存（#24，只反射一次）</summary>
        private static System.Reflection.FieldInfo cachedMarketValueField;

        private static float ReadMarketValueOffset(TraitDegreeData data)
        {
            cachedMarketValueField ??= HarmonyLib.AccessTools.Field(typeof(TraitDegreeData), "marketValueFactorOffset");
            if (cachedMarketValueField != null && cachedMarketValueField.GetValue(data) is float f)
                return f;
            return 0f;
        }

        private float GetTraitValue(RimWorld.TraitDef def, TraitDegreeData data)
        {
            string key = $"{def.defName}_{data.degree}";
            if (Settings.TraitMarketValues.TryGetValue(key, out float value))
            {
                return value;
            }
            return ReadMarketValueOffset(data);
        }

        /// <summary>
        /// 重置稀有度为XML默认值
        /// </summary>
        /// <param name="traitDef">特性定义</param>
        /// <param name="degree">特性等级</param>
        private void ResetRarityToDefault(RimWorld.TraitDef traitDef, int degree)
        {
            string key = $"{traitDef.defName}_{degree}";
            
            // 移除自定义稀有度设置
            if (Settings.CustomTraitRarities.ContainsKey(key))
            {
                Settings.CustomTraitRarities.Remove(key);
            }
            
            // 获取XML默认稀有度
            var defaultRarity = TraitRaritySystem.TraitColorLoader.GetTraitRarityType(traitDef, degree);
            
            // 重置概率为原始值
            if (Qing_ModSettings.originalCommonalities.TryGetValue(traitDef.degreeDatas.First(d => d.degree == degree), out float originalCommonality))
            {
                Settings.SetCommonality(traitDef, traitDef.degreeDatas.First(d => d.degree == degree), originalCommonality, notify: true);
            }
            
            // 移除自定义价格设置
            if (Settings.TraitMarketValues.ContainsKey(key))
            {
                Settings.TraitMarketValues.Remove(key);
                Settings.ApplyPriceSettings();
            }
            
            // 移除自定义颜色设置
            if (Settings.CustomTraitColors.ContainsKey(key))
            {
                Settings.CustomTraitColors.Remove(key);
            }
            
            // 更新allRows中的Label，使用原始标签
            if (allRows != null)
            {
                int rowIndex = allRows.FindIndex(r => r.Def == traitDef && r.Data.degree == degree);
                if (rowIndex >= 0)
                {
                    // 由于TraitRowData是结构体，需要创建新的实例并替换
                    var newRow = allRows[rowIndex];
                    // 使用原始标签，恢复原始颜色
                    newRow.Label = newRow.OriginalLabel;
                    allRows[rowIndex] = newRow;
                }
            }
            
            // 清除特性标签颜色缓存，确保颜色变更能立即反映到UI中
            Qing_PatchManager.TraitDegreeData_LabelCap_Patch.ClearColorCache();
            // 立即应用颜色设置到 degreeData.label，确保游戏内即时生效
            Settings.ApplyColorSettings();
            
            // 保存设置
            Settings.Write();
        }

        /// <summary>
        /// 应用稀有度到特性
        /// </summary>
        /// <param name="traitDef">特性定义</param>
        /// <param name="degree">特性等级</param>
        /// <param name="rarityType">稀有度类型</param>
        private void ApplyRarityToTrait(RimWorld.TraitDef traitDef, int degree, TraitRaritySystem.RarityType rarityType)
        {
            string key = $"{traitDef.defName}_{degree}";

            if (rarityType == TraitRaritySystem.RarityType.Unset)
            {
                // 未设置状态：将自定义稀有度设为Unset（保留key以支持循环切换），恢复其他原始配置
                
                // 将自定义稀有度设置为Unset（而不是删除key，这样才能在循环中正确识别Unset状态）
                Settings.CustomTraitRarities[key] = TraitRaritySystem.RarityType.Unset;

                // 稀有度变了 → 稀有度池的筛选结果也跟着变，必须让池缓存失效
                TraitPool.TraitPoolRegistry.InvalidateCache();
                
                // 恢复原始概率值
                if (Qing_ModSettings.originalCommonalities.TryGetValue(traitDef.degreeDatas.First(d => d.degree == degree), out float originalCommonality))
                {
                    Settings.SetCommonality(traitDef, traitDef.degreeDatas.First(d => d.degree == degree), originalCommonality, notify: true);
                }
                
                // 移除自定义价格设置
                if (Settings.TraitMarketValues.ContainsKey(key))
                {
                    Settings.TraitMarketValues.Remove(key);
                    Settings.ApplyPriceSettings();
                }
                
                // 移除自定义颜色设置
                if (Settings.CustomTraitColors.ContainsKey(key))
                {
                    Settings.CustomTraitColors.Remove(key);
                }
                
                // 更新allRows中的Label，使用原始标签
                if (allRows != null)
                {
                    int rowIndex = allRows.FindIndex(r => r.Def == traitDef && r.Data.degree == degree);
                    if (rowIndex >= 0)
                    {
                        // 由于TraitRowData是结构体，需要创建新的实例并替换
                        var newRow = allRows[rowIndex];
                        // 使用原始标签，恢复原始颜色
                        newRow.Label = newRow.OriginalLabel;
                        allRows[rowIndex] = newRow;
                    }
                }
                
                // 清除特性标签颜色缓存，确保颜色变更能立即反映到UI中
                Qing_PatchManager.TraitDegreeData_LabelCap_Patch.ClearColorCache();
                // 立即应用颜色设置到 degreeData.label，确保游戏内即时生效
                Settings.ApplyColorSettings();
            }
            else
            {
                // 保存稀有度到自定义字典
                Settings.CustomTraitRarities[key] = rarityType;

                // 稀有度变了 → 稀有度池的筛选结果也跟着变，必须让池缓存失效
                TraitPool.TraitPoolRegistry.InvalidateCache();

                // 获取稀有度定义
                var rarityDef = TraitRaritySystem.TraitRarityDefCache.GetRarityDef(rarityType);
                if (rarityDef == null) return;

                // 获取稀有度自定义设置
                var rarityCustomSettings = Settings.RarityCustomSettingsList.FirstOrDefault(r => r.rarityType == rarityType);

                // 应用概率
                float commonality = rarityCustomSettings?.customCommonality ?? rarityDef.commonality;
                Settings.SetCommonality(traitDef, traitDef.degreeDatas.First(d => d.degree == degree), commonality, notify: true);

                // 应用市场价值偏移
                float marketValueOffset = rarityCustomSettings?.customMarketValueOffset ?? rarityDef.marketValueFactorOffset;
                Settings.TraitMarketValues[key] = marketValueOffset;
                Settings.ApplyPriceSettings();

                // 应用颜色：使用新稀有度的颜色（包括自定义颜色）
                Color color = rarityCustomSettings?.customColor ?? rarityDef.GetColor();
                Settings.CustomTraitColors[key] = color;

                // 清除特性标签颜色缓存，确保颜色变更能立即反映到UI中
                Qing_PatchManager.TraitDegreeData_LabelCap_Patch.ClearColorCache();
                // 立即应用颜色设置到 degreeData.label，确保游戏内即时生效
                Settings.ApplyColorSettings();

                // 更新allRows中的Label，确保特性设置界面显示正确
                if (allRows != null)
                {
                    int rowIndex = allRows.FindIndex(r => r.Def == traitDef && r.Data.degree == degree);
                    if (rowIndex >= 0)
                    {
                        // 由于TraitRowData是结构体，需要创建新的实例并替换
                        var newRow = allRows[rowIndex];
                        // 应用颜色到Label
                        string cleanLabel = TraitRaritySystem.TraitColorLoader.StripColorTags(newRow.Label);
                        string colorHex = ColorUtility.ToHtmlStringRGB(color);
                        newRow.Label = $"<color=#{colorHex}>{cleanLabel}</color>";
                        allRows[rowIndex] = newRow;
                    }
                }
            }

            // 保存设置
            Settings.Write();
        }

        /// <summary>
        /// 粘贴概率值
        /// </summary>
        /// <param name="row">特性行数据</param>
        /// <param name="key">特性键</param>
        /// <param name="showFailureMessage">是否显示失败消息</param>
        private void PasteCommonality(TraitRowData row, string key, bool showFailureMessage = false)
        {
            string input = GUIUtility.systemCopyBuffer;
            if (string.IsNullOrEmpty(input))
            {
                if (showFailureMessage) Messages.Message("QING_Settings_Msg_PasteInvalid".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            if (float.TryParse(input, out float newVal))
            {
                if (newVal < 0f)
                {
                    if (showFailureMessage) Messages.Message("QING_Settings_Msg_PasteInvalid".Translate(), MessageTypeDefOf.RejectInput, false);
                    return;
                }

                float currentVal = Settings.GetCommonality(row.Def, row.Data);
                if (Math.Abs(currentVal - newVal) < 0.001f)
                {
                    return; // 完全一致，直接返回
                }

                if (Settings.SetCommonality(row.Def, row.Data, newVal, notify: false))
                {
                    SoundDefOf.Click.PlayOneShotOnCamera();
                }
            }
            else
            {
                if (showFailureMessage) Messages.Message("QING_Settings_Msg_PasteInvalid".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }

        /// <summary>
        /// 粘贴颜色值
        /// </summary>
        /// <param name="key">特性键</param>
        /// <param name="showFailureMessage">是否显示失败消息</param>
        private void PasteColor(string key, bool showFailureMessage = false)
        {
            string input = GUIUtility.systemCopyBuffer;
            if (string.IsNullOrEmpty(input))
            {
                if (showFailureMessage) Messages.Message("QING_Settings_Msg_PasteInvalid".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            var match = System.Text.RegularExpressions.Regex.Match(input, @"<color=#([A-Fa-f0-9]{6})>");
            if (match.Success)
            {
                string hexStr = match.Groups[1].Value;
                if (ColorUtility.TryParseHtmlString("#" + hexStr, out Color newCol))
                {
                    // 检查是否已有颜色且颜色是否相同
                    if (Settings.CustomTraitColors.TryGetValue(key, out Color existing))
                    {
                        string existingHex = ColorUtility.ToHtmlStringRGB(existing);
                        if (existingHex.Equals(hexStr, StringComparison.OrdinalIgnoreCase))
                        {
                            return; // 完全一致，直接返回，不触发音效或设置逻辑
                        }
                    }

                    Settings.CustomTraitColors[key] = newCol;
                    // 清除特性标签颜色缓存，确保颜色变更能立即反映到UI中
                    Qing_PatchManager.TraitDegreeData_LabelCap_Patch.ClearColorCache();
                    // 立即应用颜色设置到 degreeData.label，确保游戏内即时生效
                    Settings.ApplyColorSettings();
                    SoundDefOf.Click.PlayOneShotOnCamera();
                }
            }
            else
            {
                if (showFailureMessage) Messages.Message("QING_Settings_Msg_PasteInvalid".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }

        /// <summary>
        /// 粘贴价格值
        /// </summary>
        /// <param name="row">特性行数据</param>
        /// <param name="key">特性键</param>
        /// <param name="showFailureMessage">是否显示失败消息</param>
        private void PastePrice(TraitRowData row, string key, bool showFailureMessage = false)
        {
            string input = GUIUtility.systemCopyBuffer;
            if (string.IsNullOrEmpty(input))
            {
                if (showFailureMessage) Messages.Message("QING_Settings_Msg_PasteInvalid".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            if (float.TryParse(input, out float newVal))
            {
                float currentVal = 0f;
                if (Settings.TraitMarketValues.TryGetValue(key, out float val))
                {
                    currentVal = val;
                }
                else
                {
                    var fieldMarketValueFactorOffset = HarmonyLib.AccessTools.Field(typeof(TraitDegreeData), "marketValueFactorOffset");
                    object priceValue = fieldMarketValueFactorOffset.GetValue(row.Data);
                    if (priceValue != null)
                    {
                        currentVal = (float)priceValue;
                    }
                }

                if (Math.Abs(currentVal - newVal) < 0.001f)
                {
                    return; // 完全一致，直接返回
                }

                Settings.TraitMarketValues[key] = newVal;
                Settings.ApplyPriceSettings();
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
            else
            {
                if (showFailureMessage) Messages.Message("QING_Settings_Msg_PasteInvalid".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }

        /// <summary>
        /// 粘贴稀有度值
        /// </summary>
        /// <param name="row">特性行数据</param>
        /// <param name="key">特性键</param>
        /// <param name="showFailureMessage">是否显示失败消息</param>
        private void PasteRarity(TraitRowData row, string key, bool showFailureMessage = false)
        {
            string input = GUIUtility.systemCopyBuffer;
            if (string.IsNullOrEmpty(input))
            {
                if (showFailureMessage) Messages.Message("QING_Settings_Msg_PasteInvalid".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            // 尝试解析稀有度名称
            var allRarities = TraitRaritySystem.TraitRarityDefCache.GetAllRarityDefs();
            var targetRarity = allRarities.FirstOrDefault(r => r.label == input);

            if (targetRarity != null)
            {
                // 检查当前稀有度是否已经相同
                var currentRarity = TraitRaritySystem.TraitColorLoader.GetTraitRarityType(row.Def, row.Data.degree);
                if (currentRarity == targetRarity.rarityType)
                {
                    return; // 完全一致，直接返回
                }

                // 应用稀有度设置
                ApplyRarityToTrait(row.Def, row.Data.degree, targetRarity.rarityType);
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
            else
            {
                if (showFailureMessage) Messages.Message("QING_Settings_RarityNotFound".Translate(input), MessageTypeDefOf.RejectInput, false);
            }
        }

        /// <summary>
        /// 重置行数据
        /// </summary>
        /// <param name="row">特性行数据</param>
        /// <param name="key">特性键</param>
        /// <param name="originalVal">原始值</param>
        private void ResetRow(TraitRowData row, string key, float originalVal)
        {
            bool changed = false;

            // 根据当前模式只重置对应的内容
            if (!Settings.ColorSettingEnabled && !Settings.PriceSettingEnabled && !Settings.RaritySettingEnabled)
            {
                // 默认概率模式：只重置概率
                if (Math.Abs(Settings.GetCommonality(row.Def, row.Data) - originalVal) > 0.001f)
                {
                    Settings.SetCommonality(row.Def, row.Data, originalVal, notify: false);
                    changed = true;
                }
            }
            else if (Settings.ColorSettingEnabled)
            {
                // 颜色设置模式：只重置颜色
                if (Settings.CustomTraitColors.ContainsKey(key))
                {
                    Settings.CustomTraitColors.Remove(key);
                    // 清除特性标签颜色缓存，确保颜色变更能立即反映到UI中
                    Qing_PatchManager.TraitDegreeData_LabelCap_Patch.ClearColorCache();
                    // 立即应用颜色设置到 degreeData.label，确保游戏内即时生效
                    Settings.ApplyColorSettings();
                    changed = true;
                }
            }
            else if (Settings.PriceSettingEnabled)
            {
                // 价格设置模式：只重置价格
                if (Settings.TraitMarketValues.ContainsKey(key))
                {
                    Settings.TraitMarketValues.Remove(key);
                    Settings.ApplyPriceSettings();
                    changed = true;
                }
            }
            else if (Settings.RaritySettingEnabled)
            {
                // 稀有度设置模式：不提供重置功能（因为稀有度设置会同时修改概率和价格）
                changed = false;
            }

            if (changed)
            {
                Settings.Write();
                Settings.ApplySettings();
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
        }
    }
}
