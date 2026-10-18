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
    /// 特性设置页面模块 - 主方法
    /// </summary>
    public partial class Qing_Mod
    {
        /// <summary>
        /// 显示稀有度统计信息
        /// </summary>
        private void ShowRarityStatistics()
        {
            Dictionary<TraitRaritySystem.RarityType, int> rarityCounts = [];
            int totalTraits = 0;
            int unsetTraits = 0;
            
            foreach (var row in allRows)
            {
                string key = $"{row.Def.defName}_{row.Data.degree}";
                TraitRaritySystem.RarityType rarity;
                
                if (Settings.CustomTraitRarities.TryGetValue(key, out var customRarity))
                {
                    rarity = customRarity;
                }
                else
                {
                    rarity = TraitRaritySystem.TraitColorLoader.GetOriginalRarityType(row.Def, row.Data.degree);
                }
                
                if (rarity == TraitRaritySystem.RarityType.Unset)
                {
                    unsetTraits++;
                }
                else
                {
                    if (!rarityCounts.ContainsKey(rarity))
                    {
                        rarityCounts[rarity] = 0;
                    }
                    rarityCounts[rarity]++;
                }
                
                totalTraits++;
            }
            
            // 构建消息字符串
            StringBuilder sb = new();
            sb.AppendLine("QING_Settings_Statistics_Total".Translate(totalTraits));
            sb.AppendLine("QING_Settings_Statistics_Unset".Translate(unsetTraits));
            
            foreach (var pair in rarityCounts.OrderBy(p => p.Key))
            {
                TraitRaritySystem.TraitRarityDef rarityDef = TraitRaritySystem.TraitRarityDefCache.GetRarityDef(pair.Key);
                string rarityName = rarityDef?.label ?? pair.Key.ToString();
                sb.AppendLine($"{rarityName}: {pair.Value}");
            }
            
            // 输出到左上角消息
            Messages.Message(sb.ToString(), MessageTypeDefOf.NeutralEvent);
        }

        /// <summary>
        /// 绘制特性设置页面
        /// </summary>
        /// <param name="inRect">绘制区域</param>
        private void DoTraitSettings(Rect inRect)
        {
            // 当前语言目录名（用于检测语言切换）
            string currentLangFolder = LanguageDatabase.activeLanguage?.folderName;

            // 防御性初始化检查：不仅判断null，还验证数据完整性
            int expectedCount = DefDatabase<RimWorld.TraitDef>.DefCount;
            bool needRebuild = allRows == null || allRows.Count == 0;

            // 语言切换检测：切换语言后原版会重新加载 Def，特性标签会被重新翻译，
            // 但 allRows 是静态缓存不会自动刷新，必须强制重建，否则特性名与悬浮说明仍是旧语言
            if (!needRebuild && allRowsLangFolder != currentLangFolder)
            {
                needRebuild = true;
                LogUtil.Message($"[QING_Traits] 检测到语言变化（{allRowsLangFolder} → {currentLangFolder}），重建特性设置页面缓存");
            }

            if (!needRebuild && expectedCount > 10 && allRows.Count < expectedCount * 0.5)
            {
                needRebuild = true;
                LogUtil.Warning($"[QING_Traits] 特性设置页面数据异常：DefDatabase有{expectedCount}个定义，但allRows只有{allRows.Count}行，触发重建");
            }

            if (needRebuild)
            {
                try
                {
                    allRows = [];
                    HashSet<string> sources = [];
                    int failCount = 0;

                    foreach (RimWorld.TraitDef def in DefDatabase<RimWorld.TraitDef>.AllDefsListForReading.OrderBy(t => t.defName))
                    {
                        string sourceName = def.modContentPack?.Name ?? "Unknown";
                        sources.Add(sourceName);

                        foreach (var data in def.degreeDatas)
                        {
                            try
                            {
                                string rawLabel = !data.label.NullOrEmpty() ? data.label : def.label;

                                // 取记录的原始值；语言切换后 Def 被重新加载，静态缓存未命中的新对象回退到 Def 自身值
                                if (!Qing_ModSettings.originalCommonalities.TryGetValue(data, out float original))
                                {
                                    original = def.degreeDatas.Count <= 1
                                        ? def.GetGenderSpecificCommonality(Gender.None)
                                        : data.commonality;
                                }

                                allRows.Add(new TraitRowData
                                {
                                    Def = def,
                                    Data = data,
                                    Label = rawLabel,
                                    OriginalLabel = rawLabel,
                                    PlainLabel = rawLabel.StripTags(),
                                    ModSource = sourceName,
                                    Tooltip = GetDetailedTraitTip(def, data),
                                    OriginalCommonality = original
                                });
                            }
                            catch (System.Exception ex)
                            {
                                // 单个特性加载失败不影响其他特性，用回退数据填充
                                // 记录详细错误信息以便调试
                                LogUtil.Warning($"[QING_Traits] 特性 '{def.defName}' (degree: {data.degree}) 详细提示获取失败: {ex.Message}");
                                failCount++;
                                string fallbackLabel = !data.label.NullOrEmpty() ? TraitRaritySystem.TraitColorLoader.StripColorTags(data.label) : def.label;
                                allRows.Add(new TraitRowData
                                {
                                    Def = def,
                                    Data = data,
                                    Label = fallbackLabel,
                                    OriginalLabel = fallbackLabel,
                                    PlainLabel = fallbackLabel,
                                    ModSource = sourceName,
                                    Tooltip = def.description ?? "",
                                    OriginalCommonality = Qing_ModSettings.originalCommonalities.TryGetValue(data, out float orig) ? orig : 1f
                                });
                            }
                        }
                    }

                    if (failCount > 0)
                    {
                        LogUtil.Warning($"[QING_Traits] 特性设置页面：{failCount}个特性的详细提示获取失败，已使用回退数据");
                    }

                    allRows = [.. allRows
                        .OrderByDescending(r => Settings.GetCommonality(r.Def, r.Data))
                        .ThenBy(r => r.PlainLabel)];
                    modSources = [.. sources.OrderBy(s => s)];
                    modSources.Insert(0, "All");

                    // 记录本次构建所用语言，供下次绘制时对比以检测语言切换
                    allRowsLangFolder = currentLangFolder;

                    LogUtil.Message($"[QING_Traits] 特性设置页面初始化完成：共加载 {allRows.Count} 行，来源 {modSources.Count} 个（含All）");
                }
                catch (System.Exception ex)
                {
                    LogUtil.Error($"[QING_Traits] 特性设置页面初始化完全失败！错误: {ex.Message}\n堆栈: {ex.StackTrace}");
                    allRows ??= [];
                    modSources ??= ["All"];
                }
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
            QingUI.Panel(headerRect, corners: false);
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
            if (QingUIControls.Button(sourceRect, $"  {"QING_Settings_SourceLabel".Translate(Truncate(selectedModSource, 20))}",
                    tipKey: "QING_Settings_SourceLabel_Tooltip"))
            {
                List<FloatMenuOption> options = [];
                foreach (string source in modSources)
                {
                    options.Add(new FloatMenuOption(source, () => { selectedModSource = source; scrollPosition = Vector2.zero; }));
                }
                Find.WindowStack.Add(new FloatMenu(options));
            }

            // 当前启用显示
            Rect countRect = new(sourceRect.xMax + 15f, headerInner.y, 200f, 30f);
            using (QingUI.WithAnchor(TextAnchor.MiddleLeft))
            {
                Widgets.Label(countRect, "QING_Settings_ActiveCount".Translate(Settings.CountActiveTraits(), allRows.Count));
            }

            Rect resetRect = new(headerInner.xMax - 100f, headerInner.y, 100f, 30f);
            
            // 统计按钮（与重置按钮平行）
            Rect statsRect = new(resetRect.x - 90f, headerInner.y, 80f, 30f);
            if (QingUIControls.Button(statsRect, "QING_Settings_Statistics".Translate(),
                    tipKey: "QING_Settings_Statistics_Tooltip"))
            {
                ShowRarityStatistics();
            }
            
            if (QingUIControls.Button(resetRect, "QING_Settings_ResetAll".Translate(),
                    tipKey: "QING_Settings_ResetAll_Tooltip"))
            {
                Settings.TraitCommonalities.Clear();
                Settings.CustomTraitColors.Clear();
                Settings.TraitMarketValues.Clear();
                Settings.CustomTraitRarities.Clear();
                Settings.ApplySettings();
                Settings.ApplyPriceSettings();
                // 立即应用颜色设置到 degreeData.label，确保游戏内即时生效
                Settings.ApplyColorSettings();
                Settings.Write();
                
                // 清除特性标签颜色缓存，确保颜色变更能立即反映到UI中
                Qing_PatchManager.TraitDegreeData_LabelCap_Patch.ClearColorCache();
                
                // 重置所有行的Label为原始标签
                if (allRows != null)
                {
                    for (int i = 0; i < allRows.Count; i++)
                    {
                        var row = allRows[i];
                        row.Label = row.OriginalLabel;
                        allRows[i] = row;
                    }
                }
                
                Messages.Message("QING_Settings_ResetAllDone".Translate(), MessageTypeDefOf.NeutralEvent);
            }

            // 第二行：复选框和统计
            Rect checkRowRect = new(headerInner.x, headerInner.y + 35f, headerInner.width, 24f);

            // 排序模式按钮
            Rect sortToggleRect = new(resetRect.x - resetRect.width * 3 - 30f, checkRowRect.y, resetRect.width, 24f);
            string sortLabel = currentSortMode switch
            {
                SortMode.Fixed => "QING_Settings_SortMode_Fixed".Translate(),
                SortMode.RefreshRate => "QING_Settings_SortMode_RefreshRate".Translate(),
                SortMode.Level => "QING_Settings_SortMode_Level".Translate(),
                SortMode.Value => "QING_Settings_SortMode_Value".Translate(),
                _ => "QING_Settings_SortMode_Default".Translate()
            };
            if (QingUIControls.Button(sortToggleRect, sortLabel,
                    tipKey: "QING_Settings_SortMode_Tooltip"))
            {
                SortMode oldMode = currentSortMode;
                // 循环切换排序模式
                currentSortMode = currentSortMode switch
                {
                    SortMode.Fixed => SortMode.RefreshRate,
                    SortMode.RefreshRate => SortMode.Level,
                    SortMode.Level => SortMode.Value,
                    SortMode.Value => SortMode.Fixed,
                    _ => SortMode.Fixed
                };
                
                // 如果切换到固定模式，先按概率顺序排一遍
                if (oldMode != SortMode.Fixed && currentSortMode == SortMode.Fixed)
                {
                    allRows = [.. allRows
                        .OrderByDescending(r => Settings.GetCommonality(r.Def, r.Data))
                        .ThenBy(r => r.PlainLabel)];
                }
                else
                {
                    // 其他模式正常排序
                    SortTraitRows();
                }
                
                // 重置滚动位置
                scrollPosition = Vector2.zero;
                SoundDefOf.Click.PlayOneShotOnCamera();
            }

            // 特性颜色设置开关
            Rect colorToggleRect = new(resetRect.x, checkRowRect.y, resetRect.width, 24f);
            string colorLabel = Settings.ColorSettingEnabled ? "QING_Settings_ColorMode_On_Short".Translate() : "QING_Settings_ColorMode_Off_Short".Translate();
            // primary 直接绑到「当前是否启用」：三种模式互斥，被选中的那个亮起来，
            // 比原来三个文字按钮长得一样、要读「开启/关闭」二字才知道状态直观得多。
            if (QingUIControls.Button(colorToggleRect, colorLabel,
                toggled: Settings.ColorSettingEnabled, tipKey: "QING_Settings_ColorMode_Tooltip"))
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
            if (QingUIControls.Button(priceToggleRect, priceLabel,
                toggled: Settings.PriceSettingEnabled, tipKey: "QING_Settings_PriceMode_Tooltip"))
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
            if (QingUIControls.Button(rarityToggleRect, rarityLabel,
                toggled: Settings.RaritySettingEnabled, tipKey: "QING_Settings_RarityMode_Tooltip"))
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

            // 这两个是互斥过滤器：只看启用 / 只看禁用。
            // 宽度从 120 提到 190 —— 自绘开关要同时放「标签 + 44px 胶囊」，120 会把标签挤断行。
            Rect checkActiveRect = new(checkRowRect.x, checkRowRect.y, 190f, 24f);
            QingUIControls.Toggle(checkActiveRect, "QING_Settings_ShowActiveOnly".Translate(), ref showActiveOnly,
                "QING_Settings_ShowActiveOnly_Tooltip");
            if (showActiveOnly) showDisabledOnly = false;

            Rect checkDisabledRect = new(checkActiveRect.xMax + 16f, checkRowRect.y, 190f, 24f);
            QingUIControls.Toggle(checkDisabledRect, "QING_Settings_ShowDisabledOnly".Translate(), ref showDisabledOnly,
                "QING_Settings_ShowDisabledOnly_Tooltip");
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
                Widgets.Label(new Rect(cursorX, titleRect.y, colCurrentRarityWidth, titleRect.height), "QING_Settings_Header_CurrentRarity".Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                cursorX += colCurrentRarityWidth;

                // 标题: 设置
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(new Rect(cursorX, titleRect.y, colSetWidth, titleRect.height), "QING_Settings_Btn_SetRarity".Translate());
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

            // 换成自绘平滑滚动：与 General / Other 页手感一致。
            // 这页是虚拟滚动（只画可见行），本页里 firstIndex/lastIndex 直接用
            // scrollPosition.y 反推 —— 插值产生的小数位置不影响取整结果，
            // 所以接平滑滚动不需要改动虚拟化的计算方式。
            QingUIScroll.Begin(scrollOutRect, ref scrollPosition, viewRect, QingUIScroll.IdTraits);


            int firstIndex = (int)(scrollPosition.y / rowHeight);
            int lastIndex = (int)((scrollPosition.y + scrollOutRect.height) / rowHeight) + 1;
            firstIndex = Mathf.Max(0, firstIndex);
            lastIndex = Mathf.Min(filteredRows.Count, lastIndex);

            for (int i = firstIndex; i < lastIndex; i++)
            {
                Rect rowRect = new(0, i * rowHeight, viewRect.width, rowHeight);
                DrawRow(rowRect, filteredRows[i], colNameWidth, colSourceWidth, colNumWidth, colInputWidth, colValueWidth, colColorWidth, colPriceWidth, colResetWidth);
            }

            QingUIScroll.End();
        }
    }
}
