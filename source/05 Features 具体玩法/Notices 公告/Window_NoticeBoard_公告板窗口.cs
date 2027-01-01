using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 【公告板窗口】—— 双栏：左列表 / 右详情
    ///
    /// 与 WPP（Wowgag 的公告弹窗）的差异，是我们主动做的取舍：
    ///
    ///   1. **双栏而不是单栏翻页**。WPP 是一条一条翻，看完要按返回。
    ///      公告条目通常 3~10 条，玩家真正想干的是「快速扫一眼哪几条没看过」，
    ///      列表常驻才做得到；翻页式在 5 条以上就开始烦。
    ///
    ///   2. **未读点 + 类型色条**。类型（更新/热修/引导/消息）不只是装饰：
    ///      热修用 Danger 红、引导用 Success 绿，玩家扫一眼就知道哪条必须读。
    ///
    ///   3. **正文用项目自己的 MarkdownRenderer + Tech 色板**。
    ///      外观与说明书窗口（Window_GlossaryBook）、作者说明页完全一致，
    ///      而不是另起一套渲染 —— 玩家的视觉记忆只有一份。
    ///
    ///   4. **「全部已读」与「重新提醒」都给了**。后者是给玩家的后悔药：
    ///      误点全部已读之后还能把提醒恢复，不必去删配置文件。
    ///
    /// 滚动分两套：
    ///   · 左侧列表走 <see cref="QingUIScroll"/>（项目自绘平滑滚动）。
    ///   · 右侧正文交给 <see cref="MarkdownRenderer.Render"/> ——
    ///     它内部自己开了 Widgets.BeginScrollView，**不能**再套一层 QingUIScroll，
    ///     否则会出现双滚动条互相打架。
    /// </summary>
    internal class Window_NoticeBoard : Window_QingBase
    {
        // ═══════════════════════════════════════════════════════════
        // 尺寸常量
        // ═══════════════════════════════════════════════════════════

        /// <summary>左右并排时，列表和正文各自需要的空间。</summary>
        private const float ListWidth = 300f;
        private const float MinDetailWidth = 380f;

        /// <summary>列表行高。66 = 标题 20 + 元信息 18 + 上下留白</summary>
        private const float RowHeight = 66f;

        /// <summary>顶部标题带高度</summary>
        private const float HeaderHeight = 34f;

        /// <summary>详情区标题行高度</summary>
        private const float DetailTitleH = 30f;

        /// <summary>详情区元信息行高度</summary>
        private const float DetailMetaH = 20f;

        /// <summary>
        /// 列表滚动视图标识。
        /// QingUIScroll 的 id 常量登记到 1007（IdGameEvents），这里接着用 1008。
        /// 全工程唯一，别在别处重复使用同一个数字。
        /// </summary>
        private const int ListScrollId = 1008;

        // ═══════════════════════════════════════════════════════════
        // 状态
        // ═══════════════════════════════════════════════════════════

        /// <summary>左栏滚动位置</summary>
        private Vector2 listScroll;

        /// <summary>右栏正文滚动位置（交给 MarkdownRenderer 自己维护）</summary>
        private Vector2 bodyScroll;

        /// <summary>当前选中条目的 Id。空表示还没选</summary>
        private string selectedId;

        /// <summary>
        /// 本次打开是否为「进存档自动弹出」。为 true 时，关闭窗口会把当前所有公告
        /// 标记为已读并落盘 —— 玩家已经看过了这次提醒，下次进盘不该再弹。
        /// </summary>
        private bool markAllReadOnClose;

        /// <summary>上次装载时的语言短码，用于语言切换后重建选中项</summary>
        private string loadedLang;

        // ═══════════════════════════════════════════════════════════
        // 窗口配置
        // ═══════════════════════════════════════════════════════════

        public Window_NoticeBoard()
        {
            // 公告窗口是「打断式」界面：打开时应当吃掉鼠标点击，
            // 否则玩家点窗口外面的按钮会直接把殖民地操作掉。
            absorbInputAroundWindow = true;

            // 公告读起来比设置页长，给大一点的默认尺寸；
            // 基类已开 resizeable，玩家可以自己拖。
        }

        // 窗口居中打开，顶部预留教学助手所在的 72 个界面单位。
        public override Vector2 InitialSize => new(
            Math.Min(1040f, UI.screenWidth - 16f),
            Math.Min(700f, UI.screenHeight - 144f));

        public override string WindowTitle => "QING_Notice_WindowTitle".Translate();

        /// <summary>
        /// 窗口关闭时把已读状态落盘。
        /// 不放在 MarkRead 里立刻写，是因为玩家可能连点十条 —— 十次磁盘 IO 毫无意义。
        /// </summary>
        public override void PostClose()
        {
            // 自动弹出的公告在关闭时整批标读：即使玩家只扫了一眼没逐条点，
            // 也不该在下次进存档时反复弹同一个窗口。
            if (markAllReadOnClose)
            {
                markAllReadOnClose = false;
                NoticeRepository.MarkAllRead();
            }
            base.PostClose();
            NoticeRepository.Flush();
        }

        // ═══════════════════════════════════════════════════════════
        // 主绘制
        // ═══════════════════════════════════════════════════════════

        public override void DoWindowContents(Rect inRect)
        {
            NoticeRepository.EnsureLoaded();
            EnsureSelection();

            float bodyY = DrawHeader(new Rect(inRect.x, inRect.y, inRect.width, HeaderHeight)) + QingTheme.GapM;
            // 原版关闭按钮绘制在内容区内，左右两栏都要避开它。
            float footer = doCloseButton ? CloseButSize.y + QingTheme.GapM : 0f;
            float bodyH = inRect.yMax - footer - bodyY;
            if (bodyH <= HeaderHeight + QingTheme.GapM) return;

            float detailWidth = inRect.width - ListWidth - QingTheme.GapM;
            if (detailWidth >= MinDetailWidth)
            {
                DrawList(new Rect(inRect.x, bodyY, ListWidth, bodyH));
                DrawDetail(new Rect(inRect.xMax - detailWidth, bodyY, detailWidth, bodyH));
                return;
            }

            // 窄窗口把可滚动的列表放在上方，给正文保留整行宽度。
            float listHeight = Mathf.Min(bodyH / 3f, 2f * RowHeight + QingTheme.LabelH
                + QingTheme.GapXS + 2f * QingTheme.GapS);
            DrawList(new Rect(inRect.x, bodyY, inRect.width, listHeight));
            float detailY = bodyY + listHeight + QingTheme.GapM;
            DrawDetail(new Rect(inRect.x, detailY, inRect.width, bodyH - listHeight - QingTheme.GapM));
        }

        /// <summary>
        /// 顶部标题带：左「更新与公告」+ 未读统计，右侧两个操作按钮。
        /// </summary>
        private float DrawHeader(Rect rect)
        {
            string title = "QING_Notice_WindowTitle".Translate();
            int unread = NoticeRepository.UnreadCount;
            string stats = unread > 0
                ? "QING_Notice_UnreadCount".Translate(unread).ToString()
                : "QING_Notice_AllRead".Translate().ToString();
            string reset = "QING_Notice_ResetRead".Translate();
            string markAll = "QING_Notice_MarkAllRead".Translate();
            float titleW, statsW, buttonW;
            using (QingUI.WithFont(GameFont.Medium))
                titleW = Text.CalcSize(title).x + QingTheme.GapM;
            using (QingUI.WithFont(GameFont.Tiny))
                statsW = Text.CalcSize(stats).x + QingTheme.GapM;
            using (QingUI.WithFont(GameFont.Small))
                buttonW = Mathf.Max(108f, Mathf.Max(Text.CalcSize(reset).x, Text.CalcSize(markAll).x) + 2f * QingTheme.GapM);

            QingUI.Label(new Rect(rect.x, rect.y, titleW, rect.height), title, QingTheme.AccentCyan, GameFont.Medium);
            Rect statsRect = new(rect.x + titleW + QingTheme.GapM, rect.y, statsW, rect.height);
            QingUI.Label(statsRect, stats, unread > 0 ? QingTheme.AccentAmber : QingTheme.TextMuted, GameFont.Tiny);

            // 缩窄窗口时把两个操作一起移到第二行，返回实际占用的下边界。
            if (statsRect.xMax + QingTheme.GapM + 2f * buttonW + QingTheme.GapS > rect.xMax)
                rect.y = rect.yMax + QingTheme.GapS;
            Rect resetRect = new(rect.xMax - buttonW, rect.y + 3f, buttonW, rect.height - 6f);
            if (QingUIControls.Button(resetRect, reset, false, false,
                    "QING_Notice_ResetReadTip"))
            {
                NoticeRepository.ResetReadState();
                bodyScroll = Vector2.zero;
            }

            Rect allRect = new(resetRect.x - QingTheme.GapS - buttonW, resetRect.y, buttonW, resetRect.height);
            if (QingUIControls.Button(allRect, markAll, false, false,
                    "QING_Notice_MarkAllReadTip"))
            {
                NoticeRepository.MarkAllRead();
            }
            return rect.yMax;
        }

        // ═══════════════════════════════════════════════════════════
        // 左栏：公告列表
        // ═══════════════════════════════════════════════════════════

        private void DrawList(Rect rect)
        {
            QingUI.Panel(rect);
            Rect inner = rect.ContractedBy(QingTheme.GapS);

            Rect headRect = new(inner.x, inner.y, inner.width, QingTheme.LabelH);
            QingUI.SubHeader(headRect, "QING_Notice_ListHeader".Translate());

            Rect viewRect = new(
                inner.x,
                headRect.yMax + QingTheme.GapXS,
                inner.width,
                inner.height - headRect.height - QingTheme.GapXS);

            if (viewRect.height <= 0f) return;

            IReadOnlyList<NoticeEntry> list = NoticeRepository.Entries;
            if (list == null || list.Count == 0)
            {
                QingUI.Note(viewRect, "QING_Notice_Empty".Translate());
                return;
            }

            // 内容总高：每行留 2 像素缝隙，最后补一行高避免末尾被裁
            float contentH = list.Count * RowHeight;
            float rowW = viewRect.width - QingTheme.ScrollbarW;
            Rect scrollContent = new(0f, 0f, rowW, Mathf.Max(contentH, viewRect.height));

            QingUIScroll.Begin(viewRect, ref listScroll, scrollContent, ListScrollId);

            for (int i = 0; i < list.Count; i++)
            {
                NoticeEntry entry = list[i];
                if (entry == null) continue;

                Rect row = new(0f, i * RowHeight, rowW, RowHeight - QingTheme.GapXS);
                DrawListRow(row, entry);
            }

            QingUIScroll.End();
        }

        /// <summary>
        /// 单条列表行。
        /// 未读与已读的区分不靠「加粗」（IMGUI 没有可靠的加粗），
        /// 而是靠「文字亮度 + 右侧未读点」两重信号 —— 亮度差在缩略状态下更醒目。
        /// </summary>
        private void DrawListRow(Rect row, NoticeEntry entry)
        {
            bool selected = entry.Id == selectedId;
            bool hover = Mouse.IsOver(row);

            if (selected)
            {
                Widgets.DrawBoxSolid(row, QingTheme.PanelBgAlt);
            }
            else if (hover)
            {
                Widgets.DrawBoxSolid(row, QingTheme.RowHoverBg);
            }

            // 左侧类型色条：3px，贯穿整行
            Widgets.DrawBoxSolid(
                new Rect(row.x, row.y, QingTheme.AccentBarW, row.height),
                entry.KindColor);

            // 选中态再叠一条更亮的，把「当前正在看哪条」标死
            if (selected)
            {
                Widgets.DrawBoxSolid(
                    new Rect(row.x, row.y, QingTheme.AccentBarW, row.height),
                    QingTheme.AccentCyan);
            }

            float textX = row.x + QingTheme.AccentBarW + QingTheme.GapM;
            float textW = row.width - (textX - row.x) - QingTheme.GapL;

            // 第一行：标题
            Rect titleRect = new(textX, row.y + 8f, textW, 20f);
            QingUI.Label(
                titleRect,
                entry.Title ?? string.Empty,
                entry.IsUnread ? QingTheme.TextMain : QingTheme.TextDim,
                GameFont.Small);

            // 第二行：类型 · 版本 · 日期
            Rect metaRect = new(textX, titleRect.yMax + 2f, textW, 18f);
            string meta = BuildRowMeta(entry);
            QingUI.Label(metaRect, meta, QingTheme.TextMuted, GameFont.Tiny);

            // 未读点：右上角 6x6 实心方块（IMGUI 画圆要贴图，方块在这个尺寸下视觉无差）
            if (entry.IsUnread)
            {
                Widgets.DrawBoxSolid(
                    new Rect(row.xMax - 14f, row.y + 12f, 6f, 6f),
                    QingTheme.AccentCyan);
            }

            if (Widgets.ButtonInvisible(row))
            {
                Select(entry, markRead: true);
            }
        }

        /// <summary>
        /// 列表行的第二行文本。用「·」分隔而不是空格，
        /// 是因为中文标签里空格不显眼，读起来会糊成一片。
        /// </summary>
        private string BuildRowMeta(NoticeEntry entry)
        {
            string kind = entry.KindLabelKey.Translate();

            bool hasVersion = !string.IsNullOrEmpty(entry.Version);
            bool hasDate = !string.IsNullOrEmpty(entry.DateText);

            if (hasVersion && hasDate)
            {
                return kind + " · v" + entry.Version + " · " + entry.DateText;
            }
            if (hasVersion)
            {
                return kind + " · v" + entry.Version;
            }
            if (hasDate)
            {
                return kind + " · " + entry.DateText;
            }
            return kind;
        }

        // ═══════════════════════════════════════════════════════════
        // 右栏：详情
        // ═══════════════════════════════════════════════════════════

        private void DrawDetail(Rect rect)
        {
            QingUI.Panel(rect);
            Rect inner = rect.ContractedBy(QingTheme.PanelPadX, QingTheme.PanelPadY);

            NoticeEntry entry = CurrentEntry();
            if (entry == null)
            {
                QingUI.Note(inner, "QING_Notice_SelectHint".Translate());
                return;
            }

            // ── 标题 ──
            string title = entry.Title ?? string.Empty;
            float titleHeight;
            using (QingUI.WithFont(GameFont.Medium))
                titleHeight = Mathf.Max(DetailTitleH, Text.CalcHeight(title, inner.width));
            Rect titleRect = new(inner.x, inner.y, inner.width, titleHeight);
            QingUI.Label(
                titleRect,
                title,
                QingTheme.TextMain,
                GameFont.Medium);

            // ── 元信息行 ──
            Rect metaRect = new(inner.x, titleRect.yMax + 2f, inner.width, DetailMetaH);
            DrawDetailMeta(metaRect, entry);

            // ── 分隔线 ──
            float y = metaRect.yMax + QingTheme.GapS;
            QingUI.Divider(inner.x, y, inner.width);
            y += QingTheme.GapM;

            // ── 正文 ──
            Rect bodyRect = new(inner.x, y, inner.width, inner.yMax - y);
            if (bodyRect.height <= 0f) return;

            List<MarkdownLine> lines = entry.GetParsedBody();
            if (lines == null || lines.Count == 0)
            {
                QingUI.Note(bodyRect, "QING_Notice_NoBody".Translate());
                return;
            }

            // Scope 负责在退出时还原 MarkdownRenderer 的三份全局状态
            // （BodyFont / OnLinkClicked / Palette）。
            // 不还原的话，公告窗口一开一关，作者说明页的正文会变成 Tech 冷色。
            using (new MarkdownRenderer.Scope(GameFont.Small, null, MarkdownPalette.Tech))
            {
                MarkdownRenderer.Render(bodyRect, lines, ref bodyScroll);
            }
        }

        /// <summary>
        /// 详情区元信息：类型胶囊 + 版本 + 日期 + 来源文件。
        /// 来源文件只在对调试有意义时显示 —— 这里始终显示，因为它能让玩家
        /// 在报 bug 时直接说出「哪条公告写错了」。
        /// </summary>
        private void DrawDetailMeta(Rect rect, NoticeEntry entry)
        {
            float x = rect.x;

            // ── 类型胶囊 ──
            using (QingUI.WithFont(GameFont.Tiny))
            {
                string kind = entry.KindLabelKey.Translate();
                float kindW = Text.CalcSize(kind).x + 18f;

                Rect kindRect = new(x, rect.y, kindW, rect.height);
                Widgets.DrawBoxSolid(kindRect, QingUI.Alpha(entry.KindColor, 0.16f));
                Widgets.DrawBoxSolid(
                    new Rect(kindRect.x, kindRect.y, 2f, kindRect.height),
                    entry.KindColor);

                QingUI.Label(
                    new Rect(kindRect.x + 9f, kindRect.y, kindRect.width - 9f, kindRect.height),
                    kind,
                    entry.KindColor,
                    GameFont.Tiny);

                x += kindW + QingTheme.GapM;

                // ── 版本 ──
                if (!string.IsNullOrEmpty(entry.Version))
                {
                    string ver = "v" + entry.Version;
                    float verW = Text.CalcSize(ver).x + QingTheme.GapS;
                    QingUI.Label(new Rect(x, rect.y, verW, rect.height), ver, QingTheme.AccentCyanDim, GameFont.Tiny);
                    x += verW + QingTheme.GapM;
                }

                // ── 日期 ──
                if (!string.IsNullOrEmpty(entry.DateText))
                {
                    float dateW = Text.CalcSize(entry.DateText).x + QingTheme.GapS;
                    QingUI.Label(new Rect(x, rect.y, dateW, rect.height), entry.DateText, QingTheme.TextMuted, GameFont.Tiny);
                    x += dateW + QingTheme.GapM;
                }

                // ── 来源文件（右对齐，够宽才画）──
                if (!string.IsNullOrEmpty(entry.SourceFile) && rect.xMax - x > 160f)
                {
                    Rect srcRect = new(rect.xMax - 200f, rect.y, 200f, rect.height);
                    QingUI.Label(srcRect, entry.SourceFile, QingTheme.TextMuted, GameFont.Tiny, TextAnchor.MiddleRight);
                }
            }
        }

        // ═══════════════════════════════════════════════════════════
        // 选中状态管理
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 保证始终有一个合法选中项：
        ///   · 首次打开 → 选第一条
        ///   · 语言切换 → 条目被重建（Id 可能不变但对象换了），按 Id 重新定位
        ///   · 条目消失 → 回退到第一条
        /// </summary>
        private void EnsureSelection()
        {
            string lang = NoticeRepository.CurrentLangCode();
            if (loadedLang != lang)
            {
                loadedLang = lang;
                selectedId = null;
            }

            IReadOnlyList<NoticeEntry> list = NoticeRepository.Entries;
            if (list == null || list.Count == 0)
            {
                selectedId = null;
                return;
            }

            if (!string.IsNullOrEmpty(selectedId))
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] != null && list[i].Id == selectedId)
                    {
                        return;
                    }
                }
            }

            // 没选中或选中项已消失 → 落回第一条。
            // 第一条的正文已经直接展现在详情区了，按「已读」处理；
            // 否则玩家看完直接关窗，下次进盘还会为同一条再弹一次。
            Select(list[0], markRead: true);
        }

        /// <summary>当前选中条目；找不到返回 null</summary>
        private NoticeEntry CurrentEntry()
        {
            if (string.IsNullOrEmpty(selectedId)) return null;

            IReadOnlyList<NoticeEntry> list = NoticeRepository.Entries;
            if (list == null) return null;

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].Id == selectedId)
                {
                    return list[i];
                }
            }
            return null;
        }

        /// <summary>切换选中项</summary>
        private void Select(NoticeEntry entry, bool markRead)
        {
            if (entry == null) return;

            bool changed = entry.Id != selectedId;
            selectedId = entry.Id;

            // 切条目必须归零正文滚动，否则新条目会从上一条的中间位置开始显示
            if (changed)
            {
                bodyScroll = Vector2.zero;
            }

            if (markRead && entry.IsUnread)
            {
                NoticeRepository.MarkRead(entry);
            }
        }

        // ═══════════════════════════════════════════════════════════
        // 对外入口
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 打开公告板。
        /// 若已有实例在栈上则直接前置，不重复创建 ——
        /// onlyOneOfTypeAllowed 已经会拦，但显式判断能让调用方不依赖那条默认值。
        /// </summary>
        /// <param name="markAllReadOnClose">
        /// 进存档自动弹出时传 true：玩家关闭窗口即视为看过本次全部未读公告，整批标读并落盘。
        /// 从主菜单或设置页手动打开时保持 false，保留未读圆点让玩家自己逐条点。
        /// </param>
        public static void Open(bool markAllReadOnClose = false)
        {
            try
            {
                if (Find.WindowStack == null) return;

                Window_NoticeBoard existing = Find.WindowStack.WindowOfType<Window_NoticeBoard>();
                if (existing != null)
                {
                    Find.WindowStack.TryRemove(existing, doCloseSound: false);
                }

                Find.WindowStack.Add(new Window_NoticeBoard { markAllReadOnClose = markAllReadOnClose });
            }
            catch (Exception ex)
            {
                LogUtil.Error("[QING Notices] 打开公告板失败：" + ex);
            }
        }
    }
}
