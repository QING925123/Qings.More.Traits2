using System;
using QING_Traits.CacheSystem;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 模组设置 - 缓存统计面板
    ///
    /// 为什么需要它：缓存体系此前只有 CacheRegistry.LogCacheStatistics() 把统计写进日志，
    /// 调试者必须打开 Debug 日志再翻 Player.log 才能看到命中率。
    /// 本面板把 CacheRegistry 的实时数据直接画进设置界面（「其他」页底部），
    /// 并提供「清空全部缓存」「重置统计」两个手动入口。
    ///
    /// 设计约束：
    /// - 沿用 DoOtherSettings 的 Listing_Standard 流式布局，不单独开标签页（避免多一层跳转）；
    /// - 只读遍历 CacheRegistry.RegisteredCaches，不持有任何自己的缓存数据副本；
    /// - 逐行兜底：单个缓存的统计实现抛异常时只让该行显示 N/A，绝不让整个设置窗口崩掉。
    /// </summary>
    public partial class Qing_Mod
    {
        /// <summary>缓存主行（名称 + 作用域）的行高</summary>
        private const float CacheRowHeight = 24f;

        /// <summary>缓存统计副行的行高（略矮，视觉上从属于主行）</summary>
        private const float CacheSubRowHeight = 20f;

        /// <summary>
        /// 绘制缓存统计区块（由 DoOtherSettings 调用）
        /// </summary>
        /// <param name="listing">外层设置页的 Listing_Standard</param>
        private void DrawCacheStatisticsSection(Listing_Standard listing)
        {
            // 注册中心可能尚未初始化（例如在主菜单直接打开设置窗口），先确保初始化；
            // 初始化内部是双检锁 + 失败降级，重复调用无副作用。
            CacheRegistry.EnsureInitialized();

            DrawSectionHeader(listing, "QING_Settings_Cache_Title".Translate());

            var caches = CacheRegistry.RegisteredCaches;
            int cacheCount = caches?.Count ?? 0;

            // 先算高度再取 Rect：Listing_Standard 是流式布局，区域高度必须事先确定
            // 高度 = 内边距 + 底部说明(40f) + 各缓存的两行 + 汇总行 + 按钮行
            float areaHeight;
            if (cacheCount == 0)
            {
                areaHeight = 40f + 30f + 40f;
            }
            else
            {
                areaHeight = 40f
                             + cacheCount * (CacheRowHeight + CacheSubRowHeight)
                             + CacheRowHeight * 2f   // 汇总行 + 按钮行
                             + 40f;
            }

            // 必须用 NextBlock 而不是 listing.GetRect：本块高度随缓存数量线性增长
            // （29 个缓存时 1404 像素），GetRect 内部的 NewColumnIfNeeded 会判定
            // 「当前列剩余空间不足」并换列，把整块画到右边界之外，表现为面板完全消失。
            // NextBlock 只读 CurHeight 定位 + Gap 推进，不会换列。
            Rect area = NextBlock(listing, areaHeight);
            QingUI.Panel(area);

            Rect inner = area.ContractedBy(15f, 10f);
            Listing_Standard innerListing = new();
            innerListing.Begin(inner);

            if (cacheCount == 0)
            {
                // 注册中心初始化失败时会走到这里，明确提示而不是留一片空白
                GUI.color = new Color(1f, 0.6f, 0.4f);
                innerListing.Label("QING_Settings_Cache_Empty".Translate());
                GUI.color = Color.white;
            }
            else
            {
                long totalHits = 0;
                long totalMisses = 0;

                // 索引遍历：即使遍历期间缓存集合被修改也不会抛 InvalidOperationException
                for (int i = 0; i < cacheCount; i++)
                {
                    ICacheManager cache = caches[i];
                    if (cache == null) continue;

                    long hits = cache.HitCount;
                    long misses = cache.MissCount;
                    totalHits += hits;
                    totalMisses += misses;

                    // 逐项兜底：某个缓存的 ItemCount / HitRate 抛异常时，只让这一行显示占位符
                    // 三种显示口径（用于彻底消除含糊的 "N/A"）：
                    //   1. 状态存储型（TracksStatistics == false）→「状态存储」
                    //   2. 有打点但尚未访问                        →「尚未访问」
                    //   3. 有打点且有访问                          → 正常命中率
                    string countStr = "—";
                    bool tracksStats = false;
                    bool hasStats = false;
                    string rateStr = "—";
                    try
                    {
                        int itemCount = cache.ItemCount;
                        countStr = itemCount >= 0 ? itemCount.ToString() : "—";

                        tracksStats = cache.TracksStatistics;
                        hasStats = tracksStats && (hits + misses) > 0;
                        if (hasStats)
                        {
                            rateStr = cache.HitRate.ToString("P1");
                        }
                    }
                    catch (Exception ex)
                    {
                        LogUtil.Warning($"[QING_Traits] 缓存 {cache.CacheName} 统计读取失败: {ex.Message}");
                    }

                    // 主行：缓存名称 + 作用域
                    // 名称不翻译：CacheName 同时是 ClearByName 的查找键，翻译会破坏「界面所见即可用作键」的一致性
                    Rect nameRow = innerListing.GetRect(CacheRowHeight);
                    Widgets.DrawHighlightIfMouseover(nameRow);
                    Widgets.Label(nameRow, $"{cache.CacheName}  [{TranslateCacheScope(cache.Scope)}]");

                    // 副行：条目数与命中统计（缩进 + 小字号，表示从属于上一行）
                    Rect statRow = innerListing.GetRect(CacheSubRowHeight);
                    GUI.color = new Color(0.75f, 0.75f, 0.75f);
                    Text.Font = GameFont.Tiny;
                    string statLine;
                    if (!tracksStats)
                    {
                        // 状态存储型：展示条目数即可，不摆命中率，
                        // 否则玩家会把「命中率 0%」误读成「缓存有问题」
                        statLine = "    " + "QING_Settings_Cache_StateStore".Translate(countStr);
                    }
                    else if (!hasStats)
                    {
                        statLine = "    " + "QING_Settings_Cache_NoAccess".Translate(countStr);
                    }
                    else
                    {
                        statLine = "    " + "QING_Settings_Cache_RowStats".Translate(countStr, hits, misses, rateStr);
                    }
                    Widgets.Label(statRow, statLine);
                    Text.Font = GameFont.Small;
                    GUI.color = Color.white;
                }

                // 汇总行：无访问时用破折号占位（此前显示 "N/A"，与「读取失败」无法区分）
                long total = totalHits + totalMisses;
                string totalRateStr = total > 0 ? ((double)totalHits / total).ToString("P1") : "—";
                Rect totalRow = innerListing.GetRect(CacheRowHeight);
                Widgets.Label(totalRow, "QING_Settings_Cache_Total".Translate(totalHits, totalMisses, totalRateStr));

                // 操作按钮行：两个按钮等宽并排
                Rect buttonRow = innerListing.GetRect(CacheRowHeight);
                float halfWidth = (buttonRow.width - 10f) / 2f;

                Rect clearRect = new(buttonRow.x, buttonRow.y, halfWidth, buttonRow.height);
                if (QingUIControls.Button(clearRect, "QING_Settings_Cache_ClearAll".Translate()))
                {
                    // 与读档 / 开新档走同一条路径：清内容 + 重置统计
                    CacheRegistry.ClearAllCaches(true);
                }
                TooltipHandler.TipRegion(clearRect, "QING_Settings_Cache_ClearAll_Tooltip".Translate());

                Rect resetRect = new(clearRect.xMax + 10f, buttonRow.y, halfWidth, buttonRow.height);
                if (QingUIControls.Button(resetRect, "QING_Settings_Cache_ResetStats".Translate()))
                {
                    CacheRegistry.ResetAllStatistics();
                }
                TooltipHandler.TipRegion(resetRect, "QING_Settings_Cache_ResetStats_Tooltip".Translate());
            }

            // 说明文字已按用户裁定撤除：内容搬进两个按钮的 tooltip（原来一个讲按钮干什么、
            // 一个讲缓存是什么，现在合成各自按钮上的悬停说明）。

            innerListing.End();
        }

        /// <summary>
        /// 把缓存作用域转成显示名
        /// 直接显示枚举名（DefDerived 等）对玩家不友好，因此走翻译 key。
        /// </summary>
        private static string TranslateCacheScope(CacheScope scope)
        {
            switch (scope)
            {
                case CacheScope.DefDerived: return "QING_CacheScope_DefDerived".Translate();
                case CacheScope.Settings: return "QING_CacheScope_Settings".Translate();
                case CacheScope.GameState: return "QING_CacheScope_GameState".Translate();
                case CacheScope.Transient: return "QING_CacheScope_Transient".Translate();
                default: return scope.ToString();
            }
        }
    }
}
