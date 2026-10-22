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
    /// 特性设置页面模块 - 单行绘制
    /// </summary>
    public partial class Qing_Mod
    {
        /// <summary>
        /// 格式化百分比显示
        /// 功能：
        /// 1. 保留小数点后四位（不显示末尾多余的零）
        /// 2. 小于1%时显示为"&lt;1%"
        /// 3. 大于等于1%时正常显示
        /// </summary>
        /// <param name="value">概率值（0-1范围）</param>
        /// <returns>格式化后的百分比字符串</returns>
        private string FormatPercent(float value)
        {
            float percent = value * 100f;
            
            // 小于1%时显示为"<1%"
            if (percent < 1f && percent > 0f)
            {
                return "<1%";
            }
            // 0%直接显示
            else if (percent <= 0f)
            {
                return "0%";
            }
            // 大于等于1%时显示，去除末尾多余的零
            else
            {
                // 先格式化为4位小数，然后去除末尾的零和小数点
                string formatted = percent.ToString("F4");
                formatted = formatted.TrimEnd('0').TrimEnd('.');
                return formatted + "%";
            }
        }

        /// <summary>
        /// 格式化数值显示
        /// 功能：
        /// 1. 保留小数点后四位
        /// 2. 不显示末尾多余的零
        /// </summary>
        /// <param name="value">数值</param>
        /// <returns>格式化后的数值字符串</returns>
        private string FormatValue(float value)
        {
            // 先格式化为4位小数，然后去除末尾的零和小数点
            string formatted = value.ToString("F4");
            formatted = formatted.TrimEnd('0').TrimEnd('.');
            return formatted;
        }
        /// <summary>
        /// 绘制特性行
        /// </summary>
        /// <param name="rect">行区域</param>
        /// <param name="row">特性行数据</param>
        /// <param name="wName">名称列宽度</param>
        /// <param name="wSource">来源列宽度</param>
        /// <param name="wNum">数值列宽度</param>
        /// <param name="wInput">输入框宽度</param>
        /// <param name="wValue">值显示宽度</param>
        /// <param name="wColor">颜色列宽度</param>
        /// <param name="wPrice">价格列宽度</param>
        /// <param name="wReset">重置按钮宽度</param>
        private void DrawRow(Rect rect, TraitRowData row, float wName, float wSource, float wNum, float wInput, float wValue, float wColor, float wPrice, float wReset)
        {
            if (rect.y % 68 < 34) Widgets.DrawLightHighlight(rect);
            Widgets.DrawHighlightIfMouseover(rect);

            float currentVal = Settings.GetCommonality(row.Def, row.Data);
            float originalVal = row.OriginalCommonality;
            bool isEnabled = currentVal > 0f;

            float cursorX = rect.x + 4f;

            // 0. 复选框与拖动逻辑
            Rect checkRect = new(cursorX, rect.y + 5f, 24f, 24f);
            TooltipHandler.TipRegion(checkRect, "QING_Settings_Checkbox_Tooltip".Translate());

            // 拖动检测
            if (Mouse.IsOver(checkRect))
            {
                if (Event.current.type == EventType.MouseDown)
                {
                    isDragging = true;
                    dragTargetState = !isEnabled;
                    // 如果是启用，恢复为原始值；如果是禁用，设为0
                    float targetVal = dragTargetState ? (originalVal > 0 ? originalVal : 0.01f) : 0f;
                    if (Settings.SetCommonality(row.Def, row.Data, targetVal, notify: false))
                        SoundDefOf.Click.PlayOneShotOnCamera();
                    Event.current.Use();
                }
            }
            if (isDragging && Mouse.IsOver(checkRect) && Event.current.type == EventType.MouseDrag)
            {
                if (isEnabled != dragTargetState)
                {
                    float targetVal = dragTargetState ? (originalVal > 0 ? originalVal : 0.01f) : 0f;
                    Settings.SetCommonality(row.Def, row.Data, targetVal, notify: false);
                }
            }

            Widgets.CheckboxDraw(checkRect.x, checkRect.y, isEnabled, false);

            cursorX += 30f; // Checkbox列宽

            // 1. 特性名称
            // 名称列右侧让出 24px 给「标签」按钮：标签是分类入口，不该挤占内容列宽
            Rect nameRect = new(cursorX, rect.y, wName - 24f, rect.height);

            string traitLabel = row.Label;
            string key = $"{row.Def.defName}_{row.Data.degree}";

            // 只有在启用强制染色时才应用我们的颜色
            if (Settings.ForceColorOverride)
            {
                // 优先级1：使用自定义颜色
                // 优先级2：使用稀有度设置的颜色（从稀有度系统获取）
                // 优先级3：使用原始标签（已有颜色）
                if (Settings.CustomTraitColors.TryGetValue(key, out Color customColor))
                {
                    traitLabel = traitLabel.StripTags().Colorize(customColor);
                }
                else
                {
                    // 尝试从稀有度系统获取颜色
                    var rarityType = TraitRaritySystem.TraitColorLoader.GetTraitRarityType(row.Def, row.Data.degree);
                    var rarityDef = TraitRaritySystem.TraitRarityDefCache.GetRarityDef(rarityType);
                    
                    // 检查稀有度是否有自定义颜色
                    var rarityCustomSettings = Settings.RarityCustomSettingsList.FirstOrDefault(r => r.rarityType == rarityType);
                    Color rarityColor = rarityCustomSettings?.customColor ?? rarityDef?.GetColor() ?? Color.white;

                    // 如果稀有度有颜色设置，应用颜色
                    if (rarityDef != null)
                    {
                        traitLabel = traitLabel.StripTags().Colorize(rarityColor);
                    }
                }
            }

            // 对齐作用域收在 Label 前后：原本是「先设 Anchor，中间算字符串，最后手动还原」，
            // 那样一旦中间任何一步抛异常或提前 return，全局 Anchor 就留在 MiddleLeft 上，
            // 后面所有界面文字都会跟着偏。用 using 就没人需要记得还原。
            using (QingUI.WithAnchor(TextAnchor.MiddleLeft))
            {
                Widgets.Label(nameRect, traitLabel);
            }

            // 只在名称列显示特性介绍
            TooltipHandler.TipRegion(nameRect, row.Tooltip);

            // 1.5 标签按钮：点开给这个特性勾选玩家自定义标签
            //     图标用原版铅笔（TexButton.Rename），1.7 仍存在（qing17 核实 0400208E:F）。
            Rect tagButtonRect = new(cursorX + wName - 22f, rect.y + 5f, 20f, 24f);
            TooltipHandler.TipRegion(tagButtonRect, "QING_TraitTag_ButtonTooltip".Translate());
            if (Widgets.ButtonImage(tagButtonRect, TexButton.Rename))
            {
                Find.WindowStack.Add(new Dialog_TraitTagEditor(row.Def));
            }

            cursorX += wName;

            // 2. 来源
            Rect sourceRect = new(cursorX, rect.y, wSource, rect.height);
            using (QingUI.WithFont(GameFont.Tiny))
            using (QingUI.WithAnchor(TextAnchor.MiddleLeft))
            using (QingUI.WithColor(Color.gray))
            {
                Widgets.Label(sourceRect, row.ModSource);
            }
            cursorX += wSource;

            // 根据当前模式显示不同的内容
            if (!Settings.ColorSettingEnabled && !Settings.PriceSettingEnabled && !Settings.RaritySettingEnabled)
            {
                // 默认概率模式：显示概率调节相关内容
                // 3. 当前几率数值 (显示为百分比)
                Rect numRect = new(cursorX, rect.y, wNum - 10f, rect.height);

                // 显示文本：使用格式化函数
                string percentText = FormatPercent(currentVal);
                using (QingUI.WithAnchor(TextAnchor.MiddleRight))
                {
                    Widgets.Label(numRect, percentText);
                }

                cursorX += wNum;

                // 4. 数值输入框
                Rect inputRect = new(cursorX + 2f, rect.y + 6f, wInput - 4f, 22f);
                // 格式化数值，去除末尾多余的零
                string buffer = FormatValue(currentVal);
                string newBuffer = Widgets.TextField(inputRect, buffer);

                // 概率调节栏悬停提示
                TooltipHandler.TipRegion(inputRect, "QING_Settings_Commonality_Tooltip".Translate());

                if (newBuffer != buffer)
                {
                    if (float.TryParse(newBuffer, out float parsedVal) && parsedVal >= 0f)
                    {
                        Settings.SetCommonality(row.Def, row.Data, parsedVal, notify: true);
                    }
                }

                cursorX += wInput;

                // 5. 进度条
                Rect valueRect = new(cursorX + 5f, rect.y + 6f, wValue - 10f, rect.height - 12f);
                DrawValueButton(valueRect, currentVal, originalVal, row);
                cursorX += wValue;

                // 6. 复制粘贴按钮
                float iconW = 22f;
                float gap = 2f;
                float copyPasteWidth = iconW * 2 + gap * 2;

                Rect copyRect = new(cursorX, rect.y + 6f, iconW, iconW);
                Rect pasteRect = new(copyRect.xMax + gap, copyRect.y, iconW, iconW);

                // 概率模式复制粘贴
                TooltipHandler.TipRegion(copyRect, "QING_Settings_Btn_CopyCommonality_Tooltip".Translate());
                if (Widgets.ButtonImage(copyRect, TexButton.Copy))
                {
                    GUIUtility.systemCopyBuffer = currentVal.ToString("F4");
                    Messages.Message("QING_Settings_Msg_Copied".Translate(), MessageTypeDefOf.PositiveEvent, false);
                }

                TooltipHandler.TipRegion(pasteRect, "QING_Settings_Btn_PasteCommonality_Tooltip".Translate());

                // 拖动逻辑（按住滑动改变）
                if (Mouse.IsOver(pasteRect))
                {
                    if (Event.current.type == EventType.MouseDown && Event.current.button == 0)
                    {
                        isDraggingPasteCommonality = true;
                        PasteCommonality(row, key, true);
                        Event.current.Use();
                    }
                    else if (isDraggingPasteCommonality && Event.current.type == EventType.Repaint)
                    {
                        PasteCommonality(row, key, false);
                    }
                }

                if (Widgets.ButtonImage(pasteRect, TexButton.Paste))
                {
                    PasteCommonality(row, key, true);
                }

                cursorX += copyPasteWidth;

                // 7. 重置按钮
                Rect resetRect = new(cursorX + (wReset - 24f) / 2, rect.y + 5f, 24f, 24f);

                bool commonalityChanged = Math.Abs(currentVal - originalVal) > 0.001f;

                // 默认概率模式：只有概率改变时才显示重置
                bool shouldShowReset = commonalityChanged;
                string resetTooltip = "QING_Settings_ResetRowTooltip".Translate(FormatPercent(originalVal));

                // 显示重置按钮
                if (shouldShowReset)
                {
                    TooltipHandler.TipRegion(resetRect, resetTooltip);

                    // 拖动逻辑
                    if (Mouse.IsOver(resetRect))
                    {
                        if (Event.current.type == EventType.MouseDown && Event.current.button == 0)
                        {
                            isDraggingResetRow = true;
                            ResetRow(row, key, originalVal);
                            Event.current.Use();
                        }
                        else if (isDraggingResetRow && Event.current.type == EventType.Repaint)
                        {
                            ResetRow(row, key, originalVal);
                        }
                    }

                    if (QingUIControls.Button(resetRect, "↺"))
                    {
                        ResetRow(row, key, originalVal);
                    }
                }
            }
            else if (Settings.ColorSettingEnabled)
            {
                // 颜色设置模式：只显示颜色设置
                Rect colorRect = new(cursorX, rect.y + 2f, wColor, rect.height - 4f);
                DrawColorButtons(colorRect, row);
                cursorX += wColor;

                // 复制粘贴按钮
                float iconW = 22f;
                float gap = 2f;
                float copyPasteWidth = iconW * 2 + gap * 2;

                Rect copyRect = new(cursorX, rect.y + 6f, iconW, iconW);
                Rect pasteRect = new(copyRect.xMax + gap, copyRect.y, iconW, iconW);

                // 颜色模式复制粘贴
                TooltipHandler.TipRegion(copyRect, "QING_Settings_Btn_CopyColor_Tooltip".Translate());
                if (Widgets.ButtonImage(copyRect, TexButton.Copy))
                {
                    string hex = "FFFFFF";
                    if (Settings.CustomTraitColors.TryGetValue(key, out Color c))
                    {
                        hex = ColorUtility.ToHtmlStringRGB(c);
                    }
                    else
                    {
                        var match = System.Text.RegularExpressions.Regex.Match(row.Label, @"<color=#([A-Fa-f0-9]{6})>");
                        if (match.Success) hex = match.Groups[1].Value;
                    }

                    GUIUtility.systemCopyBuffer = $"<color=#{hex}>{row.Label.StripTags()}</color>";
                    Messages.Message("QING_Settings_Msg_Copied".Translate(), MessageTypeDefOf.PositiveEvent, false);
                }

                TooltipHandler.TipRegion(pasteRect, "QING_Settings_Btn_PasteColor_Tooltip".Translate());

                // 拖动逻辑（按住滑动改变）
                if (Mouse.IsOver(pasteRect))
                {
                    if (Event.current.type == EventType.MouseDown && Event.current.button == 0)
                    {
                        isDraggingPasteColor = true;
                        PasteColor(key, true);
                        Event.current.Use();
                    }
                    else if (isDraggingPasteColor && Event.current.type == EventType.Repaint)
                    {
                        PasteColor(key, false);
                    }
                }

                if (Widgets.ButtonImage(pasteRect, TexButton.Paste))
                {
                    PasteColor(key, true);
                }

                cursorX += copyPasteWidth;

                // 重置按钮
                Rect resetRect = new(cursorX + (wReset - 24f) / 2, rect.y + 5f, 24f, 24f);

                bool colorChanged = Settings.CustomTraitColors.ContainsKey(key);

                // 颜色设置模式：只有颜色改变时才显示重置
                bool shouldShowReset = colorChanged;
                string resetTooltip = "QING_Settings_ResetColorTooltip".Translate();

                // 显示重置按钮
                if (shouldShowReset)
                {
                    TooltipHandler.TipRegion(resetRect, resetTooltip);

                    // 拖动逻辑
                    if (Mouse.IsOver(resetRect))
                    {
                        if (Event.current.type == EventType.MouseDown && Event.current.button == 0)
                        {
                            isDraggingResetRow = true;
                            ResetRow(row, key, originalVal);
                            Event.current.Use();
                        }
                        else if (isDraggingResetRow && Event.current.type == EventType.Repaint)
                        {
                            ResetRow(row, key, originalVal);
                        }
                    }

                    if (QingUIControls.Button(resetRect, "↺"))
                    {
                        ResetRow(row, key, originalVal);
                    }
                }
            }
            else if (Settings.PriceSettingEnabled)
            {
                // 价格设置模式：只显示价格设置
                Rect priceRect = new(cursorX, rect.y + 2f, wPrice, rect.height - 4f);
                DrawPriceSetting(priceRect, row);
                cursorX += wPrice;

                // 复制粘贴按钮
                float iconW = 22f;
                float gap = 2f;
                float copyPasteWidth = iconW * 2 + gap * 2;

                Rect copyRect = new(cursorX, rect.y + 6f, iconW, iconW);
                Rect pasteRect = new(copyRect.xMax + gap, copyRect.y, iconW, iconW);

                // 价格模式复制粘贴
                float priceVal = 0f;
                if (Settings.TraitMarketValues.TryGetValue(key, out float val))
                {
                    priceVal = val;
                }
                else
                {
                    var fieldMarketValueFactorOffset = HarmonyLib.AccessTools.Field(typeof(TraitDegreeData), "marketValueFactorOffset");
                    object priceValue = fieldMarketValueFactorOffset.GetValue(row.Data);
                    if (priceValue != null)
                    {
                        priceVal = (float)priceValue;
                    }
                }

                TooltipHandler.TipRegion(copyRect, "QING_Settings_Btn_CopyPrice_Tooltip".Translate());
                if (Widgets.ButtonImage(copyRect, TexButton.Copy))
                {
                    GUIUtility.systemCopyBuffer = priceVal.ToString("F2");
                    Messages.Message("QING_Settings_Msg_Copied".Translate(), MessageTypeDefOf.PositiveEvent, false);
                }

                TooltipHandler.TipRegion(pasteRect, "QING_Settings_Btn_PastePrice_Tooltip".Translate());

                // 拖动逻辑（按住滑动改变）
                if (Mouse.IsOver(pasteRect))
                {
                    if (Event.current.type == EventType.MouseDown && Event.current.button == 0)
                    {
                        isDraggingPastePrice = true;
                        PastePrice(row, key, true);
                        Event.current.Use();
                    }
                    else if (isDraggingPastePrice && Event.current.type == EventType.Repaint)
                    {
                        PastePrice(row, key, false);
                    }
                }

                if (Widgets.ButtonImage(pasteRect, TexButton.Paste))
                {
                    PastePrice(row, key, true);
                }

                cursorX += copyPasteWidth;

                // 重置按钮
                Rect resetRect = new(cursorX + (wReset - 24f) / 2, rect.y + 5f, 24f, 24f);

                bool priceChanged = Settings.TraitMarketValues.ContainsKey(key);

                // 价格设置模式：只有价格改变时才显示重置
                bool shouldShowReset = priceChanged;
                string resetTooltip = "QING_Settings_ResetPriceTooltip".Translate();

                // 显示重置按钮
                if (shouldShowReset)
                {
                    TooltipHandler.TipRegion(resetRect, resetTooltip);

                    // 拖动逻辑
                    if (Mouse.IsOver(resetRect))
                    {
                        if (Event.current.type == EventType.MouseDown && Event.current.button == 0)
                        {
                            isDraggingResetRow = true;
                            ResetRow(row, key, originalVal);
                            Event.current.Use();
                        }
                        else if (isDraggingResetRow && Event.current.type == EventType.Repaint)
                        {
                            ResetRow(row, key, originalVal);
                        }
                    }

                    if (QingUIControls.Button(resetRect, "↺"))
                    {
                        ResetRow(row, key, originalVal);
                    }
                }
            }
            else if (Settings.RaritySettingEnabled)
            {
                // 稀有度设置模式：只显示稀有度设置
                float rarityTotalWidth = 120f + 60f + 40f + 40f + 15f;
                Rect rarityRect = new(cursorX, rect.y + 2f, rarityTotalWidth, rect.height - 4f);
                DrawRaritySetting(rarityRect, row);
                cursorX += rarityTotalWidth;
            }
        }

        /// <summary>
        /// 绘制值调节按钮（可视化概率条）
        /// </summary>
        /// <param name="rect">按钮区域</param>
        /// <param name="currentVal">当前值</param>
        /// <param name="originalVal">原始值</param>
        /// <param name="row">特性行数据</param>
        private void DrawValueButton(Rect rect, float currentVal, float originalVal, TraitRowData row)
        {
            // --- 1. 颜色与状态定义 ---
            // 定义三套配色方案：(主色，深色背景，边框色)
            // Tier 1: 0% - 100% (清新天蓝 - 科技感)
            Color colTier1_Main = new(0.29f, 0.74f, 0.87f);
            Color colTier1_Dark = new(0.15f, 0.37f, 0.44f, 0.4f);

            // Tier 2: 100% - 200% (高雅紫罗兰 - 增强感)
            Color colTier2_Main = new(0.85f, 0.4f, 0.9f);
            Color colTier2_Dark = new(0.42f, 0.2f, 0.45f, 0.4f);

            // Tier 3: 200%+ (辉煌金 - 史诗感)
            Color colTier3_Main = new(1f, 0.75f, 0.1f);
            Color colTier3_Dark = new(0.5f, 0.37f, 0.05f, 0.4f);

            float pct = 0f;
            Color barColor = Color.white;
            Color underlayColor = Color.clear; // 用于显示上一阶段的底色
            Color borderColor = Color.gray;

            // --- 2. 逻辑计算 ---
            if (currentVal <= 1.0f)
            {
                pct = currentVal;
                barColor = colTier1_Main;
                underlayColor = new Color(0.1f, 0.1f, 0.1f); // 基础黑底
                borderColor = colTier1_Main * 0.7f; // 边框稍暗
            }
            else if (currentVal <= 2.0f)
            {
                pct = currentVal - 1.0f;
                barColor = colTier2_Main;
                underlayColor = colTier1_Dark; // 背景显示暗蓝色，代表已满100%
                borderColor = colTier2_Main * 0.8f;
            }
            else
            {
                pct = currentVal - 2.0f;
                barColor = colTier3_Main;
                underlayColor = colTier2_Dark; // 背景显示暗紫色，代表已满200%
                borderColor = colTier3_Main * 0.8f;
            }

            // --- 3. 绘制图形 ---
            // A. 绘制总背景框 (深灰底)
            Widgets.DrawBoxSolid(rect, new Color(0.12f, 0.12f, 0.12f));

            // B. 绘制阶段底色 (Underlay) - 让溢出部分看起来是在"满条"的基础上增加
            if (currentVal > 1.0f)
            {
                Widgets.DrawBoxSolid(rect, underlayColor);
            }

            // C. 绘制进度条
            if (currentVal > 0)
            {
                pct = Mathf.Clamp01(pct);
                // 最小可视长度优化：防止刚过线时条太短看不见
                if (pct < 0.02f && currentVal > 0.01f) pct = 0.02f;

                Rect fillRect = new(rect.x, rect.y, rect.width * pct, rect.height);

                // 绘制主条
                Widgets.DrawBoxSolid(fillRect, barColor);

                // (可选) 增加一点高光线，让它看起来不像纸片
                using (QingUI.WithColor(new Color(1f, 1f, 1f, 0.2f)))
                {
                    Widgets.DrawLineHorizontal(fillRect.x, fillRect.y, fillRect.width);
                }
            }

            // D. 绘制边框
            using (QingUI.WithColor(borderColor))
            {
                Widgets.DrawBox(rect);
            }

            // E. 鼠标悬停高亮 (原版效果)
            Widgets.DrawHighlightIfMouseover(rect);

            // --- 4. 绘制文字 (带阴影描边，防止在亮色条上看不清) ---
            string labelText = FormatPercent(currentVal);

            using (QingUI.WithAnchor(TextAnchor.MiddleCenter))
            {
                // 绘制文字阴影 (黑色)
                Rect shadowRect = new(rect.x + 1, rect.y + 1, rect.width, rect.height);
                using (QingUI.WithColor(Color.black))
                {
                    Widgets.Label(shadowRect, labelText);
                }

                // 绘制文字主体 (白色)
                using (QingUI.WithColor(Color.white))
                {
                    Widgets.Label(rect, labelText);
                }
            }

            // --- 5. 交互逻辑 ---
            if (Widgets.ButtonInvisible(rect))
            {
                List<FloatMenuOption> options = [];
                // 定义绝对值选项
                float[] absValues = [0f, 0.1f, 0.25f, 0.5f, 0.75f, 1.0f, 1.3f, 1.6f, 2.0f, 2.5f, 3.0f];

                foreach (float v in absValues)
                {
                    string optionLabel = FormatPercent(v);

                    if (Mathf.Abs(v - 0f) < 0.001f) optionLabel = "QING_Settings_Value_Disabled".Translate();
                    if (Mathf.Abs(v - 1.0f) < 0.001f) optionLabel += " " + "QING_Settings_Value_Standard".Translate();

                    // 特别标注原始值
                    if (Mathf.Abs(v - originalVal) < 0.001f) optionLabel += " " + "QING_Settings_Value_Original".Translate();

                    options.Add(new FloatMenuOption(optionLabel, () =>
                    {
                        Settings.SetCommonality(row.Def, row.Data, v);
                    }));
                }

                // 额外添加一个"重置为原始值"的选项
                if (!absValues.Any(v => Mathf.Abs(v - originalVal) < 0.001f))
                {
                    options.Add(new FloatMenuOption("QING_Settings_Value_ResetToOriginal".Translate(FormatPercent(originalVal)), () =>
                    {
                        Settings.SetCommonality(row.Def, row.Data, originalVal);
                    }));
                }

                Find.WindowStack.Add(new FloatMenu(options));
            }
        }

        /// <summary>
        /// 绘制颜色设置按钮
        /// </summary>
        /// <param name="rect">按钮区域</param>
        /// <param name="row">特性行数据</param>
        private void DrawColorButtons(Rect rect, TraitRowData row)
        {
            _ = $"{row.Def.defName}_{row.Data.degree}";
            float btnW = 75f;

            // 计算居中位置
            float btnX = rect.x + (rect.width - btnW) / 2f;

            // 1. 设置颜色按钮
            Rect setRect = new(btnX, rect.y, btnW, rect.height);
            if (QingUIControls.Button(setRect, "QING_Settings_Btn_SetColor".Translate(), tipKey: "QING_Settings_Btn_SetColor_Tooltip"))
            {
                Find.WindowStack.Add(new Dialog_TraitColorPicker(row.Def, row.Data));
            }
        }

        /// <summary>
        /// 绘制价格设置
        /// </summary>
        /// <param name="rect">设置区域</param>
        /// <param name="row">特性行数据</param>
        private void DrawPriceSetting(Rect rect, TraitRowData row)
        {
            string key = $"{row.Def.defName}_{row.Data.degree}";
            float priceVal = 0f;

            if (Settings.TraitMarketValues.TryGetValue(key, out float val))
            {
                priceVal = val;
            }
            else
            {
                var fieldMarketValueFactorOffset = HarmonyLib.AccessTools.Field(typeof(TraitDegreeData), "marketValueFactorOffset");
                object priceValue = fieldMarketValueFactorOffset.GetValue(row.Data);
                if (priceValue != null)
                {
                    priceVal = (float)priceValue;
                }
            }

            // 价格输入框：TextField 的对齐取的是全局 Text.Anchor，这里显式收回作用域，
            // 免得进入本函数时继承到别处（例如进度条文字）的 MiddleCenter。
            Rect inputRect = new(rect.x + 5f, rect.y + 6f, rect.width - 10f, 22f);
            string buffer = priceVal.ToString("F2");
            string newBuffer;
            using (QingUI.WithAnchor(TextAnchor.UpperLeft))
            {
                newBuffer = Widgets.TextField(inputRect, buffer);
            }

            if (newBuffer != buffer)
            {
                if (float.TryParse(newBuffer, out float parsedVal))
                {
                    Settings.TraitMarketValues[key] = parsedVal;
                    Settings.ApplyPriceSettings();
                    Settings.Write();
                }
            }

            // 价格调节栏悬停提示
            TooltipHandler.TipRegion(inputRect, "QING_Settings_Price_Tooltip".Translate());
        }

        /// <summary>
        /// 绘制稀有度设置
        /// </summary>
        /// <param name="rect">绘制区域</param>
        /// <param name="row">特性行数据</param>
        private void DrawRaritySetting(Rect rect, TraitRowData row)
        {
            // 列宽定义
            float colCurrentRarityWidth = 120f;
            float colSetWidth = 60f;
            float colCopyWidth = 18f;
            float colResetWidth = 24f;
            float gap = 4f;

            float cursorX = rect.x;

            // 获取当前稀有度类型
            string key = $"{row.Def.defName}_{row.Data.degree}";
            TraitRaritySystem.RarityType currentRarity;
            TraitRaritySystem.TraitRarityDef rarityDef = null;
            
            // 判断：是否有用户自定义设置（包括显式设置为Unset的情况）
            bool hasCustomSetting = Settings.CustomTraitRarities.ContainsKey(key);
            
            // 获取XML中配置的稀有度（不包含用户自定义）
            TraitRaritySystem.RarityType xmlRarity = TraitRaritySystem.TraitColorLoader.GetOriginalRarityType(row.Def, row.Data.degree);
            
            if (hasCustomSetting)
            {
                // 有自定义设置（包括Unset状态），直接使用用户设置的值
                currentRarity = Settings.CustomTraitRarities[key];
                // 只有非Unset时才获取稀有度定义
                if (currentRarity != TraitRaritySystem.RarityType.Unset)
                {
                    rarityDef = TraitRaritySystem.TraitRarityDefCache.GetRarityDef(currentRarity);
                }
            }
            else
            {
                // 没有自定义设置，使用XML中配置的稀有度
                currentRarity = xmlRarity;
                if (currentRarity != TraitRaritySystem.RarityType.Unset)
                {
                    rarityDef = TraitRaritySystem.TraitRarityDefCache.GetRarityDef(currentRarity);
                }
            }

            // 显示当前稀有度标签
            string rarityLabel;
            Color rarityColor;
            
            if (currentRarity == TraitRaritySystem.RarityType.Unset)
            {
                // 未设置状态
                rarityLabel = "QING_Settings_NotSet".Translate();
                // 未设置状态：不应用任何自定义颜色，使用特性原始颜色
                rarityColor = Color.gray; // 默认为灰色
            }
            else
            {
                // 有等级设置的状态
                rarityLabel = rarityDef?.label ?? "QING_Settings_NotSet".Translate();
                
                // 使用自定义颜色或默认稀有度颜色
                if (Settings.CustomTraitColors.TryGetValue(key, out Color customColor))
                {
                    rarityColor = customColor;
                }
                else
                {
                    rarityColor = rarityDef?.GetColor() ?? Color.gray;
                }
            }

            Rect labelRect = new(cursorX, rect.y + 6f, colCurrentRarityWidth, 22f);
            using (QingUI.WithAnchor(TextAnchor.MiddleCenter))
            {
                Widgets.Label(labelRect, rarityLabel.Colorize(rarityColor));
            }
            cursorX += colCurrentRarityWidth + gap;

            // 设置按钮：循环切换稀有度（支持所有等级自由循环）
            Rect setButtonRect = new(cursorX, rect.y + 6f, colSetWidth, 22f);
            if (QingUIControls.Button(setButtonRect, "QING_Settings_Btn_SetRarity".Translate(), tipKey: "QING_Settings_Btn_SetRarity_Tooltip"))
            {
                // 定义完整的等级列表（按循环顺序排列）
                List<TraitRaritySystem.RarityType> allRarities =
                [
                    TraitRaritySystem.RarityType.Unset,
                    TraitRaritySystem.RarityType.B,
                    TraitRaritySystem.RarityType.N,
                    TraitRaritySystem.RarityType.R,
                    TraitRaritySystem.RarityType.SR,
                    TraitRaritySystem.RarityType.SSR,
                    TraitRaritySystem.RarityType.UR
                ];
                
                // 找到当前等级在列表中的索引
                int currentIndex = allRarities.IndexOf(currentRarity);
                
                // 安全检查：如果找不到当前等级（理论上不应该发生），从第一个开始
                if (currentIndex < 0 || currentIndex >= allRarities.Count)
                {
                    currentIndex = 0;
                }
                
                // 计算下一个等级的索引（循环）
                int nextIndex = (currentIndex + 1) % allRarities.Count;
                
                // 获取下一个等级
                TraitRaritySystem.RarityType nextRarity = allRarities[nextIndex];
                
                // 应用新的稀有度
                ApplyRarityToTrait(row.Def, row.Data.degree, nextRarity);
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
            cursorX += colSetWidth + gap;

            // 复制按钮
            Rect copyButtonRect = new(cursorX, rect.y + 6f, colCopyWidth, colCopyWidth);
            TooltipHandler.TipRegion(copyButtonRect, "QING_Settings_Btn_CopyCommonality_Tooltip".Translate());
            if (Widgets.ButtonImage(copyButtonRect, TexButton.Copy))
            {
                // 拷贝当前稀有度信息到剪贴板
                string rarityInfo = rarityDef != null ? rarityDef.label : "QING_Settings_NotSet".Translate();
                GUIUtility.systemCopyBuffer = rarityInfo;
                Messages.Message("QING_Settings_Msg_Copied".Translate(), MessageTypeDefOf.PositiveEvent, false);
            }
            cursorX += colCopyWidth + gap;

            // 粘贴按钮
            Rect pasteButtonRect = new(cursorX, rect.y + 6f, colCopyWidth, colCopyWidth);
            TooltipHandler.TipRegion(pasteButtonRect, "QING_Settings_Btn_PasteCommonality_Tooltip".Translate());

            // 拖动逻辑（按住滑动改变）
            if (Mouse.IsOver(pasteButtonRect))
            {
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0)
                {
                    isDraggingPasteRarity = true;
                    PasteRarity(row, key, true);
                    Event.current.Use();
                }
                else if (isDraggingPasteRarity && Event.current.type == EventType.Repaint)
                {
                    PasteRarity(row, key, false);
                }
            }

            if (Widgets.ButtonImage(pasteButtonRect, TexButton.Paste))
            {
                PasteRarity(row, key, true);
            }
            cursorX += colCopyWidth + gap;

            // 重置按钮
            Rect resetButtonRect = new(cursorX, rect.y + 5f, colResetWidth, colResetWidth);

            bool rarityChanged = Settings.CustomTraitRarities.ContainsKey(key);

            // 稀有度设置模式：只有稀有度改变时才显示重置
            bool shouldShowReset = rarityChanged;
            string resetTooltip = "QING_Settings_ResetRarityTooltip".Translate();

            // 显示重置按钮
            if (shouldShowReset)
            {
                TooltipHandler.TipRegion(resetButtonRect, resetTooltip);

                // 拖动逻辑
                if (Mouse.IsOver(resetButtonRect))
                {
                    if (Event.current.type == EventType.MouseDown && Event.current.button == 0)
                    {
                        isDraggingResetRow = true;
                        ResetRarityToDefault(row.Def, row.Data.degree);
                        Event.current.Use();
                    }
                    else if (isDraggingResetRow && Event.current.type == EventType.Repaint)
                    {
                        ResetRarityToDefault(row.Def, row.Data.degree);
                    }
                }

                if (QingUIControls.Button(resetButtonRect, "↺"))
                {
                    ResetRarityToDefault(row.Def, row.Data.degree);
                }
            }
        }
    }
}
