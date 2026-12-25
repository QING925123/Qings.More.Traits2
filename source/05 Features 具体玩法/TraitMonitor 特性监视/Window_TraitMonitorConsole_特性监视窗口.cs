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
    public partial class Window_TraitMonitorConsole : Window_QingBase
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
    }
}
