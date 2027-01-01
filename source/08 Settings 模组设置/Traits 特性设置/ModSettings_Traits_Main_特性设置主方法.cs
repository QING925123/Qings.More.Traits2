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
                string key = row.Key;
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
            // ═══════════════════════════════════════════════════════════════
            //  二级标签栏：特性列表 / 标签管理 / 特性标记
            //  放在这里而不是 DispatchTabContent，是为了让「特性」这个主标签页
            //  自己管理层级，主标签栏不必知道内部还有几层。
            // ═══════════════════════════════════════════════════════════════
            EnsureTabLabels();

            Rect subTabRect = new(inRect.x, inRect.y, inRect.width, QingUITabs.Height);
            int clickedSub = QingUITabs.Draw(subTabRect, traitsTabLabels, (int)currentTraitsSubTab,
                QingUITabs.BarIdTraitPool);

            if (clickedSub >= 0 && clickedSub != (int)currentTraitsSubTab)
            {
                currentTraitsSubTab = (TraitsSubTab)clickedSub;
                traitsTabTransitionStart = Time.realtimeSinceStartup;
            }

            float subSlide = QingUITransition.SlideOffset(QingUITransition.Advance(ref traitsTabTransitionStart));
            Rect contentRect = new(inRect.x + subSlide, subTabRect.yMax + QingTheme.GapS, inRect.width,
                inRect.height - QingUITabs.Height - QingTheme.GapS);

            if (currentTraitsSubTab == TraitsSubTab.Markers)
            {
                DrawTraitMarkerSettings(contentRect);
                return;
            }

            if (currentTraitsSubTab == TraitsSubTab.Tags)
            {
                DoTraitTagSettings(contentRect);
                return;
            }

            // 特性列表沿用原有绘制逻辑，只把可用区域缩到二级标签栏下方
            inRect = contentRect;

            // 当前语言目录名（用于检测语言切换）
            string currentLangFolder = LanguageDatabase.activeLanguage?.folderName;

            // 防御性初始化检查：不仅判断null，还验证数据完整性
            int expectedCount = DefDatabase<RimWorld.TraitDef>.DefCount;
            // 行中保存的是已生成的提示文本，进出存档后需切换静态说明与角色提示。
            bool hasGameContext = CanBuildPawnTraitTip;
            bool needRebuild = allRows == null || allRows.Count == 0 || allRowsHasGameContext != hasGameContext;

            // 语言切换检测：切换语言后原版会重新加载 Def，特性标签会被重新翻译，
            // 但 allRows 是静态缓存不会自动刷新，必须强制重建，否则特性名与悬浮说明仍是旧语言
            if (!needRebuild && allRowsLangFolder != currentLangFolder)
            {
                needRebuild = true;
                LogUtil.Message($"检测到语言变化（{allRowsLangFolder} → {currentLangFolder}），重建特性设置页面缓存");
            }

            if (!needRebuild && expectedCount > 10 && allRows.Count < expectedCount * 0.5)
            {
                needRebuild = true;
                LogUtil.Warning($"特性设置页面数据异常：DefDatabase有{expectedCount}个定义，但allRows只有{allRows.Count}行，触发重建");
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
                        if (TraitAvailability.IsInternal(def)) continue;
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
                                    Key = $"{def.defName}_{data.degree}",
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
                                LogUtil.Warning($"特性 '{def.defName}' (degree: {data.degree}) 详细提示获取失败: {ex}");
                                failCount++;
                                string fallbackLabel = !data.label.NullOrEmpty() ? TraitRaritySystem.TraitColorLoader.StripColorTags(data.label) : def.label;
                                allRows.Add(new TraitRowData
                                {
                                    Def = def,
                                    Data = data,
                                    Key = $"{def.defName}_{data.degree}",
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
                        LogUtil.Warning($"特性设置页面：{failCount}个特性的详细提示获取失败，已使用回退数据");
                    }

                    allRows = [.. allRows
                        .OrderByDescending(r => Settings.GetCommonalityForKey(r.Def, r.Data, r.Key))
                        .ThenBy(r => r.PlainLabel)];
                    modSources = [.. sources.OrderBy(s => s)];
                    modSources.Insert(0, "All");

                    // 记录本次构建所用语言，供下次绘制时对比以检测语言切换
                    allRowsLangFolder = currentLangFolder;
                    allRowsHasGameContext = hasGameContext;
                    rowsNeedSort = true;

                    LogUtil.Message($"特性设置页面初始化完成：共加载 {allRows.Count} 行，来源 {modSources.Count} 个（含All）");
                }
                catch (System.Exception ex)
                {
                    LogUtil.Error($"特性设置页面初始化完全失败！错误: {ex}");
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

            // ═══ 布局常量 ═══════════════════════════════════════════════
            // 题头从两行（80px）改成三行分区（126px），每行各管一件事：
            //   A：搜索 / 来源 / 池           ｜ 统计 / 重置全部
            //   B：只看已启用 / 只看已禁用     ｜ 当前启用计数
            //   C：排序模式                   ｜ 编辑列四段单选
            // 三行统一用 HeaderFlow 游标取块：取一块就把游标推进一格，宽度不够可以先 LeftFits 问一声。
            // 旧布局是「左边从 x 往右加、右边从 xMax 往左推」两套坐标各画各的，互相之间没有任何
            // 碰撞检测 —— 每加一个按钮就有盖住另一边的风险，这次被折叠掉的就是被盖住的那几个。
            // 高度验算：上内边距 10 + 30 + 8 + 26 + 8 + 30 + 下边距 14 = 126。
            float headerHeight = 126f; // 顶部筛选区高度（三行分区）
            float titleRowHeight = 30f; // 列表标题行高度
            float rowHeight = 34f; // 数据行高度

            Rect headerRect = new(inRect.x, inRect.y, inRect.width, headerHeight);
            QingUI.Panel(headerRect, corners: false);
            Rect headerInner = headerRect.ContractedBy(10f);

            // ── 行 A（高 30）：搜索 + 来源 + 池 ｜ 统计 + 重置全部 ──────────
            HeaderFlow flowA = new(new Rect(headerInner.x, headerInner.y, headerInner.width, 30f));

            // 先从右端取走两个固定宽度按钮 —— 左侧的搜索框才知道自己还能弹性拿多少
            Rect resetRect = flowA.Right(100f);
            Rect statsRect = flowA.Right(80f);

            // 搜索框弹性：剩余宽度扣掉「来源 200 + 池 180 + 两个间隙」，夹在 180~320。
            // 窗口再窄也不会把搜索框压没；真到极限时由 Left 自己截断，宁可池窄一点也不藏搜索框。
            float searchWidth = Mathf.Clamp(flowA.RemainingLeft - 200f - 180f - QingTheme.GapM * 2f, 180f, 320f);
            Rect searchRect = flowA.Left(searchWidth);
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

            Rect sourceRect = flowA.Left(200f);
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

            // ═══ 池筛选（下拉） ═══
            // 池在这里只承担「筛选特性」的职责，不提供任何开关 ——
            // 哪些池参与抽取、怎么抽，由作者在 Def 里定，玩家不需要理解池的内部口径。
            // 候选来自 TraitPoolRegistry.GetFilterablePoolKeys()：
            //   级别池（B/N/R/SR/SSR/UR）→ 跨档池（任意已标注 / 作者显式标注）→ 标签池（含玩家自定义标签）。
            // 内部口径的池（全池 / 仅 QING / 原版池 / 死境循环池）不会出现在这里。
            Rect poolFilterRect = flowA.Left(180f);
            string poolFilterLabel = selectedTraitPoolFilter == "All"
                ? "QING_Settings_PoolAll".Translate()
                : TraitPool.TraitPoolUtility.GetPoolLabel(selectedTraitPoolFilter);
            if (QingUIControls.Button(poolFilterRect, $"  {"QING_Settings_PoolLabel".Translate(Truncate(poolFilterLabel, 14))}",
                    tipKey: "QING_Settings_PoolLabel_Tooltip"))
            {
                List<FloatMenuOption> poolOptions = [];
                poolOptions.Add(new FloatMenuOption("QING_Settings_PoolAll".Translate(), () =>
                {
                    selectedTraitPoolFilter = "All";
                    scrollPosition = Vector2.zero;
                }));

                List<string> filterablePools = TraitPool.TraitPoolRegistry.GetFilterablePoolKeys();
                for (int i = 0; i < filterablePools.Count; i++)
                {
                    string poolKey = filterablePools[i];
                    poolOptions.Add(new FloatMenuOption(TraitPool.TraitPoolUtility.GetPoolLabel(poolKey), () =>
                    {
                        selectedTraitPoolFilter = poolKey;
                        scrollPosition = Vector2.zero;
                    }));
                }

                Find.WindowStack.Add(new FloatMenu(poolOptions));
            }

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

            // ── 行 B（高 26）：只看已启用 / 只看已禁用 ｜ 当前启用计数 ──────
            HeaderFlow flowB = new(new Rect(headerInner.x, headerInner.y + 38f, headerInner.width, 26f));

            // 这两个是互斥过滤器：只看启用 / 只看禁用。
            // 宽度 190 —— 自绘开关要同时放「标签 + 44px 胶囊」，120 会把标签挤断行。
            Rect checkActiveRect = flowB.Left(190f);
            QingUIControls.Toggle(checkActiveRect, "QING_Settings_ShowActiveOnly".Translate(), ref showActiveOnly,
                "QING_Settings_ShowActiveOnly_Tooltip");
            if (showActiveOnly) showDisabledOnly = false;

            Rect checkDisabledRect = flowB.Left(190f);
            QingUIControls.Toggle(checkDisabledRect, "QING_Settings_ShowDisabledOnly".Translate(), ref showDisabledOnly,
                "QING_Settings_ShowDisabledOnly_Tooltip");
            if (showDisabledOnly) showActiveOnly = false;

            // 计数右对齐：它不参与左侧竞争，任何窗口宽度都挤不掉过滤开关
            Rect countRect = flowB.Right(220f);
            // ── 行 C（高 30）：排序模式 ｜ 编辑列四段单选 ───────────────
            HeaderFlow flowC = new(new Rect(headerInner.x, headerInner.y + 72f, headerInner.width, 30f));

            // 排序模式按钮：点一下循环切换
            Rect sortToggleRect = flowC.Left(130f);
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
                        .OrderByDescending(r => Settings.GetCommonalityForKey(r.Def, r.Data, r.Key))
                        .ThenBy(r => r.PlainLabel)];
                }
                else
                {
                    // 其他模式正常排序
                    SortTraitRows();
                    rowsNeedSort = false;
                    lastSortRevision = Settings.DisplayRevision;
                }

                // 重置滚动位置
                scrollPosition = Vector2.zero;
                SoundDefOf.Click.PlayOneShotOnCamera();
            }

            // 编辑列：原来是「颜色设置：关 / 价格设置：关 / 等级设置：关」三个按钮平铺 320px，
            // 表达的全是同一件事 —— 现在要编辑哪一列。三个按钮长得一样，还得读「开/关」二字才知道
            // 谁亮着；改成一条四段单选后：亮着的那段就是答案，横向只占一条，也没有歧义。
            // 索引顺序与真实状态一一对应：0 几率（三个开关全关）／1 等级／2 价格／3 颜色。
            // 字段与存档格式一概不变，只是把「三个布尔」换成同一种三选一的界面表达。
            int activeEditMode = Settings.ColorSettingEnabled ? 3
                : (Settings.PriceSettingEnabled ? 2
                : (Settings.RaritySettingEnabled ? 1 : 0));
            Rect editModeRect = flowC.Right(Mathf.Min(360f, Mathf.Max(0f, flowC.RemainingLeft)));
            if (editModeRect.width > 0f)
            {
                int clickedEditMode = QingUITabs.Draw(editModeRect, traitsEditLabels, activeEditMode,
                    QingUITabs.BarIdTraitEditMode);
                if (clickedEditMode >= 0 && clickedEditMode != activeEditMode)
                {
                    Settings.ColorSettingEnabled = clickedEditMode == 3;
                    Settings.PriceSettingEnabled = clickedEditMode == 2;
                    Settings.RaritySettingEnabled = clickedEditMode == 1;
                    // 列结构变了，滚动位置重置一下，免得停在一个「行号映射已经变了」的位置上
                    scrollPosition = Vector2.zero;
                }
                // 整条一个 tooltip：四段讲的本来就是同一件事（互斥，只能选一个）
                TooltipHandler.TipRegion(editModeRect, "QING_Settings_EditMode_Tooltip".Translate());
            }

            // 排序特性行（#22：脏标记 + 设置版本号，未变更时不重排）
            if (rowsNeedSort || lastSortRevision != Settings.DisplayRevision)
            {
                SortTraitRows();
                rowsNeedSort = false;
                lastSortRevision = Settings.DisplayRevision;
            }

            // 先排后筛。概率编辑即便暂不 ApplySettings，也会递增池版本。
            var key = new TraitFilterKey(allRows, Settings, Settings.DisplayRevision,
                TraitPool.TraitPoolRegistry.IndexVersion, currentSortMode, searchKey, selectedModSource,
                selectedTraitPoolFilter, showActiveOnly, showDisabledOnly);
            if (lastFilter != key)
                RebuildTraitFilter(key);

            int activeCount = filteredGlobalActiveCount;
            bool anyEnabledForFiltered = filteredHasEnabled;
            bool anyDisabledForFiltered = filteredHasDisabled;

            // 用筛选前累计的全局启用数绘制页眉。
            using (QingUI.WithAnchor(TextAnchor.MiddleRight))
            {
                Widgets.Label(countRect, "QING_Settings_ActiveCount".Translate(activeCount, allRows.Count));
            }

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

            // 计算当前状态（已在筛选循环中统计完成，#23）
            bool anyEnabled = anyEnabledForFiltered;
            bool anyDisabled = anyDisabledForFiltered;

            // 绘制交互逻辑
            if (Widgets.ButtonInvisible(checkHeaderRect))
            {
                bool turnOn = anyDisabled;
                ToggleAll(filteredRowIndices.ConvertAll(static i => allRows[i]), turnOn);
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

            // 列表内容
            Rect scrollOutRect = new(listRect.x, listRect.y + titleRowHeight, listRect.width, listRect.height - titleRowHeight);
            float listContentHeight = filteredRowIndices.Count * rowHeight;
            Rect viewRect = new(0, 0, scrollOutRect.width - 16f, listContentHeight);

            // 换成自绘平滑滚动：与 General / Other 页手感一致。
            // 这页是虚拟滚动（只画可见行），本页里 firstIndex/lastIndex 直接用
            // scrollPosition.y 反推 —— 插值产生的小数位置不影响取整结果，
            // 所以接平滑滚动不需要改动虚拟化的计算方式。
            QingUIScroll.Begin(scrollOutRect, ref scrollPosition, viewRect, QingUIScroll.IdTraits);


            int firstIndex = (int)(scrollPosition.y / rowHeight);
            int lastIndex = (int)((scrollPosition.y + scrollOutRect.height) / rowHeight) + 1;
            firstIndex = Mathf.Max(0, firstIndex);
            lastIndex = Mathf.Min(filteredRowIndices.Count, lastIndex);

            for (int i = firstIndex; i < lastIndex; i++)
            {
                Rect rowRect = new(0, i * rowHeight, viewRect.width, rowHeight);
                DrawRow(rowRect, allRows[filteredRowIndices[i]], colNameWidth, colSourceWidth, colNumWidth, colInputWidth, colValueWidth, colColorWidth, colPriceWidth, colResetWidth);
            }

            QingUIScroll.End();
        }

        private void RebuildTraitFilter(TraitFilterKey key)
        {
            lastFilter = default;
            filteredRowIndices.Clear();
            int activeCount = 0;
            bool anyEnabledForFiltered = false;
            bool anyDisabledForFiltered = false;
            bool hasSearchKeyword = !string.IsNullOrEmpty(searchKey);
            bool filterBySource = selectedModSource != "All";
            bool filterByPool = selectedTraitPoolFilter != "All";
            for (int i = 0; i < allRows.Count; i++)
            {
                TraitRowData row = allRows[i];

                // 页眉统计全部可见定义，必须在应用搜索和池筛选之前计数。
                bool rowActive = Settings.GetCommonalityForKey(row.Def, row.Data, row.Key) > 0f;
                if (rowActive) activeCount++;
                if (showActiveOnly && !rowActive) continue;
                if (showDisabledOnly && rowActive) continue;

                // OrdinalIgnoreCase：大小写不敏感，但不做 culture 折叠、不产生临时字符串
                if (hasSearchKeyword && row.PlainLabel.IndexOf(searchKey, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (filterBySource && row.ModSource != selectedModSource) continue;

                // 池筛选：只保留落在该池里的（特性, 等级）行。
                // 走 TraitPoolRegistry.PoolContains 而不是自己判，是为了让这里与抽取端用的是同一套口
                // （标签池、池引用池、稀有度池全都自动支持）。
                if (filterByPool && !TraitPool.TraitPoolRegistry.PoolContains(selectedTraitPoolFilter, row.Def, row.Data)) continue;

                filteredRowIndices.Add(i);

                // 表头三态复选框统计（与被过滤掉的行无关）
                if (rowActive) anyEnabledForFiltered = true;
                else anyDisabledForFiltered = true;
            }

            filteredGlobalActiveCount = activeCount;
            filteredHasEnabled = anyEnabledForFiltered;
            filteredHasDisabled = anyDisabledForFiltered;
            lastFilter = key;
        }

        // ═══════════════════════════════════════════════════════════
        // 题头游标布局
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 【题头游标布局】一行里「从左往右」与「从右往左」两个游标。
        ///
        /// 用它替换手算坐标的理由：旧题头是左边控件从 x 依次加宽、右边控件从 xMax 依次减宽，
        /// 两边谁也不知道对方占了哪一段，加一个按钮就有可能盖住另一个（这次被折叠掉的就是被盖住的）。
        /// 改成游标后，每取一块都会把游标推进「宽度 + GapM」：
        ///   · Left(180) 拿一段左对齐的块，Right(100) 拿一段右对齐的块；
        ///   · 两者共用同一个剩余量 RemainingLeft，天然不会重叠；
        ///   · 想加按钮？多写一行就行，位置自动让开。
        ///
        /// 是 struct 且不持有任何引用：每次绘制只活在栈上，不产生 GC 分配。
        /// </summary>
        private struct HeaderFlow
        {
            private float leftX;   // 左游标：下一个左对齐块的左边界
            private float rightX;  // 右游标：下一个右对齐块的右边界
            private readonly float y;
            private readonly float h;

            public HeaderFlow(Rect row)
            {
                leftX = row.x;
                rightX = row.xMax;
                y = row.y;
                h = row.height;
            }

            /// <summary>左右游标之间还剩多少可用宽度（未扣间隙）。</summary>
            public float RemainingLeft => rightX - leftX;

            /// <summary>剩余宽度放得下这一块吗？极端窄窗口下用它决定要不要整块折叠。</summary>
            public bool LeftFits(float width) => RemainingLeft >= width;

            /// <summary>取一段左对齐的块。宽度超过剩余量时自动截断（宁可窄，不越界）。</summary>
            public Rect Left(float width)
            {
                float w = Mathf.Min(width, RemainingLeft);
                if (w <= 0f) return default;
                Rect r = new(leftX, y, w, h);
                leftX += w + QingTheme.GapM;
                return r;
            }

            /// <summary>取一段右对齐的块。同样超出时截断，不会反向越过左游标。</summary>
            public Rect Right(float width)
            {
                float w = Mathf.Min(width, RemainingLeft);
                if (w <= 0f) return default;
                Rect r = new(rightX - w, y, w, h);
                rightX -= w + QingTheme.GapM;
                return r;
            }
        }
    }
}
