using System;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{

    /// <summary>刷新采样快照并绘制性能面板，保留原刷新间隔。</summary>
    public partial class Window_TraitMonitorConsole
    {
        #region 性能监控

        // 窗口只保留展示用的字符串快照；模块、计数器、缓存的数量由各提供者决定，避免两边各维护一份名单。
        private const int PerfSubSampler = 0;
        private const int PerfSubModules = 1;
        private const int PerfSubCounters = 2;
        private const int PerfSubCaches = 3;
        private const int PerfSubTabId = 0x7A53;
        private int perfSubTab;
        private float perfRefreshAt;
        private float perfCopiedUntil;
        private static string[] cachedPerfSubLabels;
        private string[,] perfRows;
        private string[] perfCounters;
        private string[] perfDetails = [];
        private string[,] perfCacheRows;
        private string[] perfCardLabels;
        private readonly string[] perfCards = new string[7];
        private string[,] perfTopRows;
        private int perfTopCount;
        private string perfTopTitle, perfCacheLineLabel, perfCallsLabel, perfCacheLine;

        private void RefreshPerformance()
        {
            // 第 0 行是表头；静态标题只在窗口初次进入性能页时解析。
            if (perfRows == null)
            {
                perfCardLabels = ["QING_Perf_Elapsed".Translate(), "QING_Perf_Total".Translate(),
                    "QING_Perf_Peak".Translate(), "QING_Perf_Allocated".Translate(),
                    "QING_Perf_Per1kTime".Translate(), "QING_Perf_Per1kAlloc".Translate(),
                    "QING_Perf_CacheHitRate".Translate()];
                perfTopTitle = "QING_Perf_TopModules".Translate();
                perfCacheLineLabel = "QING_Perf_CacheHits".Translate();
                perfCallsLabel = "QING_Perf_Calls".Translate();
                perfTopRows = new string[8, 4];
                perfRows = new string[PerfMonitor.Count + 1, 10];
                perfRows[0, 0] = "QING_Perf_Module".Translate();
                perfRows[0, 1] = "QING_Perf_Calls".Translate();
                perfRows[0, 2] = "QING_Perf_TotalMs".Translate();
                perfRows[0, 3] = "QING_Perf_SelfMs".Translate();
                perfRows[0, 4] = "QING_Perf_AvgMs".Translate();
                perfRows[0, 5] = "QING_Perf_P95Ms".Translate();
                perfRows[0, 6] = "QING_Perf_PeakMs".Translate();
                perfRows[0, 7] = "QING_Perf_PeakTick".Translate();
                perfRows[0, 8] = "QING_Perf_AllocKiB".Translate();
                perfRows[0, 9] = "QING_Perf_SelfAllocKiB".Translate();
                for (int i = 0; i < PerfMonitor.Count; i++)
                    perfRows[i + 1, 0] = PerfMonitor.ModuleLabel(i);
                perfCounters = new string[PerfMonitor.CounterCount];
            }

            // 游戏刻与 Stopwatch 计时单位不同。总计由采样器去重，不能把各模块的嵌套耗时直接相加。
            double ms = 1000d / System.Diagnostics.Stopwatch.Frequency;
            long elapsed = PerfMonitor.ElapsedTicks;
            double scale = elapsed > 0 ? 1000d / elapsed : 0d;
            perfCards[0] = elapsed.ToString();
            perfCards[1] = $"{PerfMonitor.TotalTicks * ms:F2} ms";
            perfCards[2] = $"{PerfMonitor.PeakTicks * ms:F3} ms @ {PerfMonitor.TotalPeakTick}";
            perfCards[3] = $"{PerfMonitor.TotalBytes / 1024d:F1} KiB";
            perfCards[4] = $"{PerfMonitor.TotalTicks * ms * scale:F3} ms";
            perfCards[5] = $"{PerfMonitor.TotalBytes * scale / 1024d:F1} KiB";
            long cacheAccesses = PerfMonitor.CacheHits + PerfMonitor.CacheMisses;
            perfCards[6] = cacheAccesses == 0 ? "—" : $"{PerfMonitor.CacheHits * 100d / cacheAccesses:F1}%";
            perfCacheLine = cacheAccesses == 0 ? "—" : $"{PerfMonitor.CacheHits} / {PerfMonitor.CacheMisses}";
            for (int i = 0; i < PerfMonitor.Count; i++)
            {
                long calls = PerfMonitor.Calls(i);
                perfRows[i + 1, 1] = calls.ToString();
                perfRows[i + 1, 2] = (PerfMonitor.Time(i) * ms).ToString("F4");
                perfRows[i + 1, 3] = (PerfMonitor.SelfTime(i) * ms).ToString("F4");
                perfRows[i + 1, 4] = calls == 0 ? "—" : (PerfMonitor.Time(i) * ms / calls).ToString("F4");
                perfRows[i + 1, 5] = calls == 0 ? "—" : (PerfMonitor.Percentile(i, 0.95) * ms).ToString("F4");
                perfRows[i + 1, 6] = (PerfMonitor.Peak(i) * ms).ToString("F3");
                perfRows[i + 1, 7] = calls == 0 ? "—" : PerfMonitor.PeakTick(i).ToString();
                perfRows[i + 1, 8] = (PerfMonitor.Bytes(i) / 1024d).ToString("F1");
                perfRows[i + 1, 9] = (PerfMonitor.SelfBytes(i) / 1024d).ToString("F1");
            }
            int start = PerfMonitor.CounterCount;
            int size = start + (PerfMonitor.CheckerCount == 0 ? 0 : 1 + PerfMonitor.CheckerCount);
            if (perfCounters.Length != size) perfCounters = new string[size];
            for (int i = 0; i < start; i++)
                perfCounters[i] = $"{PerfMonitor.CounterLabel(i)}:  {PerfMonitor.Value(i)}";
            if (PerfMonitor.CheckerCount > 0)
            {
                perfCounters[start] = "QING_Perf_CheckerLegend".Translate().ToString();
                for (int i = 0; i < PerfMonitor.CheckerCount; i++)
                    perfCounters[start + 1 + i] = PerfMonitor.CheckerLine(i, false);
            }

            PerfMonitor.PrepareDetails();
            if (perfDetails.Length != PerfMonitor.DetailCount) perfDetails = new string[PerfMonitor.DetailCount];
            for (int i = 0; i < perfDetails.Length; i++)
                perfDetails[i] = PerfMonitor.DetailLine(i).Replace("\t", "   /   ");

            PerfMonitor.RefreshCacheStats();
            var caches = CacheSystem.CacheRegistry.RegisteredCaches;
            if (perfCacheRows == null || perfCacheRows.GetLength(0) != caches.Count + 1)
            {
                perfCacheRows = new string[caches.Count + 1, 5];
                perfCacheRows[0, 0] = "QING_Perf_CacheName".Translate();
                perfCacheRows[0, 1] = "QING_Perf_CacheItems".Translate();
                perfCacheRows[0, 2] = "QING_Perf_CacheHits".Translate();
                perfCacheRows[0, 3] = "QING_Perf_CacheMisses".Translate();
                perfCacheRows[0, 4] = "QING_Perf_CacheHitRate".Translate();
            }
            for (int i = 0; i < caches.Count; i++)
            {
                var cache = caches[i];
                perfCacheRows[i + 1, 0] = cache.CacheName;
                perfCacheRows[i + 1, 1] = cache.ItemCount < 0 ? "—" : cache.ItemCount.ToString();
                if (!cache.TracksStatistics)
                {
                    perfCacheRows[i + 1, 2] = perfCacheRows[i + 1, 3] = perfCacheRows[i + 1, 4] = "—";
                }
                else
                {
                    perfCacheRows[i + 1, 2] = cache.HitCount.ToString();
                    perfCacheRows[i + 1, 3] = cache.MissCount.ToString();
                    perfCacheRows[i + 1, 4] = (cache.HitRate * 100d).ToString("F1") + "%";
                }
            }

            // 慢模块榜按 P95 排序，只在快照刷新时计算；绘制阶段只读字符串，不逐帧排序或翻译。
            Span<long> p95 = stackalloc long[PerfMonitor.Count];
            for (int i = 0; i < PerfMonitor.Count; i++)
                p95[i] = (long)PerfMonitor.Percentile(i, 0.95);
            Span<int> top = stackalloc int[8];
            int topCount = 0;
            for (int i = 0; i < PerfMonitor.Count; i++)
            {
                long value = p95[i];
                if (value <= 0) continue;
                int pos = topCount;
                if (pos < top.Length) topCount++;
                else if (value <= p95[top[top.Length - 1]]) continue;
                else pos = top.Length - 1;
                while (pos > 0 && p95[top[pos - 1]] < value)
                {
                    top[pos] = top[pos - 1];
                    pos--;
                }
                top[pos] = i;
            }
            perfTopCount = topCount;
            for (int i = 0; i < topCount; i++)
            {
                int m = top[i];
                perfTopRows[i, 0] = PerfMonitor.ModuleLabel(m);
                perfTopRows[i, 1] = $"{p95[m] * ms:F3} ms";
                perfTopRows[i, 2] = $"{perfCallsLabel} {PerfMonitor.Calls(m)}";
                perfTopRows[i, 3] = $"{PerfMonitor.Bytes(m) / 1024d:F1} KiB";
            }
        }

        private static void DrawPerfCard(float left, float top, float width, string label, string value)
        {
            Widgets.DrawBoxSolidWithOutline(new Rect(left, top, width, 50f), QingTheme.CardBg, QingTheme.BorderDim, 1);
            QingUI.Label(new Rect(left, top + 2f, width, 20f), label, QingTheme.TextDim, GameFont.Tiny, TextAnchor.MiddleCenter);
            QingUI.Label(new Rect(left, top + 21f, width, 26f), value, QingTheme.AccentCyan, GameFont.Small, TextAnchor.MiddleCenter);
        }

        private void DrawPerformance(Rect rect)
        {
            if (rect.height < 40f || rect.width < 100f) return;
            float now = Time.realtimeSinceStartup;
            bool running = PerfMonitor.Enabled;
            float buttonWidth = Math.Min(132f, (rect.width - 12f) / 3f);
            float x = rect.xMax - 3f * buttonWidth - 12f;
            if (x - rect.x > 94f)
                QingUI.Label(new Rect(rect.x, rect.y, x - rect.x - 4f, 32f),
                    (running ? "QING_Perf_Running" : "QING_Perf_Stopped").Translate(),
                    running ? QingTheme.AccentCyan : QingTheme.TextMuted, GameFont.Small, TextAnchor.MiddleLeft);

            // 停止后保留最后一次统计；点击复制时再生成报告，不在绘制路径逐帧拼接。
            if (QingUIControls.Button(new Rect(x, rect.y, buttonWidth, 32f),
                    (running ? "QING_Perf_Stop" : "QING_Perf_Start").Translate(), primary: true))
            {
                PerfMonitor.Enabled = !running;
                perfRefreshAt = perfCopiedUntil = 0f;
            }
            if (QingUIControls.Button(new Rect(x + buttonWidth + 6f, rect.y, buttonWidth, 32f),
                    "QING_Perf_Reset".Translate()))
            {
                PerfMonitor.Reset();
                perfRefreshAt = perfCopiedUntil = 0f;
            }
            if (QingUIControls.Button(new Rect(rect.xMax - buttonWidth, rect.y, buttonWidth, 32f),
                    (now < perfCopiedUntil ? "QING_Perf_Copied" : "QING_Perf_Copy").Translate()))
            {
                GUIUtility.systemCopyBuffer = PerfMonitor.Report();
                perfCopiedUntil = now + 1.5f;
            }
            cachedPerfSubLabels ??=
            [
                "QING_Perf_Sub_Sampler".Translate(),
                "QING_Perf_Sub_Modules".Translate(),
                "QING_Perf_Sub_Counters".Translate(),
                "QING_Perf_Sub_Caches".Translate()
            ];
            int clickedSub = QingUITabs.Draw(new Rect(rect.x, rect.y + 38f, rect.width, 30f),
                cachedPerfSubLabels, perfSubTab, PerfSubTabId);
            if (clickedSub >= 0 && clickedSub != perfSubTab)
            {
                perfSubTab = clickedSub;
                scrollPosition = Vector2.zero;
                QingUIScroll.Reset(ScrollIdMonitor);
            }

            // 采样开关为全局状态；另一窗口重新开启时，本窗口不能停留在已冻结的快照。
            if (perfRows == null || now >= perfRefreshAt || (running && float.IsPositiveInfinity(perfRefreshAt)))
            {
                RefreshPerformance();
                perfRefreshAt = PerfMonitor.Enabled ? now + 0.5f : float.PositiveInfinity;
            }

            // 固定控制条与子标签；下方按子页滚动。窄窗保留最小表宽，避免数字列互相覆盖。
            Rect viewport = new(rect.x, rect.y + 72f, rect.width, rect.height - 72f);
            if (viewport.height < 20f) return;
            const float rowH = 24f;
            int rows = perfRows.GetLength(0);
            int counterRows = (perfCounters.Length + 1) / 2;
            int cacheRows = perfCacheRows.GetLength(0);
            float height;
            float minWidth;
            switch (perfSubTab)
            {
                case PerfSubModules:
                    height = 56f + rows * rowH + 48f;
                    minWidth = 1040f;
                    break;
                case PerfSubCounters:
                    height = 46f + (counterRows + perfDetails.Length) * rowH + 48f;
                    minWidth = 420f;
                    break;
                case PerfSubCaches:
                    height = 46f + cacheRows * rowH + 48f;
                    minWidth = 620f;
                    break;
                default:
                    height = 382f;
                    minWidth = 540f;
                    break;
            }
            Rect view = new(0f, 0f, Mathf.Max(minWidth, rect.width - 20f), Mathf.Max(height, viewport.height));
            QingUIScroll.Begin(viewport, ref scrollPosition, view, ScrollIdMonitor);
            try
            {
                if (perfSubTab == PerfSubSampler)
                {
                    // 第一排为累计量与单次峰值，第二排为采样窗口标准化指标。
                    float cardW = (view.width - 18f) / 4f;
                    for (int i = 0; i < 4; i++)
                    {
                        float left = i * (cardW + 6f);
                        DrawPerfCard(left, 0f, cardW, perfCardLabels[i], perfCards[i]);
                    }
                    float normW = (view.width - 12f) / 3f;
                    for (int i = 0; i < 3; i++)
                    {
                        float left = i * (normW + 6f);
                        DrawPerfCard(left, 58f, normW, perfCardLabels[i + 4], perfCards[i + 4]);
                    }
                    QingUI.Label(new Rect(4f, 110f, view.width - 8f, rowH),
                        $"{perfCacheLineLabel}: {perfCacheLine}", QingTheme.TextMain, GameFont.Tiny, TextAnchor.MiddleLeft);

                    // 慢模块榜已在刷新快照时排好序并格式化，这里不再逐帧排序或翻译。
                    QingUI.Label(new Rect(4f, 136f, view.width - 8f, 28f), perfTopTitle,
                        QingTheme.AccentAmber, GameFont.Small, TextAnchor.MiddleLeft);
                    for (int i = 0; i < perfTopCount; i++)
                    {
                        float y = 166f + i * rowH;
                        if (i % 2 == 0) Widgets.DrawBoxSolid(new Rect(0f, y, view.width, rowH), QingTheme.PanelBgAlt);
                        QingUI.Label(new Rect(5f, y, view.width * 0.34f, rowH), perfTopRows[i, 0],
                            QingTheme.TextMain, GameFont.Tiny, TextAnchor.MiddleLeft);
                        QingUI.Label(new Rect(view.width * 0.34f, y, view.width * 0.22f, rowH), perfTopRows[i, 1],
                            QingTheme.AccentCyan, GameFont.Tiny, TextAnchor.MiddleRight);
                        QingUI.Label(new Rect(view.width * 0.56f, y, view.width * 0.22f, rowH), perfTopRows[i, 2],
                            QingTheme.TextDim, GameFont.Tiny, TextAnchor.MiddleRight);
                        QingUI.Label(new Rect(view.width * 0.78f, y, view.width * 0.22f - 8f, rowH), perfTopRows[i, 3],
                            QingTheme.TextDim, GameFont.Tiny, TextAnchor.MiddleRight);
                    }
                }
                else if (perfSubTab == PerfSubModules)
                {
                    float numberW = view.width * 0.085f;
                    float peakTickW = view.width * 0.085f;
                    float nameW = view.width - 8f * numberW - peakTickW - 8f;
                    for (int row = 0; row < rows; row++)
                    {
                        float y = 46f + row * rowH;
                        if (y + rowH < scrollPosition.y || y > scrollPosition.y + viewport.height) continue;
                        if (row % 2 == 0) Widgets.DrawBoxSolid(new Rect(0f, y, view.width, rowH), QingTheme.PanelBgAlt);
                        float left = 0f;
                        for (int col = 0; col < 10; col++)
                        {
                            float w = col == 0 ? nameW : col == 7 ? peakTickW : numberW;
                            QingUI.Label(new Rect(left + 4f, y, w - 8f, rowH), perfRows[row, col],
                                row == 0 ? QingTheme.AccentCyan : QingTheme.TextMain, GameFont.Tiny,
                                col == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
                            left += w;
                        }
                    }
                }
                else if (perfSubTab == PerfSubCounters)
                {
                    QingUI.Label(new Rect(4f, 4f, view.width - 8f, 28f), "QING_Perf_Counters".Translate(),
                        QingTheme.AccentAmber, GameFont.Small, TextAnchor.MiddleLeft);
                    for (int i = 0; i < perfCounters.Length; i++)
                    {
                        float y = 42f + (i / 2) * rowH;
                        if (y + rowH < scrollPosition.y || y > scrollPosition.y + viewport.height) continue;
                        // 两列共用一行底色，只在左栏绘制前铺一次；右栏重绘会盖暗左栏文字。
                        if (i % 2 == 0 && (i / 2) % 2 == 0)
                            Widgets.DrawBoxSolid(new Rect(0f, y, view.width, rowH), QingTheme.PanelBgAlt);
                        QingUI.Label(new Rect(4f + (i % 2) * view.width / 2f, y,
                            view.width / 2f - 8f, rowH), perfCounters[i], QingTheme.TextMain, GameFont.Tiny, TextAnchor.MiddleLeft);
                    }
                    for (int i = 0; i < perfDetails.Length; i++)
                    {
                        float y = 52f + (counterRows + i) * rowH;
                        if (y + rowH < scrollPosition.y || y > scrollPosition.y + viewport.height) continue;
                        QingUI.Label(new Rect(4f, y, view.width - 8f, rowH), perfDetails[i],
                            QingTheme.TextMain, GameFont.Tiny, TextAnchor.MiddleLeft);
                    }
                }
                else
                {
                    float numberW = view.width * 0.16f;
                    float nameW = view.width - 3f * numberW;
                    for (int row = 0; row < cacheRows; row++)
                    {
                        float y = 46f + row * rowH;
                        if (y + rowH < scrollPosition.y || y > scrollPosition.y + viewport.height) continue;
                        if (row % 2 == 0) Widgets.DrawBoxSolid(new Rect(0f, y, view.width, rowH), QingTheme.PanelBgAlt);
                        float left = 0f;
                        for (int col = 0; col < 5; col++)
                        {
                            float w = col == 0 ? nameW : numberW;
                            QingUI.Label(new Rect(left + 4f, y, w - 8f, rowH), perfCacheRows[row, col],
                                row == 0 ? QingTheme.AccentCyan : QingTheme.TextMain, GameFont.Tiny,
                                col == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
                            left += w;
                        }
                    }
                }
                if (perfSubTab != PerfSubSampler)
                    QingUI.Label(new Rect(4f, height - 46f, view.width - 8f, 44f), "QING_Perf_Note".Translate(),
                        QingTheme.TextDim, GameFont.Tiny, TextAnchor.MiddleLeft);
            }
            finally
            {
                QingUIScroll.End();
            }
        }

        #endregion
    }
}
