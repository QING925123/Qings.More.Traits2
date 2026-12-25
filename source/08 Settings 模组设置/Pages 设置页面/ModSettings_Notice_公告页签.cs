using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 公告设置页面模块（主标签栏第 5 页）。
    ///
    /// ── 为什么单开一页而不是塞进「其他」页 ──
    /// 公告是玩家会**反复回访**的东西（每次更新后回来翻改了什么），
    /// 而「其他」页是一串一次性配置开关。塞在一起的结果是：玩家想找公告，
    /// 得在一屏设置项里翻；而且未读计数没有任何地方可以长期展示。
    /// 独立一页之后，「未读几条」这一信息有了固定的落点。
    ///
    /// ── 布局照抄「其他」页的单列表单范式 ──
    /// 用 <see cref="NextBlock"/> 而非 <c>listing.GetRect</c>：1.7 的 Listing.GetRect
    /// 会在块高超过剩余空间时换列，单列表单会整块跑到视口外（表现为「面板彻底消失」）。
    /// 详见 ModSettings_Other_其他设置.cs 里 NextBlock 的注释。
    /// </summary>
    public partial class Qing_Mod
    {
        /// <summary>
        /// 公告页的内容总高度（上一帧由 Listing 实测得到）。
        /// 与 otherContentHeight 同理：写死一个魔法数字会让滚动条滑块长度与实际内容脱钩。
        /// </summary>
        private float noticeContentHeight = 600f;

        /// <summary>
        /// 公告页「最近公告」预览区显示的最大条数。
        /// 只做预览不做全量列表 —— 全量列表在公告板窗口里，这里再铺一遍等于重复实现。
        /// 取 5 是因为再多了会把下面的开关挤出首屏，而预览的作用只是「让人想点进去」。
        /// </summary>
        private const int NoticePreviewCount = 5;

        /// <summary>
        /// 预览行行高。比主标签栏的 RowH 矮，因为这里只放标题 + 日期两行小字。
        /// </summary>
        private const float NoticePreviewRowH = 30f;

        /// <summary>
        /// 绘制公告设置页面。
        /// </summary>
        /// <param name="inRect">绘制区域</param>
        private void DoNoticeSettings(Rect inRect)
        {
            // 每次进页都刷新一次：玩家可能在别处（主菜单）点过「全部已读」，
            // 回到这里若还显示旧计数会显得计数坏了。
            // EnsureLoaded 内部有「同语言只装一次」的短路，重复调用只花一次字符串比较。
            NoticeRepository.EnsureLoaded();

            float contentWidth = inRect.width - QingTheme.ScrollbarW;
            Rect viewRect = new(0f, 0f, contentWidth, Mathf.Max(noticeContentHeight, inRect.height));

            QingUIScroll.Begin(inRect, ref scrollPositionNotice, viewRect, QingUIScroll.IdNotice);

            Listing_Standard listing = new();
            listing.Begin(viewRect);

            DrawNoticeSummarySection(listing);
            listing.Gap(QingTheme.SectionGap);

            DrawNoticeOptionsSection(listing);
            listing.Gap(QingTheme.SectionGap);

            DrawNoticePreviewSection(listing);

            listing.End();
            QingUIScroll.End();

            // 上一帧实测 → 本帧使用（与 DoOtherSettings 同一套写法）
            noticeContentHeight = Mathf.Max(listing.CurHeight + QingTheme.GapM, inRect.height);
        }

        /// <summary>
        /// 概况区：未读计数 + 三个动作按钮。
        /// </summary>
        private void DrawNoticeSummarySection(Listing_Standard listing)
        {
            DrawSectionHeader(listing, "QING_Notice_Settings_Title".Translate());

            int unread = NoticeRepository.UnreadCount;
            int total = NoticeRepository.Count;

            // 一块面板装两行：第一行统计文字，第二行三个按钮。
            // 高度 = 内边距 10×2 + 统计行 22 + 间距 8 + 按钮行 34 = 84
            Rect area = NextBlock(listing, 84f);
            QingUI.Panel(area);
            Rect inner = area.ContractedBy(15f, 10f);

            // ── 第一行：统计文字
            Rect statRect = new(inner.x, inner.y, inner.width, QingTheme.LabelH);
            string statText = unread > 0
                ? "QING_Notice_UnreadCount".Translate(unread)
                : "QING_Notice_AllRead".Translate();
            Color statColor = unread > 0 ? QingTheme.AccentCyan : QingTheme.TextDim;

            // 总数右对齐，未读计数左对齐：两段文字分开画，避免拼成一串读不出重点
            float totalW = Text.CalcSize("QING_Notice_TotalCount".Translate(total)).x;
            QingUI.Label(new Rect(statRect.x, statRect.y, statRect.width - totalW - QingTheme.GapM, statRect.height),
                statText, statColor);
            QingUI.Label(new Rect(statRect.xMax - totalW, statRect.y, totalW, statRect.height),
                "QING_Notice_TotalCount".Translate(total), QingTheme.TextMuted);

            // ── 第二行：三个按钮等分
            float btnY = statRect.yMax + QingTheme.GapM;
            float btnH = QingTheme.RowH;
            float gap = QingTheme.GapM;
            float btnW = (inner.width - gap * 2f) / 3f;

            // 「打开公告板」是主操作，用 primary 样式突出
            if (QingUIControls.Button(new Rect(inner.x, btnY, btnW, btnH),
                    "QING_Notice_OpenBoard".Translate(), primary: true,
                    tipKey: "QING_Notice_OpenBoardTip"))
            {
                Window_NoticeBoard.Open();
            }

            // 全部已读：没有未读时禁用（点了也不会有任何变化，留着只会让人以为按钮坏了）
            bool canMarkAll = unread > 0;
            if (canMarkAll)
            {
                if (QingUIControls.Button(new Rect(inner.x + btnW + gap, btnY, btnW, btnH),
                        "QING_Notice_MarkAllRead".Translate(), tipKey: "QING_Notice_MarkAllReadTip"))
                {
                    NoticeRepository.MarkAllRead();
                    NoticeRepository.Flush();
                }
            }
            else
            {
                // 禁用态：画一个灰底面板代替按钮，保持布局不塌
                Rect disabled = new(inner.x + btnW + gap, btnY, btnW, btnH);
                Widgets.DrawBoxSolid(disabled, QingTheme.PanelBgAlt);
                QingUI.Label(disabled, "QING_Notice_MarkAllRead".Translate(), QingTheme.TextMuted,
                    anchor: TextAnchor.MiddleCenter);
            }

            // 重置已读：危险动作，用 Danger 色提示「这会把所有公告变回未读」
            if (QingUIControls.Button(new Rect(inner.x + (btnW + gap) * 2f, btnY, btnW, btnH),
                    "QING_Notice_ResetRead".Translate(), tipKey: "QING_Notice_ResetReadTip"))
            {
                NoticeRepository.ResetReadState();
                NoticeRepository.Flush();
            }
        }

        /// <summary>
        /// 开关区：自动弹出。
        /// </summary>
        private void DrawNoticeOptionsSection(Listing_Standard listing)
        {
            DrawSectionHeader(listing, "QING_Notice_Settings_OptionsTitle".Translate());

            Rect area = NextBlock(listing, 58f);
            QingUI.Panel(area);
            Rect inner = area.ContractedBy(15f, 10f);

            bool autoPopup = Settings.NoticeAutoPopupOnStart;
            QingUIControls.Toggle(new Rect(inner.x, inner.y, inner.width, QingTheme.RowH),
                "QING_Notice_AutoPopup".Translate(), ref Settings.NoticeAutoPopupOnStart,
                "QING_Notice_AutoPopupTip");

            if (autoPopup != Settings.NoticeAutoPopupOnStart)
            {
                WriteSettings();
            }
        }

        /// <summary>
        /// 预览区：最近若干条公告的标题，点一下直接开公告板。
        /// </summary>
        private void DrawNoticePreviewSection(Listing_Standard listing)
        {
            DrawSectionHeader(listing, "QING_Notice_Settings_PreviewTitle".Translate());

            IReadOnlyList<NoticeEntry> entries = NoticeRepository.Entries;
            if (entries.Count == 0)
            {
                Rect emptyArea = NextBlock(listing, 60f);
                QingUI.Panel(emptyArea);
                QingUI.Note(emptyArea.ContractedBy(15f, 10f), "QING_Notice_Empty".Translate());
                return;
            }

            int count = Mathf.Min(NoticePreviewCount, entries.Count);

            // 每行一个面板，行间留 GapXS；总高 = count × 行高 + (count-1) × 间距
            float totalH = count * NoticePreviewRowH + (count - 1) * QingTheme.GapXS;
            Rect area = NextBlock(listing, totalH);
            QingUI.Panel(area);
            Rect inner = area.ContractedBy(QingTheme.PanelPadX, QingTheme.PanelPadY);

            for (int i = 0; i < count; i++)
            {
                NoticeEntry entry = entries[i];
                Rect row = new(inner.x, inner.y + i * (NoticePreviewRowH + QingTheme.GapXS),
                    inner.width, NoticePreviewRowH);

                DrawNoticePreviewRow(row, entry);
            }
        }

        /// <summary>
        /// 单条预览行：左侧类型色条 + 标题 + 右侧日期 + 未读点。
        /// </summary>
        private void DrawNoticePreviewRow(Rect row, NoticeEntry entry)
        {
            bool hover = Mouse.IsOver(row);
            if (hover)
            {
                Widgets.DrawBoxSolid(row, QingTheme.RowHoverBg);
            }

            // 类型色条：与公告板窗口里的行保持一致，让两处的视觉语言是同一个人设计的
            Widgets.DrawBoxSolid(new Rect(row.x, row.y, QingTheme.AccentBarW, row.height), entry.KindColor);

            float textX = row.x + QingTheme.AccentBarW + QingTheme.GapM;
            float dateW = 90f;
            float titleW = row.xMax - textX - dateW - QingTheme.GapM;

            QingUI.Label(new Rect(textX, row.y, titleW, row.height),
                entry.Title, entry.IsUnread ? QingTheme.TextMain : QingTheme.TextDim,
                anchor: TextAnchor.MiddleLeft);

            if (!string.IsNullOrEmpty(entry.DateText))
            {
                QingUI.Label(new Rect(row.xMax - dateW - QingTheme.GapS, row.y, dateW, row.height),
                    entry.DateText, QingTheme.TextMuted, anchor: TextAnchor.MiddleRight);
            }

            // 未读点画在最右，与日期同高但不重叠
            if (entry.IsUnread)
            {
                Widgets.DrawBoxSolid(new Rect(row.xMax - QingTheme.GapS - 6f, row.y + (row.height - 6f) / 2f, 6f, 6f),
                    QingTheme.AccentCyan);
            }

            if (Widgets.ButtonInvisible(row))
            {
                Window_NoticeBoard.Open();
            }

            if (hover)
            {
                TooltipHandler.TipRegion(row, "QING_Notice_OpenBoardTip".Translate());
            }
        }
    }
}
