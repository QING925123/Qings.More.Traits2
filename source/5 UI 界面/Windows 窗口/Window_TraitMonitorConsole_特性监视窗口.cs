using System;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性监视窗口
    ///
    /// 三个角色标签页：殖民者（含囚犯/奴隶） / 敌人 / 访客；另设独立性能页。
    /// 每个条目显示：头像 + 姓名 + 最高稀有度角标 + 特性列表，右侧可一键⭐标记。
    /// 点击条目 → 镜头跳转并选中该角色（窗口保持打开，便于连续查看）。
    ///
    /// 顶部提供「编辑快捷键」按钮，点击打开原版按键设置界面，
    /// 玩家绑定快捷键后即可随时打开本窗口（由 Patch_TraitMonitorConsoleHotkey 监听）。
    ///
    /// 筛选栏（v2 新增）：稀有度分级 / 只看标记 / 关键字搜索 / 排序方式。
    /// 标记（v2 新增）：标记数据由 GameComponent_PawnMark 持久化，头顶图标由 PawnMarkVisualDrawer 绘制。
    ///
    /// ── 性能与健壮性约定（v2 加固）──
    /// 1. 行文本与行高只在「数据变化 / 筛选变化 / 列表宽度变化」时重算，不再每帧重建数组与 StringBuilder；
    /// 2. 缓存刷新用真实时间而非帧号，暂停时不会无谓重扫全图；
    /// 3. 缓存中的角色可能已销毁，绘制前逐条校验，失效条目直接丢弃并触发重扫；
    /// 4. 所有字体 / 颜色 / 锚点修改都放在 try/finally 内，异常不会把 GUI 状态留在半途；
    /// 5. 滚动区外的行跳过绘制（高度走缓存，偏移量不受影响）。
    ///
    /// 继承自 Window_QingBase：
    /// - 拖拽 / 缩放 / 暂停 / 关闭按钮由基类统一处理
    /// - scrollPosition 字段由基类提供
    /// </summary>
    public class Window_TraitMonitorConsole : Window_QingBase
    {
        #region 常量

        /// <summary>本模组快捷键定义名</summary>
        private const string HotkeyDefName = "QING_OpenTraitMonitorConsole";

        /// <summary>列表自动重扫间隔（真实秒）</summary>
        private const float AutoRefreshSeconds = 2f;

        /// <summary>单个条目的最小行高（特性仅占一行时的高度）</summary>
        private const float MinRowHeight = 58f;

        /// <summary>条目之间的垂直间距</summary>
        private const float RowGap = 4f;

        /// <summary>姓名行高度</summary>
        private const float NameHeight = 24f;

        /// <summary>头像尺寸（正方形边长）</summary>
        private const float PortraitSize = 48f;

        /// <summary>星级标记按钮尺寸</summary>
        private const float MarkButtonSize = 22f;

        /// <summary>最高稀有度角标宽度</summary>
        private const float RarityTagWidth = 30f;

        /// <summary>筛选栏高度</summary>
        private const float FilterBarHeight = 30f;

        /// <summary>顶部标题栏高度（金属面板，含标题与快捷键两行）</summary>
        private const float HeaderHeight = 52f;

        /// <summary>标签栏高度（QingUITabs 标准高度，比原版按钮高 8px）</summary>
        private const float TabBarHeight = 38f;

        /// <summary>标签栏动画/悬停状态标识（本窗口专用，避开公共 BarId）</summary>
        private const int TabBarIdMonitor = 0x7A51;

        /// <summary>列表平滑滚动标识（本窗口专用）</summary>
        private const int ScrollIdMonitor = 0x7A52;

        /// <summary>稀有度筛选按钮宽度</summary>
        private const float RarityButtonWidth = 28f;

        /// <summary>稀有度筛选按钮间距</summary>
        private const float RarityButtonGap = 2f;

        /// <summary>搜索框最小宽度，低于此值不再压缩</summary>
        private const float MinSearchWidth = 110f;

        /// <summary>稀有度筛选值：全部</summary>
        private const int RarityFilterAll = -1;

        /// <summary>稀有度筛选值：未设置</summary>
        private const int RarityFilterUnset = -2;

        /// <summary>RarityType 枚举在筛选按钮里的顺序（B/N/R/SR/SSR/UR）</summary>
        private static readonly TraitRaritySystem.RarityType[] FilterRarities =
        [
            TraitRaritySystem.RarityType.B,
            TraitRaritySystem.RarityType.N,
            TraitRaritySystem.RarityType.R,
            TraitRaritySystem.RarityType.SR,
            TraitRaritySystem.RarityType.SSR,
            TraitRaritySystem.RarityType.UR
        ];

        /// <summary>排序方式</summary>
        private enum SortMode
        {
            /// <summary>按姓名（与改动前行为一致）</summary>
            Name,

            /// <summary>按最高稀有度从高到低</summary>
            Rarity
        }

        #endregion

        #region 状态字段

        private const int PerformanceTab = 3;

        /// <summary>当前标签页：0=殖民者 1=敌人 2=访客 3=性能（不索引角色缓存）</summary>
        private int currentTab;

        /// <summary>三个标签页的角色缓存，避免每帧全图扫描（性能考虑）</summary>
        private readonly List<Pawn>[] cachedPawns = [new(), new(), new()];

        /// <summary>当前标签页经过筛选与排序后的行数据</summary>
        private readonly List<PawnRow> cachedRows = [];

        /// <summary>上次刷新缓存的真实时间（秒）</summary>
        private float lastRefreshRealTime = -9999f;

        /// <summary>数据脏标记：为真时下一帧强制重扫，不等间隔到期</summary>
        private bool dataDirty = true;

        /// <summary>行数据版本：集合发生变化时自增，用于触发宽度相关的高度重算</summary>
        private int rowsVersion;

        /// <summary>已计算行高时使用的列表宽度（NaN 表示尚未计算）</summary>
        private float measureWidth = float.NaN;

        /// <summary>搜索关键字（大小写不敏感）</summary>
        private string searchText = string.Empty;

        /// <summary>稀有度筛选：-1=全部，-2=未设置，0..5=B/N/R/SR/SSR/UR</summary>
        private int rarityFilter = RarityFilterAll;

        /// <summary>是否只看已标记角色</summary>
        private bool onlyMarked;

        /// <summary>当前排序方式</summary>
        private SortMode sortMode = SortMode.Name;

        /// <summary>复用的文本构造器，避免每行 new StringBuilder</summary>
        private readonly StringBuilder textBuilder = new();

        /// <summary>标记弹窗（清空全部标记）确认状态，避免误触清空</summary>
        private bool confirmClearMarks;

        /// <summary>绑定的控制台建筑（由 Building_TraitMonitorConsole 登记；快捷键打开时自动取地图上第一台）</summary>
        private Building_TraitMonitorConsole boundConsole;

        /// <summary>绑定控制台是否有电的缓存（只在绑定或状态变化时重算，避免每帧取组件）</summary>
        private bool boundConsoleHasPower = true;

        /// <summary>快捷键定义缓存（惰性解析，避免每帧查 DefDatabase）</summary>
        private static KeyBindingDef cachedHotkeyDef;

        /// <summary>是否已经尝试解析过快捷键定义</summary>
        private static bool hotkeyDefResolved;

        /// <summary>单行数据：角色 + 预计算的文本与行高</summary>
        private sealed class PawnRow
        {
            /// <summary>本行对应的角色（可能被销毁，绘制前必须校验）</summary>
            public Pawn pawn;

            /// <summary>预拼接好的特性文本</summary>
            public string traitText;

            /// <summary>预计算的文本高度</summary>
            public float textHeight;

            /// <summary>行高（含内边距与姓名行）</summary>
            public float rowHeight;

            /// <summary>该角色的最高稀有度（用于角标与排序）</summary>
            public TraitRaritySystem.RarityType rarity;

            /// <summary>文本或宽度变化导致的「需要重算高度」标记</summary>
            public bool heightDirty;
        }

        #endregion

        #region 构造与窗口配置

        public Window_TraitMonitorConsole()
        {
            // 非模态浮动窗口：覆盖基类的模态默认值
            // 1. 不强制暂停 → 打开窗口时游戏照常运行
            forcePause = false;
            // 2. 不吸收窗口外输入 → 可点击地图、下方状态栏、其他标签页
            absorbInputAroundWindow = false;
            // 3. 不阻止镜头拖动 → 可继续用鼠标拖拽画面
            preventCameraMotion = false;
        }

        public override string WindowTitle => "QING_TraitMonitorConsole_Title".Translate();

        public override Vector2 InitialSize => new(680f, 680f);

        /// <summary>
        /// 窗口关闭时清理临时状态：半途的确认弹窗不应在下次打开时残留。
        /// 标记数据本身属于存档，随存档保留，此处不清。
        /// </summary>
        public override void PostClose()
        {
            // 滚动位置属于临时 UI 状态：下次打开应从头开始，否则会停在上次的奇怪位置
            QingUIScroll.Reset(ScrollIdMonitor);
            base.PostClose();
            confirmClearMarks = false;
        }

        public override void DoWindowContents(Rect inRect)
        {
            // 整窗机箱底：深色金属面板 + 四角 L 角标。
            // 原版窗口背景仍在外圈（Window.Margin 的 18px），所以看起来像"嵌在框里的机箱"。
            QingUI.Panel(inRect);

            Map map = Find.CurrentMap;
            if (map == null)
            {
                DrawConsoleEmptyState(inRect, "QING_TraitMonitorConsole_NoMap".Translate());
                return;
            }

            // 确保当前地图上有头顶标记绘制组件。
            // 必须每次都检查而不是只做一次：玩家在窗口开着的时候切换地图，
            // 新地图上还没有这个组件，标记就会「看不到图标」——这正是最容易被漏掉的一类 bug。
            PawnMarkVisualDrawer.GetOrCreate(map);

            // 顶部：标题 + 快捷键信息 + 编辑快捷键按钮
            Rect headerRect = new(inRect.x + 8f, inRect.y + 6f, inRect.width - 16f, HeaderHeight);
            DrawHeader(headerRect);

            // 标签栏
            Rect tabRect = new(headerRect.x, headerRect.yMax + 6f, headerRect.width, TabBarHeight);
            DrawTabBar(tabRect);

            // 性能页与角色筛选无关。必须在 RefreshData 之前分流，避免重扫地图或越界访问 cachedPawns[3]。
            if (currentTab == PerformanceTab)
            {
                float top = tabRect.yMax + 6f;
                float height = inRect.yMax - top - 40f;
                top = DrawSignalBanner(inRect, top, ref height);
                DrawPerformance(new Rect(tabRect.x, top, tabRect.width, height));
                return;
            }

            // 筛选栏
            Rect filterRect = new(tabRect.x, tabRect.yMax + 4f, tabRect.width, FilterBarHeight);
            DrawFilterBar(filterRect);

            // 信号中断横幅：控制台被拆除 / 断电时，数据不再可信
            float contentTop = filterRect.yMax + 4f;
            float contentHeight = inRect.height - contentTop - 40f;
            contentTop = DrawSignalBanner(inRect, contentTop, ref contentHeight);

            // 按间隔刷新当前地图的角色缓存；筛选条件变化会置脏，立即重扫
            float now = Time.realtimeSinceStartup;
            if (dataDirty || now - lastRefreshRealTime >= AutoRefreshSeconds)
            {
                RefreshData(map);
            }

            // 列表区域（底部预留关闭按钮空间）
            Rect listRect = new(inRect.x + 8f, contentTop, inRect.width - 16f, contentHeight);
            DrawPawnList(listRect);
        }

        /// <summary>
        /// 绑定控制台建筑（由建筑在打开窗口时调用）。
        /// 绑定后本窗口即可在建筑被拆除 / 断电时给出「信号中断」提示。
        /// </summary>
        public void BindConsole(Building_TraitMonitorConsole console)
        {
            boundConsole = console;
            RefreshBoundConsolePower();
        }

        /// <summary>重算绑定控制台的供电状态；建筑为空视为始终可用</summary>
        private void RefreshBoundConsolePower()
        {
            if (boundConsole == null || boundConsole.Destroyed)
            {
                boundConsoleHasPower = true;
                return;
            }

            CompPowerTrader power = boundConsole.GetComp<CompPowerTrader>();
            boundConsoleHasPower = power == null || power.PowerOn;
        }

        /// <summary>
        /// 绘制「信号中断」横幅。
        /// 返回列表区域的新起点；无横幅时原样返回。
        /// </summary>
        private float DrawSignalBanner(Rect inRect, float contentTop, ref float contentHeight)
        {
            if (boundConsole == null)
            {
                return contentTop;
            }

            bool destroyed = boundConsole.Destroyed;
            if (!destroyed)
            {
                RefreshBoundConsolePower();
                if (boundConsoleHasPower)
                {
                    return contentTop;
                }
            }

            const float BannerHeight = 28f;
            Rect bannerRect = new(inRect.x, contentTop, inRect.width, BannerHeight);

            // 警戒条：深红底 + 红描边 + 左侧呼吸闪烁条。
            // 断电/被拆是必须抢注意力的状态，用一明一暗的呼吸比静态红块更容易被看见。
            Widgets.DrawBoxSolidWithOutline(bannerRect,
                new Color(0.30f, 0.08f, 0.08f, 0.95f),
                QingUI.Alpha(QingTheme.Danger, 0.75f), 1);

            float pulse = QingUIAnim.Breath(1.1f, 0.35f, 1f);
            Widgets.DrawBoxSolid(
                new Rect(bannerRect.x + 2f, bannerRect.y + 2f, 4f, bannerRect.height - 4f),
                QingUI.Alpha(QingTheme.Danger, pulse));

            string bannerText = destroyed
                ? "QING_TraitMonitorConsole_SignalLost".Translate()
                : "QING_TraitMonitorConsole_NoPowerBanner".Translate();
            QingUI.Label(
                new Rect(bannerRect.x + 14f, bannerRect.y, bannerRect.width - 20f, bannerRect.height),
                $"⚠  {bannerText}", QingTheme.Warning, GameFont.Small, TextAnchor.MiddleLeft);

            contentTop += BannerHeight + 4f;
            contentHeight -= BannerHeight + 4f;
            return contentTop;
        }

        #endregion

        #region 顶部标题与快捷键

        /// <summary>绘制顶部标题栏：标题、快捷键显示、编辑快捷键按钮</summary>
        private void DrawHeader(Rect headerRect)
        {
            // 金属面板 + 激活描边：头部是整窗的状态栏，用最高视觉强度
            QingUI.Panel(headerRect, corners: true, active: true);

            GameComponent_PawnMark markManager = GameComponent_PawnMark.Get();
            int markCount = markManager?.Count ?? 0;

            // 左侧 3px 青色数据条：给标题一个「信号在线」的锚点
            Widgets.DrawBoxSolid(
                new Rect(headerRect.x + QingTheme.GapM, headerRect.y + 13f,
                    QingTheme.AccentBarW, 26f),
                QingTheme.AccentCyan);

            float textX = headerRect.x + QingTheme.GapM + QingTheme.AccentBarW + QingTheme.GapM;
            // 右侧给两个按钮预留 292px（96 + 6 间距 + 180 + 边距）
            float textWidth = Mathf.Max(80f, headerRect.width - 340f);

            QingUI.Label(new Rect(textX, headerRect.y + 6f, textWidth, 26f),
                WindowTitle, QingTheme.AccentCyan, GameFont.Medium, TextAnchor.MiddleLeft);

            // 标记数量：琥珀小胶囊，只在有标记时出现，与行内 ★ 呼应
            if (markCount > 0)
            {
                string markText = "QING_TraitMonitorConsole_MarkCount".Translate(markCount);
                float pillWidth = Mathf.Min(140f, Text.CalcSize(markText).x + 18f);
                Rect pillRect = new(textX + textWidth - pillWidth - 4f, headerRect.y + 11f, pillWidth, 20f);
                Widgets.DrawBoxSolidWithOutline(pillRect,
                    QingUI.Alpha(QingTheme.AccentAmber, 0.16f),
                    QingUI.Alpha(QingTheme.AccentAmber, 0.8f), 1);
                QingUI.Label(pillRect, markText, QingTheme.AccentAmber, GameFont.Tiny, TextAnchor.MiddleCenter);
            }

            // 当前快捷键（走静态缓存，不再每帧查 DefDatabase）
            KeyBindingDef hotkey = GetHotkeyDef();
            string hotkeyText = hotkey != null && hotkey.MainKey != KeyCode.None ? hotkey.MainKeyLabel : "-";
            QingUI.Note(new Rect(textX, headerRect.y + 31f, textWidth, 18f),
                "QING_TraitMonitorConsole_HotkeyLabel".Translate(hotkeyText));

            // 清空标记按钮：有标记时才显示，且需要二次确认
            float buttonX = headerRect.xMax - 290f;
            if (markCount > 0)
            {
                Rect clearRect = new(buttonX, headerRect.y + 9f, 96f, 34f);
                string clearLabel = confirmClearMarks
                    ? "QING_TraitMonitorConsole_ClearMarksConfirm".Translate()
                    : "QING_TraitMonitorConsole_ClearMarks".Translate();

                if (confirmClearMarks
                        ? DrawDangerPlate(clearRect, clearLabel)
                        : QingUIControls.Button(clearRect, clearLabel))
                {
                    if (confirmClearMarks)
                    {
                        markManager.ClearAll();
                        confirmClearMarks = false;
                        dataDirty = true;
                    }
                    else
                    {
                        confirmClearMarks = true;
                    }
                }

                buttonX += 102f;
            }
            else
            {
                confirmClearMarks = false;
            }

            // 编辑快捷键按钮 → 打开原版按键设置界面
            if (QingUIControls.Button(new Rect(buttonX, headerRect.y + 9f, 180f, 34f),
                    "QING_TraitMonitorConsole_EditHotkey".Translate()))
            {
                OpenHotkeyEditor();
            }

            // 底部渐隐分隔：把头部与标签栏分层
            QingUI.FadeLine(headerRect.x + QingTheme.GapM, headerRect.yMax - 1f,
                headerRect.width - QingTheme.GapM * 2f, QingUI.Alpha(QingTheme.AccentCyan, 0.35f));
        }

        /// <summary>取快捷键定义（静态缓存 + KeyPrefs 兜底），失败返回 null 而非抛异常</summary>
        private static KeyBindingDef GetHotkeyDef()
        {
            if (!hotkeyDefResolved)
            {
                cachedHotkeyDef = DefDatabase<KeyBindingDef>.GetNamedSilentFail(HotkeyDefName);
                hotkeyDefResolved = true;
            }

            return cachedHotkeyDef;
        }

        /// <summary>打开原版按键设置界面，并确保本模组的快捷键条目已注册</summary>
        private static void OpenHotkeyEditor()
        {
            // 新加入的 KeyBindingDef 可能尚未写入按键偏好，补一次默认绑定再打开设置界面
            KeyPrefs.KeyPrefsData?.AddMissingDefaultBindings();
            Find.WindowStack.Add(new Dialog_KeyBindings());
        }

        #endregion

        #region 标签栏

        /// <summary>标签文字缓存：只在首次绘制时翻译一次，避免每帧新建数组</summary>
        private static string[] cachedTabLabels;

        private void DrawTabBar(Rect rect)
        {
            cachedTabLabels ??=
            [
                "QING_TraitMonitorConsole_Tab_Colonists".Translate(),
                "QING_TraitMonitorConsole_Tab_Enemies".Translate(),
                "QING_TraitMonitorConsole_Tab_Visitors".Translate(),
                "QING_TraitMonitorConsole_Tab_Performance".Translate()
            ];

            // QingUITabs：等宽分段 + 选中态底部青条 + 悬停提亮 + 滑动过渡
            int clicked = QingUITabs.Draw(rect, cachedTabLabels, currentTab, TabBarIdMonitor);
            if (clicked >= 0 && clicked != currentTab)
            {
                currentTab = clicked;
                scrollPosition = Vector2.zero;
                QingUIScroll.Reset(ScrollIdMonitor);
                if (currentTab == PerformanceTab)
                    perfRefreshAt = 0f;
                else
                    MarkDataDirty(); // 返回角色页时再重扫，避免在性能页内刷新角色。
            }
        }

        #endregion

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

        #region 筛选栏控件

        /// <summary>
        /// 危险操作按钮（自绘）：常态与普通按钮同形，二次确认时描边与文字转红。
        /// QingUIControls.Button 没有危险色变体，这里单开一个，避免借用基类的灰皮版本。
        /// </summary>
        private static bool DrawDangerPlate(Rect rect, string label)
        {
            bool hover = Mouse.IsOver(rect);
            Widgets.DrawBoxSolidWithOutline(rect,
                QingUI.Alpha(QingTheme.Danger, hover ? 0.22f : 0.14f),
                hover ? QingTheme.Danger : QingUI.Alpha(QingTheme.Danger, 0.7f), 1);
            QingUI.Label(rect, label, QingTheme.Danger, GameFont.Small, TextAnchor.MiddleCenter);
            return Widgets.ButtonInvisible(rect);
        }

        #endregion

        #region 筛选栏

        /// <summary>
        /// 绘制筛选栏：稀有度分级 / 仅标记 / 排序 / 搜索。
        /// 任一控件状态变化都把数据标脏，下一帧立刻重建列表。
        /// </summary>
        private void DrawFilterBar(Rect rect)
        {
            // 平铺面板：筛选栏是一条「控制带」，不用九宫格避免与头部争夺注意力
            QingUI.Panel(rect, corners: false);
            Rect inner = new(rect.x + 6f, rect.y + 3f, rect.width - 12f, rect.height - 6f);

            GameFont prevFont = Text.Font;
            Color prevColor = GUI.color;
            try
            {
                Text.Font = GameFont.Tiny;

                float x = inner.x;
                float btnHeight = inner.height;

                // ── 稀有度按钮组 ──
                string allLabel = "QING_TraitMonitorConsole_Filter_All".Translate();
                if (DrawFilterToggle(new Rect(x, inner.y, RarityButtonWidth + 6f, btnHeight), allLabel, rarityFilter == RarityFilterAll, Color.white))
                {
                    rarityFilter = RarityFilterAll;
                    MarkDataDirty();
                }
                x += RarityButtonWidth + 8f;

                for (int i = 0; i < FilterRarities.Length; i++)
                {
                    var rarity = FilterRarities[i];
                    bool active = rarityFilter == (int)rarity;
                    Color rarityColor = TraitRaritySystem.TraitRarityDefCache.GetRarityDef(rarity)?.GetColor() ?? Color.white;

                    if (DrawFilterToggle(new Rect(x, inner.y, RarityButtonWidth, btnHeight), rarity.ToString(), active, rarityColor))
                    {
                        // 再次点击已选中的等级 → 回到「全部」，省一次点「全部」按钮
                        rarityFilter = active ? RarityFilterAll : (int)rarity;
                        MarkDataDirty();
                    }

                    x += RarityButtonWidth + RarityButtonGap;
                }

                // ── 未设置 ──
                if (DrawFilterToggle(new Rect(x, inner.y, RarityButtonWidth + 8f, btnHeight),
                        "QING_TraitMonitorConsole_Filter_Unset".Translate(), rarityFilter == RarityFilterUnset, Color.gray))
                {
                    rarityFilter = rarityFilter == RarityFilterUnset ? RarityFilterAll : RarityFilterUnset;
                    MarkDataDirty();
                }
                x += RarityButtonWidth + 12f;

                // ── 仅标记 ──
                if (DrawFilterToggle(new Rect(x, inner.y, 30f, btnHeight), "★", onlyMarked, GameComponent_PawnMark.DefaultMarkColor))
                {
                    onlyMarked = !onlyMarked;
                    MarkDataDirty();
                }
                x += 34f;

                // ── 排序 ──
                string sortLabel = sortMode == SortMode.Name
                    ? "QING_TraitMonitorConsole_Sort_Name".Translate()
                    : "QING_TraitMonitorConsole_Sort_Rarity".Translate();

                if (QingUIControls.Button(new Rect(x, inner.y, 64f, btnHeight), sortLabel))
                {
                    sortMode = sortMode == SortMode.Name ? SortMode.Rarity : SortMode.Name;
                    MarkDataDirty();
                }
                x += 68f;

                // ── 搜索框（占满剩余宽度）──
                float searchWidth = inner.xMax - x;
                if (searchWidth < MinSearchWidth)
                {
                    searchWidth = MinSearchWidth;
                }

                Rect searchRect = new(x, inner.y, searchWidth, btnHeight);
                // 原版 TextField 外面套一层细框：硬改原版 GUIStyle 风险不划算，
                // 套框既统一了视觉，又不动原版控件的内部实现。
                QingUI.Panel(searchRect, corners: false);
                Rect fieldRect = new(searchRect.x + 2f, searchRect.y + 2f,
                    searchRect.width - 4f, searchRect.height - 4f);
                string prevSearch = searchText;
                searchText = Widgets.TextField(fieldRect, searchText ?? string.Empty);
                if (!string.Equals(searchText, prevSearch, StringComparison.Ordinal))
                {
                    MarkDataDirty();
                }

                // 占位提示：搜索为空时显示，纯视觉提示不参与命中
                if (string.IsNullOrEmpty(searchText))
                {
                    QingUI.Label(new Rect(fieldRect.x + 2f, fieldRect.y, fieldRect.width - 4f, fieldRect.height),
                        "QING_TraitMonitorConsole_SearchPlaceholder".Translate(),
                        QingTheme.TextMuted, GameFont.Tiny, TextAnchor.MiddleLeft);
                }
            }
            finally
            {
                Text.Font = prevFont;
                GUI.color = prevColor;
            }
        }

        /// <summary>
        /// 筛选开关（自绘药丸）：激活时以该稀有度色做底与描边，未激活只留暗底灰字。
        /// 六个稀有度等级因此变成六颗不同颜色的「指示灯」，比彩色文字更好扫读。
        /// </summary>
        private static bool DrawFilterToggle(Rect rect, string label, bool active, Color activeColor)
        {
            bool hover = Mouse.IsOver(rect);

            Color bg = active
                ? QingUI.Alpha(activeColor, hover ? 0.30f : 0.22f)
                : (hover ? QingTheme.PanelBgAlt : QingTheme.CardBg);
            Color border = active
                ? QingUI.Alpha(activeColor, 0.9f)
                : QingUI.Alpha(QingTheme.BorderDim, hover ? 0.8f : 0.45f);

            Widgets.DrawBoxSolidWithOutline(rect, bg, border, 1);

            // 激活态：顶部 2px 色条 —— 一颗点亮的指示灯
            if (active)
            {
                Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, rect.width, 2f), activeColor);
            }

            QingUI.Label(rect, label,
                active ? activeColor : (hover ? QingTheme.TextMain : QingTheme.TextDim),
                GameFont.Tiny, TextAnchor.MiddleCenter);

            return Widgets.ButtonInvisible(rect);
        }

        #endregion

        #region 数据采集与筛选

        /// <summary>把数据标脏：下一帧强制重扫并重建行</summary>
        private void MarkDataDirty()
        {
            dataDirty = true;
        }

        /// <summary>
        /// 重扫当前地图 → 分类 → 筛选 → 排序 → 生成行数据。
        /// 只在「间隔到期 / 数据标脏」时调用，不再是每帧动作。
        /// </summary>
        private void RefreshData(Map map)
        {
            dataDirty = false;
            lastRefreshRealTime = Time.realtimeSinceStartup;

            ScanPawns(map);
            BuildRows();
        }

        /// <summary>重扫当前地图，按分类填充三个标签页的角色缓存</summary>
        private void ScanPawns(Map map)
        {
            for (int i = 0; i < cachedPawns.Length; i++)
            {
                cachedPawns[i].Clear();
            }

            // AllPawnsSpawned 返回 IReadOnlyList<Pawn>，此处只读遍历，无需转 List
            IReadOnlyList<Pawn> all = map.mapPawns.AllPawnsSpawned;
            if (all == null)
            {
                return;
            }

            for (int i = 0; i < all.Count; i++)
            {
                Pawn p = all[i];

                // 过滤：空引用 / 已死亡 / 已销毁 / 未生成 / 非类人
                if (p == null || p.Destroyed || p.Dead || !p.Spawned)
                {
                    continue;
                }

                if (!p.RaceProps.Humanlike)
                {
                    continue;
                }

                cachedPawns[Classify(p)].Add(p);
            }
        }

        /// <summary>
        /// 对当前标签页应用筛选与排序，生成行数据。
        /// 稀有度在筛选阶段就算好并缓存进行数据，排序只做数组比较，不在比较器里反复遍历特性。
        /// </summary>
        private void BuildRows()
        {
            cachedRows.Clear();
            rowsVersion++;

            List<Pawn> source = cachedPawns[currentTab];
            GameComponent_PawnMark markManager = GameComponent_PawnMark.Get();

            bool hasSearch = !string.IsNullOrEmpty(searchText);
            bool rarityFilterActive = rarityFilter != RarityFilterAll;

            for (int i = 0; i < source.Count; i++)
            {
                Pawn pawn = source[i];

                // 缓存可能已失效（角色在两次扫描之间被销毁）
                if (pawn == null || pawn.Destroyed || pawn.Dead || !pawn.Spawned)
                {
                    continue;
                }

                // 仅标记筛选
                if (onlyMarked && (markManager == null || !markManager.IsMarked(pawn)))
                {
                    continue;
                }

                // 稀有度筛选：命中「任一特性的稀有度」（未设置 / 某个等级各自成一类）
                TraitRaritySystem.RarityType highest = HighestRarityOf(pawn);
                if (rarityFilterActive && !MatchesRarityFilter(pawn))
                {
                    continue;
                }

                // 关键字筛选：命中姓名或任一特性名
                if (hasSearch && !MatchesSearch(pawn))
                {
                    continue;
                }

                cachedRows.Add(new PawnRow
                {
                    pawn = pawn,
                    rarity = highest,
                    heightDirty = true
                });
            }

            SortRows();

            // 行集合已重建：宽度相关的高度缓存全部作废
            measureWidth = float.NaN;
        }

        /// <summary>
        /// 排序规则：
        /// 1. 已标记的永远排在前面（标记即「重点关注」，浮到顶部才符合直觉）；
        /// 2. 组内按选定方式排序 —— 姓名（序数忽略大小写）或最高稀有度（高→低）。
        ///
        /// 实现注意：稀有度权重与行对象先配成对再排序。
        /// 不能用「在比较器里 IndexOf 回查索引」的写法——重复元素会让 IndexOf 返回首个匹配位置，
        /// 权重与行就此错位；配成对后每个权重都钉死在它自己的行上，天然免疫重复。
        /// </summary>
        private void SortRows()
        {
            int count = cachedRows.Count;
            if (count <= 1)
            {
                return;
            }

            GameComponent_PawnMark markManager = GameComponent_PawnMark.Get();

            List<SortPair> pairs = new(count);
            for (int i = 0; i < count; i++)
            {
                PawnRow row = cachedRows[i];
                pairs.Add(new SortPair(
                    row,
                    RaritySortOrder(row.rarity),
                    markManager != null && markManager.IsMarked(row.pawn)));
            }

            bool byRarity = sortMode == SortMode.Rarity;

            pairs.Sort((a, b) =>
            {
                // 已标记优先
                if (a.marked != b.marked)
                {
                    return a.marked ? -1 : 1;
                }

                // 组内按稀有度（仅稀有度模式）
                if (byRarity && a.rarityOrder != b.rarityOrder)
                {
                    return b.rarityOrder.CompareTo(a.rarityOrder);
                }

                // 最后一律按姓名序数比较，保证排序结果完全确定
                return string.Compare(a.row.pawn.LabelShortCap, b.row.pawn.LabelShortCap, StringComparison.OrdinalIgnoreCase);
            });

            cachedRows.Clear();
            for (int i = 0; i < pairs.Count; i++)
            {
                cachedRows.Add(pairs[i].row);
            }
        }

        /// <summary>排序配对：行对象 + 预计算的权重标记，避免比较器内回查索引</summary>
        private readonly struct SortPair(PawnRow row, int rarityOrder, bool marked)
        {
            /// <summary>行对象</summary>
            public readonly PawnRow row = row;

            /// <summary>稀有度权重（越大越稀有）</summary>
            public readonly int rarityOrder = rarityOrder;

            /// <summary>是否已标记</summary>
            public readonly bool marked = marked;
        }

        /// <summary>
        /// 角色分类：
        /// 0 = 殖民者（自由殖民者 / 囚犯 / 奴隶，按需求囚犯归入殖民者页）
        /// 1 = 敌人（与玩家敌对）
        /// 2 = 访客（其余类人：中立、盟友、访客等）
        /// </summary>
        private static int Classify(Pawn p)
        {
            if (p.IsFreeColonist || p.IsPrisonerOfColony || p.IsSlaveOfColony)
            {
                return 0;
            }

            if (p.HostileTo(Faction.OfPlayer))
            {
                return 1;
            }

            return 2;
        }

        /// <summary>
        /// 稀有度筛选匹配：遍历该角色的全部特性，任一特性的稀有度命中所选等级即算命中。
        /// 「未设置」单独归一类：只有「所有特性都没配稀有度」的角色才会出现在未设置页签下。
        /// </summary>
        private bool MatchesRarityFilter(Pawn pawn)
        {
            List<Trait> traits = pawn.story?.traits?.allTraits;
            if (traits == null || traits.Count == 0)
            {
                // 无特性角色只在「未设置」视角下有意义
                return rarityFilter == RarityFilterUnset;
            }

            bool anyConfigured = false;

            for (int i = 0; i < traits.Count; i++)
            {
                Trait trait = traits[i];
                if (trait?.def == null)
                {
                    continue;
                }

                TraitRaritySystem.RarityType rarity =
                    TraitRaritySystem.TraitColorLoader.GetTraitRarityType(trait.def, trait.Degree);

                if (rarity == TraitRaritySystem.RarityType.Unset)
                {
                    continue;
                }

                anyConfigured = true;

                if ((int)rarity == rarityFilter)
                {
                    return true;
                }
            }

            // 未选到任何已配置稀有度的特性时，看是否命中「未设置」筛选
            return rarityFilter == RarityFilterUnset && !anyConfigured;
        }

        /// <summary>
        /// 关键字匹配：姓名或任一特性的标签（含大小写不敏感）。
        /// 使用 OrdinalIgnoreCase 而不是 ToLower 比较，避免每次比较都分配新字符串。
        /// </summary>
        private bool MatchesSearch(Pawn pawn)
        {
            if (pawn.LabelShortCap != null
                && pawn.LabelShortCap.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            List<Trait> traits = pawn.story?.traits?.allTraits;
            if (traits == null)
            {
                return false;
            }

            for (int i = 0; i < traits.Count; i++)
            {
                string label = traits[i]?.LabelCap;
                if (label != null && label.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>取角色所有特性中的最高稀有度；全部未设置时返回 Unset</summary>
        private static TraitRaritySystem.RarityType HighestRarityOf(Pawn pawn)
        {
            List<Trait> traits = pawn.story?.traits?.allTraits;
            if (traits == null || traits.Count == 0)
            {
                return TraitRaritySystem.RarityType.Unset;
            }

            int best = -1;
            for (int i = 0; i < traits.Count; i++)
            {
                Trait trait = traits[i];
                if (trait?.def == null)
                {
                    continue;
                }

                int order = RaritySortOrder(TraitRaritySystem.TraitColorLoader.GetTraitRarityType(trait.def, trait.Degree));
                if (order > best)
                {
                    best = order;
                }
            }

            return best < 0 ? TraitRaritySystem.RarityType.Unset : RaritySortOrderToType(best);
        }

        /// <summary>稀有度排序权重：越大越稀有；Unset 记 0</summary>
        private static int RaritySortOrder(TraitRaritySystem.RarityType rarity) => rarity switch
        {
            TraitRaritySystem.RarityType.B => 1,
            TraitRaritySystem.RarityType.N => 2,
            TraitRaritySystem.RarityType.R => 3,
            TraitRaritySystem.RarityType.SR => 4,
            TraitRaritySystem.RarityType.SSR => 5,
            TraitRaritySystem.RarityType.UR => 6,
            _ => 0
        };

        /// <summary>排序权重反查稀有度类型（与 RaritySortOrder 严格互逆）</summary>
        private static TraitRaritySystem.RarityType RaritySortOrderToType(int order) => order switch
        {
            1 => TraitRaritySystem.RarityType.B,
            2 => TraitRaritySystem.RarityType.N,
            3 => TraitRaritySystem.RarityType.R,
            4 => TraitRaritySystem.RarityType.SR,
            5 => TraitRaritySystem.RarityType.SSR,
            6 => TraitRaritySystem.RarityType.UR,
            _ => TraitRaritySystem.RarityType.Unset
        };

        #endregion

        #region 列表绘制

        /// <summary>绘制当前标签页的角色列表</summary>
        private void DrawPawnList(Rect rect)
        {
            QingUI.Panel(rect);
            Rect inner = rect.ContractedBy(6f);

            if (cachedRows.Count == 0)
            {
                // 区分「本来就没目标」与「被筛选条件筛空了」，避免玩家误以为是 bug
                bool filtered = onlyMarked || rarityFilter != RarityFilterAll || !string.IsNullOrEmpty(searchText);
                DrawConsoleEmptyState(inner, filtered
                    ? "QING_TraitMonitorConsole_NoMatch".Translate()
                    : "QING_TraitMonitorConsole_Empty".Translate());
                return;
            }

            // 预留滚动条宽度，保证文本换行宽度与绘制时一致
            const float ScrollbarWidth = 20f;
            float rowWidth = inner.width - ScrollbarWidth;
            float textWidth = rowWidth - PortraitSize - 25f - MarkButtonSize - RarityTagWidth - 6f;

            // 只有宽度变化或行集合变化时才重算文本与高度
            EnsureMeasured(textWidth);

            float contentHeight = 0f;
            for (int i = 0; i < cachedRows.Count; i++)
            {
                contentHeight += cachedRows[i].rowHeight + RowGap;
            }

            Rect viewRect = new(0f, 0f, rowWidth, Mathf.Max(contentHeight, inner.height));

            // 平滑滚动：QingUIScroll.Begin 内部就是转发 Widgets.BeginScrollView，
            // 视口裁切、滚动条、滚动位置语义完全一致，只是额外加了滚轮惯性与指数收敛。
            QingUIScroll.Begin(inner, ref scrollPosition, viewRect, ScrollIdMonitor);
            try
            {
                float y = 0f;
                for (int i = 0; i < cachedRows.Count; i++)
                {
                    PawnRow row = cachedRows[i];
                    float rowHeight = row.rowHeight;

                    // 视口剔除：完全在可视区之外的行走缓存高度、不做绘制
                    if (y + rowHeight >= scrollPosition.y && y <= scrollPosition.y + inner.height)
                    {
                        DrawPawnRow(new Rect(0f, y, viewRect.width, rowHeight), row);
                    }

                    y += rowHeight + RowGap;
                }
            }
            finally
            {
                QingUIScroll.End();
            }
        }

        /// <summary>
        /// 确保所有行都已按给定宽度测量过。
        /// 触发条件：首次绘制 / 窗口缩放导致宽度变化 / 行集合版本变化（切页、筛选、排序）。
        /// </summary>
        private void EnsureMeasured(float textWidth)
        {
            if (Mathf.Approximately(measureWidth, textWidth) && !HasDirtyRows())
            {
                return;
            }

            GameFont prevFont = Text.Font;
            try
            {
                // CalcHeight 依赖当前字体，先切到与绘制一致的小字体
                Text.Font = GameFont.Tiny;

                for (int i = 0; i < cachedRows.Count; i++)
                {
                    PawnRow row = cachedRows[i];

                    // 文本未构建 / 角色特性变化导致的脏行 → 重新拼接
                    if (row.traitText == null || row.heightDirty)
                    {
                        row.traitText = BuildTraitText(row.pawn);
                        row.textHeight = Text.CalcHeight(row.traitText, textWidth);
                        row.heightDirty = false;
                    }

                    // 行高 = 上下内边距 + 姓名行 + 特性文本实际高度；不足最小行高时取最小行高
                    row.rowHeight = Mathf.Max(MinRowHeight, 4f + NameHeight + row.textHeight + 4f);
                }
            }
            finally
            {
                Text.Font = prevFont;
            }

            measureWidth = textWidth;
        }

        /// <summary>是否存在需要重算高度的行</summary>
        private bool HasDirtyRows()
        {
            for (int i = 0; i < cachedRows.Count; i++)
            {
                if (cachedRows[i].traitText == null || cachedRows[i].heightDirty)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>绘制单个角色条目：⭐按钮 + 最高稀有度角标 + 头像 + 姓名 + 特性</summary>
        private void DrawPawnRow(Rect rowRect, PawnRow row)
        {
            Pawn pawn = row.pawn;

            // 防御：缓存中的角色可能在两次扫描之间被销毁（本帧就此跳过，不再访问其成员）
            if (pawn == null || pawn.Destroyed || pawn.Dead || !pawn.Spawned)
            {
                MarkDataDirty();
                return;
            }

            GameComponent_PawnMark markManager = GameComponent_PawnMark.Get();
            bool marked = markManager != null && markManager.IsMarked(pawn);

            // 卡片底：悬停时浮出青色描边与左侧竖条（RowCard 内部处理，不再调用原版 DrawHighlight）
            bool hover = QingUI.RowCard(rowRect);

            // 已标记行：保留标记色竖条，外加一层 25% 透明外沿做「发光」感
            if (marked)
            {
                Color markColor = GameComponent_PawnMark.DefaultMarkColor;
                Widgets.DrawBoxSolid(new Rect(rowRect.x, rowRect.y, 3f, rowRect.height), markColor);
                Widgets.DrawBoxSolid(new Rect(rowRect.x + 3f, rowRect.y, 2f, rowRect.height),
                    QingUI.Alpha(markColor, 0.25f));
            }

            // ── ⭐ 标记按钮（自绘小方牌）──
            Rect markRect = new(rowRect.xMax - MarkButtonSize - 2f, rowRect.y + 4f, MarkButtonSize, MarkButtonSize);
            DrawMarkButton(markRect, marked, pawn);

            if (Mouse.IsOver(markRect))
            {
                TooltipHandler.TipRegion(markRect, marked
                    ? "QING_TraitMonitorConsole_UnmarkTip".Translate()
                    : "QING_TraitMonitorConsole_MarkTip".Translate());
            }

            // ── 最高稀有度角标 ──
            if (row.rarity != TraitRaritySystem.RarityType.Unset)
            {
                TraitRaritySystem.TraitRarityDef rarityDef = TraitRaritySystem.TraitRarityDefCache.GetRarityDef(row.rarity);
                if (rarityDef != null)
                {
                    // 胶囊牌：底色取该稀有度色的 18%，同色描边 + 彩字 —— 一眼可扫读等级
                    Rect rarityRect = new(markRect.x - RarityTagWidth - 4f, rowRect.y + 6f, RarityTagWidth, NameHeight - 4f);
                    Color rarityColor = rarityDef.GetColor();

                    Widgets.DrawBoxSolidWithOutline(rarityRect,
                        QingUI.Alpha(rarityColor, 0.18f), QingUI.Alpha(rarityColor, 0.85f), 1);
                    QingUI.Label(rarityRect.ContractedBy(1f), rarityDef.label ?? row.rarity.ToString(),
                        rarityColor, GameFont.Tiny, TextAnchor.MiddleCenter);
                }
            }

            // 头像：复用原版殖民者头像逻辑（PortraitsCache，自带缓存）
            Rect portraitRect = new(rowRect.x + 5f, rowRect.y + 5f, PortraitSize, PortraitSize);
            // 先铺一层底 + 1px 青色取景框，头像本身仍走 PortraitsCache（原版缓存，零额外开销）
            Widgets.DrawBoxSolidWithOutline(portraitRect.ExpandedBy(1f), QingTheme.CardBg,
                QingUI.Alpha(QingTheme.AccentCyan, 0.3f), 1);
            GUI.DrawTexture(portraitRect, PortraitsCache.Get(pawn, new Vector2(PortraitSize, PortraitSize), Rot4.South));

            float textX = portraitRect.xMax + 10f;
            float textWidth = row.rarity != TraitRaritySystem.RarityType.Unset
                ? rowRect.width - PortraitSize - 25f - MarkButtonSize - RarityTagWidth - 6f
                : rowRect.width - PortraitSize - 25f - MarkButtonSize;

            // 姓名（单行）：已标记的在名字前加琥珀色星，即使竖条被滚动遮住也能认出
            Rect nameRect = new(textX, rowRect.y + 4f, textWidth, NameHeight);
            string nameText = marked
                ? $"<color=#E6B34D>★</color> {pawn.LabelShortCap}"
                : pawn.LabelShortCap;
            QingUI.Label(nameRect, nameText, QingTheme.TextMain, GameFont.Small, TextAnchor.MiddleLeft);

            // 特性列表：高度占满剩余空间（等于预算出的换行高度），多行文本不再被裁切。
            // 用 TextDim 而不是原来的纯灰：深色卡底上更贴金属主题；特性名自带的富文本颜色优先级更高，
            // 不会被这里的基础色覆盖（这一点与信封窗口的米黄底相反，深底本来就更适合彩色标签）。
            Rect traitRect = new(textX, nameRect.yMax, textWidth, rowRect.height - NameHeight - 8f);
            QingUI.Label(traitRect, row.traitText, QingTheme.TextDim, GameFont.Tiny, TextAnchor.UpperLeft);

            // 整行点击：跳转定位并选中该角色（窗口保持打开，便于连续查看）
            // 注意放在按钮之后：按钮已消费自己的点击区域，这里用排除法避免误跳转
            if (!Mouse.IsOver(markRect) && Widgets.ButtonInvisible(rowRect))
            {
                CameraJumper.TryJumpAndSelect(pawn);
            }
        }

        /// <summary>
        /// 标记按钮（自绘小方牌）：未标记＝暗底灰星，已标记＝标记色底 + 亮星 + 同色描边。
        /// 点击后置脏，下一帧重建行数据（与原来 Widgets.ButtonText 版本行为一致）。
        /// </summary>
        private void DrawMarkButton(Rect rect, bool marked, Pawn pawn)
        {
            bool hover = Mouse.IsOver(rect);
            Color markColor = GameComponent_PawnMark.DefaultMarkColor;

            Color bg = marked
                ? QingUI.Alpha(markColor, hover ? 0.34f : 0.22f)
                : (hover ? QingTheme.PanelBgAlt : QingTheme.CardBg);
            Color border = marked
                ? QingUI.Alpha(markColor, 0.9f)
                : QingUI.Alpha(QingTheme.BorderDim, hover ? 0.8f : 0.4f);

            Widgets.DrawBoxSolidWithOutline(rect, bg, border, 1);

            QingUI.Label(rect, "★",
                marked ? markColor : (hover ? QingTheme.TextMain : QingTheme.TextMuted),
                GameFont.Tiny, TextAnchor.MiddleCenter);

            if (Widgets.ButtonInvisible(rect))
            {
                GameComponent_PawnMark markManager = GameComponent_PawnMark.Get();
                markManager?.Toggle(pawn);
                MarkDataDirty();
            }
        }

        /// <summary>
        /// 空状态（终端风格）：居中卡片 + 上下两道渐隐扫描线 + 静音灰字。
        /// 基类那版是原版灰纸风格，与本窗口的金属底不搭，这里自绘一版。
        /// </summary>
        private static void DrawConsoleEmptyState(Rect area, string text)
        {
            if (area.width < 60f || area.height < 60f)
            {
                return;
            }

            const float boxWidth = 300f;
            const float boxHeight = 56f;
            Rect box = new(area.center.x - boxWidth / 2f, area.center.y - boxHeight / 2f, boxWidth, boxHeight);

            Widgets.DrawBoxSolidWithOutline(box, QingTheme.CardBg,
                QingUI.Alpha(QingTheme.BorderDim, 0.55f), 1);
            QingUI.FadeLine(box.x + 12f, box.y + 9f, box.width - 24f,
                QingUI.Alpha(QingTheme.AccentCyan, 0.18f));
            QingUI.FadeLine(box.x + 12f, box.yMax - 10f, box.width - 24f,
                QingUI.Alpha(QingTheme.AccentCyan, 0.18f));

            QingUI.Label(box.ContractedBy(8f), text, QingTheme.TextMuted, GameFont.Small, TextAnchor.MiddleCenter);
        }
        /// <summary>
        /// 拼接角色的特性文本（使用 LabelCap，沿用项目已做的特性染色）。
        /// 复用窗口级 StringBuilder，避免每行每次刷新都分配新实例。
        /// </summary>
        private string BuildTraitText(Pawn pawn)
        {
            StringBuilder sb = textBuilder;
            sb.Clear();

            string prefix = "QING_TraitMonitorConsole_TraitsPrefix".Translate();
            sb.Append(prefix);

            List<Trait> traits = pawn?.story?.traits?.allTraits;

            if (traits == null || traits.Count == 0)
            {
                sb.Append("QING_TraitMonitorConsole_NoTraits".Translate());
                return sb.ToString();
            }

            bool first = true;
            for (int i = 0; i < traits.Count; i++)
            {
                Trait trait = traits[i];
                if (trait?.def == null)
                {
                    continue;
                }

                if (!first)
                {
                    sb.Append('，');
                }

                sb.Append(trait.LabelCap);
                first = false;
            }

            if (first)
            {
                // 所有特性都取不到标签（极少见），兜底给出「无」
                sb.Append("QING_TraitMonitorConsole_NoTraits".Translate());
            }

            return sb.ToString();
        }

        #endregion
    }
}
