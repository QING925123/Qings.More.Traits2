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
    /// 特性设置页面模块
    /// </summary>
    public partial class Qing_Mod
    {
        /// <summary>
        /// 特性行数据结构
        /// </summary>
        private struct TraitRowData
        {
            public RimWorld.TraitDef Def;
            public TraitDegreeData Data;
            public string Label;
            public string PlainLabel;
            public string ModSource;
            public string Tooltip;
            public float OriginalCommonality;
        }

        /// <summary>
        /// 所有特性行数据
        /// </summary>
        private static List<TraitRowData> allRows;
        /// <summary>
        /// 特性来源列表
        /// </summary>
        private static List<string> modSources;

        /// <summary>
        /// 绘制特性设置页面
        /// </summary>
        /// <param name="inRect">绘制区域</param>
        private void DoTraitSettings(Rect inRect)
        {
            if (allRows == null)
            {
                allRows = [];
                HashSet<string> sources = [];

                foreach (RimWorld.TraitDef def in DefDatabase<RimWorld.TraitDef>.AllDefsListForReading.OrderBy(t => t.defName))
                {
                    string sourceName = def.modContentPack?.Name ?? "Unknown";
                    sources.Add(sourceName);

                    foreach (var data in def.degreeDatas)
                    {
                        string rawLabel = !data.label.NullOrEmpty() ? data.label : def.label;

                        Qing_ModSettings.originalCommonalities.TryGetValue(data, out float original);

                        allRows.Add(new TraitRowData
                        {
                            Def = def,
                            Data = data,
                            Label = rawLabel,
                            PlainLabel = rawLabel.StripTags(),
                            ModSource = sourceName,
                            Tooltip = GetDetailedTraitTip(def, data),
                            OriginalCommonality = original
                        });
                    }
                }
                allRows = [.. allRows
                    .OrderByDescending(r => Settings.GetCommonality(r.Def, r.Data))
                    .ThenBy(r => r.PlainLabel)];
                modSources = [.. sources.OrderBy(s => s)];
                modSources.Insert(0, "All");
            }

            // 处理鼠标释放，结束拖动
            if (Event.current.type == EventType.MouseUp)
            {
                if (isDragging || isDraggingPasteColor || isDraggingPasteCommonality || isDraggingPastePrice || isDraggingPasteRarity || isDraggingResetRow)
                {
                    isDragging = false;
                    isDraggingPasteColor = false;
                    isDraggingPasteCommonality = false;
                    isDraggingPastePrice = false;
                    isDraggingPasteRarity = false;
                    isDraggingResetRow = false;
                    Settings.ApplySettings();
                    Settings.Write(); // 确保写入磁盘
                }
            }

            // 布局常量
            float headerHeight = 80f; // 顶部筛选区高度
            float titleRowHeight = 30f; // 列表标题行高度
            float rowHeight = 34f; // 数据行高度

            Rect headerRect = new(inRect.x, inRect.y, inRect.width, headerHeight);
            Widgets.DrawMenuSection(headerRect);
            Rect headerInner = headerRect.ContractedBy(10f);

            // 第一行：搜索和筛选
            Rect searchRect = new(headerInner.x, headerInner.y, 220f, 30f);
            string newSearch = Widgets.TextField(searchRect, searchKey);
            if (newSearch != searchKey) { searchKey = newSearch; scrollPosition = Vector2.zero; }
            if (string.IsNullOrEmpty(searchKey))
            {
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleLeft;
                GUI.color = Color.gray;
                Widgets.Label(new Rect(searchRect.x + 5, searchRect.y, searchRect.width, searchRect.height), "QING_Settings_SearchPlaceholder".Translate());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;
            }

            Rect sourceRect = new(searchRect.xMax + 15f, headerInner.y, 200f, 30f);
            Text.Anchor = TextAnchor.MiddleLeft;
            if (Widgets.ButtonText(sourceRect, $"  {"QING_Settings_SourceLabel".Translate(Truncate(selectedModSource, 20))}"))
            {
                List<FloatMenuOption> options = [];
                foreach (string source in modSources)
                {
                    options.Add(new FloatMenuOption(source, () => { selectedModSource = source; scrollPosition = Vector2.zero; }));
                }
                Find.WindowStack.Add(new FloatMenu(options));
            }
            Text.Anchor = TextAnchor.UpperLeft;

            // 当前启用显示
            Rect countRect = new(sourceRect.xMax + 15f, headerInner.y, 200f, 30f);
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(countRect, "QING_Settings_ActiveCount".Translate(Settings.CountActiveTraits(), allRows.Count));
            Text.Anchor = TextAnchor.UpperLeft;

            Rect resetRect = new(headerInner.xMax - 100f, headerInner.y, 100f, 30f);
            if (Widgets.ButtonText(resetRect, "QING_Settings_ResetAll".Translate()))
            {
                Settings.TraitCommonalities.Clear();
                Settings.CustomTraitColors.Clear();
                Settings.TraitMarketValues.Clear();
                Settings.CustomTraitRarities.Clear();
                Settings.ApplySettings();
                Settings.ApplyPriceSettings();
                Settings.Write();
                Messages.Message("QING_Settings_ResetAllDone".Translate(), MessageTypeDefOf.NeutralEvent);
            }

            // 第二行：复选框和统计
            Rect checkRowRect = new(headerInner.x, headerInner.y + 35f, headerInner.width, 24f);

            // 排序模式按钮
            Rect sortToggleRect = new(resetRect.x - resetRect.width * 3 - 30f, checkRowRect.y, resetRect.width, 24f);
            string sortLabel = currentSortMode switch
            {
                SortMode.RefreshRate => "刷新率排序",
                SortMode.Level => "等级排序",
                SortMode.Value => "价值排序",
                _ => "排序"
            };
            if (Widgets.ButtonText(sortToggleRect, sortLabel))
            {
                // 循环切换排序模式
                currentSortMode = currentSortMode switch
                {
                    SortMode.RefreshRate => SortMode.Level,
                    SortMode.Level => SortMode.Value,
                    SortMode.Value => SortMode.RefreshRate,
                    _ => SortMode.RefreshRate
                };
                // 重新排序并重置滚动位置
                SortTraitRows();
                scrollPosition = Vector2.zero;
                SoundDefOf.Click.PlayOneShotOnCamera();
            }

            // 特性颜色设置开关
            Rect colorToggleRect = new(resetRect.x, checkRowRect.y, resetRect.width, 24f);
            string colorLabel = Settings.ColorSettingEnabled ? "QING_Settings_ColorMode_On_Short".Translate() : "QING_Settings_ColorMode_Off_Short".Translate();
            if (Widgets.ButtonText(colorToggleRect, colorLabel))
            {
                Settings.ColorSettingEnabled = !Settings.ColorSettingEnabled;
                // 如果开启颜色，则关闭价格和稀有度
                if (Settings.ColorSettingEnabled)
                {
                    Settings.PriceSettingEnabled = false;
                    Settings.RaritySettingEnabled = false;
                }
                SoundDefOf.Click.PlayOneShotOnCamera();
            }

            // 特性价格设置开关
            Rect priceToggleRect = new(resetRect.x - resetRect.width - 10f, checkRowRect.y, resetRect.width, 24f);
            string priceLabel = Settings.PriceSettingEnabled ? "QING_Settings_PriceMode_On_Short".Translate() : "QING_Settings_PriceMode_Off_Short".Translate();
            if (Widgets.ButtonText(priceToggleRect, priceLabel))
            {
                Settings.PriceSettingEnabled = !Settings.PriceSettingEnabled;
                // 如果开启价格，则关闭颜色和稀有度
                if (Settings.PriceSettingEnabled)
                {
                    Settings.ColorSettingEnabled = false;
                    Settings.RaritySettingEnabled = false;
                }
                SoundDefOf.Click.PlayOneShotOnCamera();
            }

            // 特性稀有度设置开关
            Rect rarityToggleRect = new(priceToggleRect.x - priceToggleRect.width - 10f, checkRowRect.y, priceToggleRect.width, 24f);
            string rarityLabel = Settings.RaritySettingEnabled ? "QING_Settings_RarityMode_On_Short".Translate() : "QING_Settings_RarityMode_Off_Short".Translate();
            if (Widgets.ButtonText(rarityToggleRect, rarityLabel))
            {
                Settings.RaritySettingEnabled = !Settings.RaritySettingEnabled;
                // 如果开启稀有度，则关闭颜色和价格
                if (Settings.RaritySettingEnabled)
                {
                    Settings.ColorSettingEnabled = false;
                    Settings.PriceSettingEnabled = false;
                }
                SoundDefOf.Click.PlayOneShotOnCamera();
            }

            Rect checkActiveRect = new(checkRowRect.x, checkRowRect.y, 120f, 24f);
            Widgets.CheckboxLabeled(checkActiveRect, "QING_Settings_ShowActiveOnly".Translate(), ref showActiveOnly);
            if (showActiveOnly) showDisabledOnly = false;

            Rect checkDisabledRect = new(checkActiveRect.xMax + 20f, checkRowRect.y, 120f, 24f);
            Widgets.CheckboxLabeled(checkDisabledRect, "QING_Settings_ShowDisabledOnly".Translate(), ref showDisabledOnly);
            if (showDisabledOnly) showActiveOnly = false;

            // 数据过滤
            var filteredRows = allRows.Where(r =>
            {
                float currentVal = Settings.GetCommonality(r.Def, r.Data);
                bool isActive = currentVal > 0f;

                if (showActiveOnly && !isActive) return false;
                if (showDisabledOnly && isActive) return false;

                if (!string.IsNullOrEmpty(searchKey) && !r.PlainLabel.ToLower().Contains(searchKey.ToLower())) return false;
                if (selectedModSource != "All" && r.ModSource != selectedModSource) return false;

                return true;
            }).ToList();

            // 列表区域
            Rect listRect = new(inRect.x, headerRect.yMax + 10f, inRect.width, inRect.height - headerHeight - 10f);

            // 绘制列标题行
            Rect titleRect = new(listRect.x, listRect.y, listRect.width - 16f, titleRowHeight);
            GUI.color = new Color(1f, 1f, 1f, 0.5f);
            Widgets.DrawLineHorizontal(titleRect.x, titleRect.yMax, titleRect.width);
            GUI.color = Color.white;

            // 定义列宽
            float colResetWidth = 50f; // 重置按钮宽度
            float colValueWidth = 110f; // 值显示宽度
            float colInputWidth = 70f; // 输入框宽度
            float colNumWidth = 70f; // 几率百分比显示宽度
            float colSourceWidth = 120f; // 特性来源宽度
            float colColorWidth = 5f; // 颜色设置列宽度
            float colPriceWidth = 5f; // 价格设置列宽度
            float colCheckboxWidth = 30f; // 启用/禁用复选框宽度
            float colNameBaseWidth = 150f; // 特性名称基础宽度
            
            // 稀有度设置模式的列宽
            float colCurrentRarityWidth = 0f; // 当前稀有度列宽度
            float colSetWidth = 0f; // 设置按钮列宽度

            // 根据当前模式调整列宽
            if (Settings.ColorSettingEnabled)
            {
                colColorWidth = 150f; // 颜色设置列宽度
                colSourceWidth = 120f; // 颜色模式下来源列宽度
            }
            else if (Settings.PriceSettingEnabled)
            {
                colPriceWidth = 110f; // 价格设置列宽度
            }
            else if (Settings.RaritySettingEnabled)
            {
                // 等级设置模式：隐藏颜色和价格列，使用等级设置列
                colColorWidth = 0f;
                colPriceWidth = 0f;
                colNumWidth = 0f;
                colInputWidth = 0f;
                colValueWidth = 0f;
                colResetWidth = 0f; // 隐藏原有的重置按钮列
                
                // 设置稀有度设置模式的列宽
                colCurrentRarityWidth = 120f;
                colSetWidth = 60f;
            }
            else
            {
                // 默认概率模式，隐藏颜色和价格列
                colColorWidth = 0f;
                colPriceWidth = 0f;
            }

            // 计算复制粘贴按钮宽度
            float copyPasteWidth = 10f;
            float iconW = 18f;
            float gap = 4f;
            copyPasteWidth = iconW * 2 + gap * 2;

            // 计算名称列宽度
            float colNameWidth = colNameBaseWidth;

            // 计算所有列的总宽度
            float totalWidth = colResetWidth + colValueWidth + colInputWidth + colNumWidth + colSourceWidth + colCheckboxWidth + colColorWidth + colPriceWidth + colNameWidth + copyPasteWidth + 20f;

            // 确保总宽度不超过窗口宽度
            if (totalWidth > titleRect.width)
            {
                // 如果总宽度超过窗口，按比例缩小所有列
                float scaleFactor = titleRect.width / totalWidth;
                colResetWidth *= scaleFactor;
                colValueWidth *= scaleFactor;
                colInputWidth *= scaleFactor;
                colNumWidth *= scaleFactor;
                colSourceWidth *= scaleFactor;
                colColorWidth *= scaleFactor;
                colPriceWidth *= scaleFactor;
                colNameWidth *= scaleFactor;
                if (copyPasteWidth > 0) copyPasteWidth *= scaleFactor;
            }

            float cursorX = titleRect.x + 4f;

            // 标题: 启用
            Rect checkHeaderRect = new(cursorX, titleRect.y, colCheckboxWidth, titleRect.height);

            // 计算当前状态
            bool anyEnabled = false;
            bool anyDisabled = false;
            foreach (var row in filteredRows)
            {
                if (Settings.GetCommonality(row.Def, row.Data) > 0) anyEnabled = true;
                else anyDisabled = true;
            }

            // 绘制交互逻辑
            if (Widgets.ButtonInvisible(checkHeaderRect))
            {
                bool turnOn = anyDisabled;
                ToggleAll(filteredRows, turnOn);
            }
            TooltipHandler.TipRegion(checkHeaderRect, "QING_Settings_BulkToggleTooltip".Translate());

            // 绘制状态图标
            float checkSize = 20.4f;
            Rect iconRect = new(checkHeaderRect.x + (checkHeaderRect.width - checkSize) / 2, checkHeaderRect.y + (checkHeaderRect.height - checkSize) / 2, checkSize, checkSize);

            if (anyEnabled && !anyDisabled) GUI.DrawTexture(iconRect, TexCheckboxOn);
            else if (!anyEnabled && anyDisabled) GUI.DrawTexture(iconRect, TexCheckboxOff);
            else GUI.DrawTexture(iconRect, TexCheckboxPartial);

            cursorX += colCheckboxWidth;

            // 标题: 特性名称
            Widgets.Label(new Rect(cursorX, titleRect.y, colNameWidth, titleRect.height), "QING_Settings_Header_TraitName".Translate());
            cursorX += colNameWidth;

            // 标题: 来源
            Widgets.Label(new Rect(cursorX, titleRect.y, colSourceWidth, titleRect.height), "QING_Settings_Header_Source".Translate());
            cursorX += colSourceWidth;

            // 根据当前模式显示不同的标题
            if (!Settings.ColorSettingEnabled && !Settings.PriceSettingEnabled && !Settings.RaritySettingEnabled)
            {
                // 默认概率模式：显示概率相关标题
                // 标题: 几率
                Text.Anchor = TextAnchor.MiddleRight;
                Widgets.Label(new Rect(cursorX, titleRect.y, colNumWidth - 10f, titleRect.height), "QING_Settings_Header_Chance".Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                cursorX += colNumWidth;

                // 标题: 数值
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(new Rect(cursorX, titleRect.y, colInputWidth, titleRect.height), "QING_Settings_Header_Value".Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                cursorX += colInputWidth;

                // 标题: 调节
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(new Rect(cursorX, titleRect.y, colValueWidth, titleRect.height), "QING_Settings_Header_Adjust".Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                cursorX += colValueWidth;
            }
            else if (Settings.ColorSettingEnabled)
            {
                // 颜色设置模式：只显示颜色标题
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(new Rect(cursorX, titleRect.y, colColorWidth, titleRect.height), "QING_Settings_Header_Color".Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                cursorX += colColorWidth;
            }
            else if (Settings.PriceSettingEnabled)
            {
                // 价格设置模式：只显示价格标题
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(new Rect(cursorX, titleRect.y, colPriceWidth, titleRect.height), "QING_Settings_Header_Price".Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                cursorX += colPriceWidth;
            }
            else if (Settings.RaritySettingEnabled)
            {
                // 等级设置模式：显示当前等级、设置标题
                colCurrentRarityWidth = 120f;
                colSetWidth = 60f;
                colResetWidth = 40f;

                // 标题: 当前等级
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(new Rect(cursorX, titleRect.y, colCurrentRarityWidth, titleRect.height), "当前等级");
                Text.Anchor = TextAnchor.UpperLeft;
                cursorX += colCurrentRarityWidth;

                // 标题: 设置
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(new Rect(cursorX, titleRect.y, colSetWidth, titleRect.height), "设置");
                Text.Anchor = TextAnchor.UpperLeft;
                cursorX += colSetWidth;
            }
            else
            {
                // 非等级设置模式：不显示复制粘贴和重置的列名
            }

            // 排序特性行
            SortTraitRows();

            // 列表内容
            Rect scrollOutRect = new(listRect.x, listRect.y + titleRowHeight, listRect.width, listRect.height - titleRowHeight);
            float listContentHeight = filteredRows.Count * rowHeight;
            Rect viewRect = new(0, 0, scrollOutRect.width - 16f, listContentHeight);

            Widgets.BeginScrollView(scrollOutRect, ref scrollPosition, viewRect);

            int firstIndex = (int)(scrollPosition.y / rowHeight);
            int lastIndex = (int)((scrollPosition.y + scrollOutRect.height) / rowHeight) + 1;
            firstIndex = Mathf.Max(0, firstIndex);
            lastIndex = Mathf.Min(filteredRows.Count, lastIndex);

            for (int i = firstIndex; i < lastIndex; i++)
            {
                Rect rowRect = new(0, i * rowHeight, viewRect.width, rowHeight);
                DrawRow(rowRect, filteredRows[i], colNameWidth, colSourceWidth, colNumWidth, colInputWidth, colValueWidth, colColorWidth, colPriceWidth, colResetWidth);
            }

            Widgets.EndScrollView();
        }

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

            switch (currentSortMode)
            {
                case SortMode.RefreshRate:
                    // 刷新率排序（从高到低）
                    allRows = [.. allRows
                        .OrderByDescending(r => Settings.GetCommonality(r.Def, r.Data))
                        .ThenBy(r => r.PlainLabel)];
                    break;
                case SortMode.Level:
                    // 等级排序（从高到低）
                    allRows = [.. allRows
                        .OrderByDescending(r => GetTraitLevelValue(r.Def, r.Data))
                        .ThenBy(r => r.PlainLabel)];
                    break;
                case SortMode.Value:
                    // 价值修正排序（从高到低）
                    allRows = [.. allRows
                        .OrderByDescending(r => GetTraitValue(r.Def, r.Data))
                        .ThenBy(r => r.PlainLabel)];
                    break;
            }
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
                _ => 0f
            };
        }

        /// <summary>
        /// 获取特性价值值（用于排序）
        /// </summary>
        /// <param name="def">特性定义</param>
        /// <param name="data">特性等级数据</param>
        /// <returns>价值值，越高表示价值越高</returns>
        private float GetTraitValue(RimWorld.TraitDef def, TraitDegreeData data)
        {
            string key = $"{def.defName}_{data.degree}";
            if (Settings.TraitMarketValues.TryGetValue(key, out float value))
            {
                return value;
            }
            else
            {
                // 获取原始价格值
                var fieldMarketValueFactorOffset = HarmonyLib.AccessTools.Field(typeof(TraitDegreeData), "marketValueFactorOffset");
                object priceValue = fieldMarketValueFactorOffset.GetValue(data);
                if (priceValue != null)
                {
                    return (float)priceValue;
                }
            }
            return 0f;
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
            Rect nameRect = new(cursorX, rect.y, wName, rect.height);
            Text.Anchor = TextAnchor.MiddleLeft;

            string traitLabel = row.Label;
            string key = $"{row.Def.defName}_{row.Data.degree}";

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

            Widgets.Label(nameRect, traitLabel);
            Text.Anchor = TextAnchor.UpperLeft;

            // 只在名称列显示特性介绍
            TooltipHandler.TipRegion(nameRect, row.Tooltip);

            cursorX += wName;

            // 2. 来源
            Rect sourceRect = new(cursorX, rect.y, wSource, rect.height);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = Color.gray;
            Widgets.Label(sourceRect, row.ModSource);
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            cursorX += wSource;

            // 根据当前模式显示不同的内容
            if (!Settings.ColorSettingEnabled && !Settings.PriceSettingEnabled && !Settings.RaritySettingEnabled)
            {
                // 默认概率模式：显示概率调节相关内容
                // 3. 当前几率数值 (显示为百分比)
                Rect numRect = new(cursorX, rect.y, wNum - 10f, rect.height);
                Text.Anchor = TextAnchor.MiddleRight;

                // 显示文本：15%
                string percentText = (currentVal * 100f).ToString("F0") + "%";
                Widgets.Label(numRect, percentText);

                Text.Anchor = TextAnchor.UpperLeft;
                cursorX += wNum;

                // 4. 数值输入框
                Rect inputRect = new(cursorX + 2f, rect.y + 6f, wInput - 4f, 22f);
                string buffer = currentVal.ToString("F2");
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
                    GUIUtility.systemCopyBuffer = currentVal.ToString("F2");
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
                string resetTooltip = "QING_Settings_ResetRowTooltip".Translate((originalVal * 100f).ToString("F0") + "%");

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

                    if (Widgets.ButtonText(resetRect, "↺"))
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

                    if (Widgets.ButtonText(resetRect, "↺"))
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

                    if (Widgets.ButtonText(resetRect, "↺"))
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
                GUI.color = new Color(1f, 1f, 1f, 0.2f);
                Widgets.DrawLineHorizontal(fillRect.x, fillRect.y, fillRect.width);
                GUI.color = Color.white;
            }

            // D. 绘制边框
            GUI.color = borderColor;
            Widgets.DrawBox(rect);
            GUI.color = Color.white;

            // E. 鼠标悬停高亮 (原版效果)
            Widgets.DrawHighlightIfMouseover(rect);

            // --- 4. 绘制文字 (带阴影描边，防止在亮色条上看不清) ---
            string labelText = (currentVal * 100).ToString("F0") + "%";

            Text.Anchor = TextAnchor.MiddleCenter;

            // 绘制文字阴影 (黑色)
            Rect shadowRect = new(rect.x + 1, rect.y + 1, rect.width, rect.height);
            GUI.color = Color.black;
            Widgets.Label(shadowRect, labelText);

            // 绘制文字主体 (白色)
            GUI.color = Color.white;
            Widgets.Label(rect, labelText);

            Text.Anchor = TextAnchor.UpperLeft; // 还原对齐

            // --- 5. 交互逻辑 ---
            if (Widgets.ButtonInvisible(rect))
            {
                List<FloatMenuOption> options = [];
                // 定义绝对值选项
                float[] absValues = [0f, 0.1f, 0.25f, 0.5f, 0.75f, 1.0f, 1.3f, 1.6f, 2.0f, 2.5f, 3.0f];

                foreach (float v in absValues)
                {
                    string optionLabel = (v * 100).ToString("F0") + "%";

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
                    options.Add(new FloatMenuOption("QING_Settings_Value_ResetToOriginal".Translate((originalVal * 100f).ToString("F0") + "%"), () =>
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
            if (Widgets.ButtonText(setRect, "QING_Settings_Btn_SetColor".Translate()))
            {
                Find.WindowStack.Add(new Dialog_TraitColorPicker(row.Def, row.Data));
            }

            // 还原文本对齐
            Text.Anchor = TextAnchor.UpperLeft;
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

            // 价格输入框
            Rect inputRect = new(rect.x + 5f, rect.y + 6f, rect.width - 10f, 22f);
            Text.Anchor = TextAnchor.UpperLeft;
            string buffer = priceVal.ToString("F2");
            string newBuffer = Widgets.TextField(inputRect, buffer);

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

            // 还原文本对齐
            Text.Anchor = TextAnchor.UpperLeft;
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

            // 获取当前稀有度
            var currentRarity = TraitRaritySystem.TraitColorLoader.GetTraitRarityType(row.Def, row.Data.degree);
            var rarityDef = TraitRaritySystem.TraitRarityDefCache.GetRarityDef(currentRarity);

            // 显示当前稀有度
            string rarityLabel = rarityDef?.label ?? "未设置";

            // 优先使用CustomTraitColors中的颜色，否则使用稀有度默认颜色
            string key = $"{row.Def.defName}_{row.Data.degree}";
            Color rarityColor;
            if (Settings.CustomTraitColors.TryGetValue(key, out Color customColor))
            {
                rarityColor = customColor;
            }
            else
            {
                rarityColor = rarityDef?.GetColor() ?? Color.gray;
            }

            Rect labelRect = new(cursorX, rect.y + 6f, colCurrentRarityWidth, 22f);
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(labelRect, rarityLabel.Colorize(rarityColor));
            Text.Anchor = TextAnchor.UpperLeft;
            cursorX += colCurrentRarityWidth + gap;

            // 设置按钮：直接循环切换稀有度
            Rect setButtonRect = new(cursorX, rect.y + 6f, colSetWidth, 22f);
            if (Widgets.ButtonText(setButtonRect, "设置"))
            {
                // 循环切换到下一个稀有度：B -> N -> R -> SR -> SSR -> UR -> B
                var nextRarity = currentRarity switch
                {
                    TraitRaritySystem.RarityType.B => TraitRaritySystem.RarityType.N,
                    TraitRaritySystem.RarityType.N => TraitRaritySystem.RarityType.R,
                    TraitRaritySystem.RarityType.R => TraitRaritySystem.RarityType.SR,
                    TraitRaritySystem.RarityType.SR => TraitRaritySystem.RarityType.SSR,
                    TraitRaritySystem.RarityType.SSR => TraitRaritySystem.RarityType.UR,
                    TraitRaritySystem.RarityType.UR => TraitRaritySystem.RarityType.B,
                    _ => TraitRaritySystem.RarityType.N
                };
                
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
                string rarityInfo = rarityDef != null ? rarityDef.label : "未设置";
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

                if (Widgets.ButtonText(resetButtonRect, "↺"))
                {
                    ResetRarityToDefault(row.Def, row.Data.degree);
                }
            }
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
            
            // 更新allRows中的Label，移除颜色
            if (allRows != null)
            {
                int rowIndex = allRows.FindIndex(r => r.Def == traitDef && r.Data.degree == degree);
                if (rowIndex >= 0)
                {
                    // 由于TraitRowData是结构体，需要创建新的实例并替换
                    var newRow = allRows[rowIndex];
                    // 移除颜色标签
                    newRow.Label = TraitRaritySystem.TraitColorLoader.StripColorTags(newRow.Label);
                    allRows[rowIndex] = newRow;
                }
            }
            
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

            // 保存稀有度到自定义字典
            Settings.CustomTraitRarities[key] = rarityType;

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
                if (showFailureMessage) Messages.Message("未找到对应的稀有度：" + input, MessageTypeDefOf.RejectInput, false);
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