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
    /// 三个标签页：殖民者（含囚犯/奴隶） / 敌人 / 访客。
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

        /// <summary>当前标签页：0=殖民者 1=敌人 2=访客</summary>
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
            base.PostClose();
            confirmClearMarks = false;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Map map = Find.CurrentMap;
            if (map == null)
            {
                DrawEmptyState(inRect, "QING_TraitMonitorConsole_NoMap".Translate());
                return;
            }

            // 确保当前地图上有头顶标记绘制组件。
            // 必须每次都检查而不是只做一次：玩家在窗口开着的时候切换地图，
            // 新地图上还没有这个组件，标记就会「看不到图标」——这正是最容易被漏掉的一类 bug。
            PawnMarkVisualDrawer.GetOrCreate(map);

            // 顶部：标题 + 快捷键信息 + 编辑快捷键按钮
            DrawHeader(inRect);

            // 标签栏
            Rect tabRect = new(inRect.x, inRect.y + 58f, inRect.width, 30f);
            DrawTabBar(tabRect);

            // 筛选栏
            Rect filterRect = new(inRect.x, tabRect.yMax + 4f, inRect.width, FilterBarHeight);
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
            Rect listRect = new(inRect.x, contentTop, inRect.width, contentHeight);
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

            const float BannerHeight = 26f;
            Rect bannerRect = new(inRect.x, contentTop, inRect.width, BannerHeight);
            Widgets.DrawBoxSolid(bannerRect, new Color(0.42f, 0.12f, 0.12f));

            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;
            try
            {
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(new Rect(bannerRect.x + 8f, bannerRect.y, bannerRect.width - 16f, BannerHeight),
                    destroyed
                        ? "QING_TraitMonitorConsole_SignalLost".Translate()
                        : "QING_TraitMonitorConsole_NoPowerBanner".Translate());
            }
            finally
            {
                Text.Font = prevFont;
                Text.Anchor = prevAnchor;
            }

            contentTop += BannerHeight + 4f;
            contentHeight -= BannerHeight + 4f;
            return contentTop;
        }

        #endregion

        #region 顶部标题与快捷键

        /// <summary>绘制顶部标题栏：标题、快捷键显示、编辑快捷键按钮</summary>
        private void DrawHeader(Rect inRect)
        {
            Rect headerRect = new(inRect.x, inRect.y, inRect.width, 52f);
            Widgets.DrawMenuSection(headerRect);

            GameComponent_PawnMark markManager = GameComponent_PawnMark.Get();
            int markCount = markManager?.Count ?? 0;

            // 标题（附带标记数量，便于一眼确认标记规模）
            string title = markCount > 0
                ? $"{WindowTitle}  {"QING_TraitMonitorConsole_MarkCount".Translate(markCount)}"
                : WindowTitle;

            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;
            try
            {
                Text.Font = GameFont.Medium;
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(new Rect(headerRect.x + 10f, headerRect.y + 2f, headerRect.width - 300f, 26f), title);

                // 当前快捷键（走静态缓存，不再每帧查 DefDatabase）
                KeyBindingDef hotkey = GetHotkeyDef();
                string hotkeyText = hotkey != null && hotkey.MainKey != KeyCode.None ? hotkey.MainKeyLabel : "-";

                Text.Font = GameFont.Tiny;
                GUI.color = Color.gray;
                Widgets.Label(new Rect(headerRect.x + 12f, headerRect.y + 28f, headerRect.width - 300f, 20f),
                    "QING_TraitMonitorConsole_HotkeyLabel".Translate(hotkeyText));
                GUI.color = Color.white;
            }
            finally
            {
                Text.Font = prevFont;
                Text.Anchor = prevAnchor;
                GUI.color = Color.white;
            }

            // 清空标记按钮：有标记时才显示，且需要二次确认
            float buttonX = headerRect.xMax - 290f;
            if (markCount > 0)
            {
                Rect clearRect = new(buttonX, headerRect.y + 9f, 96f, 34f);
                string clearLabel = confirmClearMarks
                    ? "QING_TraitMonitorConsole_ClearMarksConfirm".Translate()
                    : "QING_TraitMonitorConsole_ClearMarks".Translate();

                if (confirmClearMarks ? DrawDangerButton(clearRect, clearLabel) : Widgets.ButtonText(clearRect, clearLabel))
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
            Rect btnRect = new(buttonX, headerRect.y + 9f, 180f, 34f);
            if (Widgets.ButtonText(btnRect, "QING_TraitMonitorConsole_EditHotkey".Translate()))
            {
                OpenHotkeyEditor();
            }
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

        /// <summary>绘制三个标签按钮</summary>
        private void DrawTabBar(Rect rect)
        {
            string[] labels =
            [
                "QING_TraitMonitorConsole_Tab_Colonists".Translate(),
                "QING_TraitMonitorConsole_Tab_Enemies".Translate(),
                "QING_TraitMonitorConsole_Tab_Visitors".Translate()
            ];

            float tabWidth = rect.width / labels.Length;
            for (int i = 0; i < labels.Length; i++)
            {
                Rect tabRect = new(rect.x + i * tabWidth, rect.y, tabWidth, rect.height);

                if (i == currentTab)
                {
                    Widgets.DrawBoxSolid(tabRect, new Color(0.3f, 0.15f, 0.15f));
                }

                if (Widgets.ButtonText(tabRect, labels[i]) && i != currentTab)
                {
                    currentTab = i;
                    scrollPosition = Vector2.zero;
                    MarkDataDirty(); // 切页立即重扫，不再靠「负帧号」触发
                }

                if (i == currentTab)
                {
                    Widgets.DrawBox(tabRect, 1);
                }
            }
        }

        #endregion

        #region 筛选栏

        /// <summary>
        /// 绘制筛选栏：稀有度分级 / 仅标记 / 排序 / 搜索。
        /// 任一控件状态变化都把数据标脏，下一帧立刻重建列表。
        /// </summary>
        private void DrawFilterBar(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            Rect inner = rect.ContractedBy(4f);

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

                if (Widgets.ButtonText(new Rect(x, inner.y, 64f, btnHeight), sortLabel))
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
                string prevSearch = searchText;
                searchText = Widgets.TextField(searchRect, searchText ?? string.Empty);
                if (!string.Equals(searchText, prevSearch, StringComparison.Ordinal))
                {
                    MarkDataDirty();
                }

                // 占位提示：搜索为空时显示，纯视觉提示不参与命中
                if (string.IsNullOrEmpty(searchText))
                {
                    TextAnchor prevAnchor = Text.Anchor;
                    Text.Anchor = TextAnchor.MiddleLeft;
                    GUI.color = new Color(0.55f, 0.55f, 0.6f);
                    Widgets.Label(new Rect(searchRect.x + 4f, searchRect.y, searchRect.width - 4f, searchRect.height),
                        "QING_TraitMonitorConsole_SearchPlaceholder".Translate());
                    GUI.color = prevColor;
                    Text.Anchor = prevAnchor;
                }
            }
            finally
            {
                Text.Font = prevFont;
                GUI.color = prevColor;
            }
        }

        /// <summary>绘制一个筛选开关按钮：激活时用主题色填充，未激活时用暗灰</summary>
        private static bool DrawFilterToggle(Rect rect, string label, bool active, Color activeColor)
        {
            Color prevColor = GUI.color;
            try
            {
                GUI.color = active ? activeColor : new Color(0.32f, 0.3f, 0.36f);
                bool clicked = Widgets.ButtonText(rect, label);
                GUI.color = Color.white;
                return clicked;
            }
            finally
            {
                GUI.color = prevColor;
            }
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
            Widgets.DrawMenuSection(rect);
            Rect inner = rect.ContractedBy(6f);

            if (cachedRows.Count == 0)
            {
                // 区分「本来就没目标」与「被筛选条件筛空了」，避免玩家误以为是 bug
                bool filtered = onlyMarked || rarityFilter != RarityFilterAll || !string.IsNullOrEmpty(searchText);
                DrawEmptyState(inner, filtered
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

            Widgets.BeginScrollView(inner, ref scrollPosition, viewRect);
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
                Widgets.EndScrollView();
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

            if (Mouse.IsOver(rowRect))
            {
                Widgets.DrawHighlight(rowRect);
            }

            // 已标记行：左侧竖条 + 底色，和筛选栏的 ★ 呼应
            if (marked)
            {
                Widgets.DrawBoxSolid(new Rect(rowRect.x, rowRect.y, 3f, rowRect.height), GameComponent_PawnMark.DefaultMarkColor);
            }

            // ── ⭐ 标记按钮 ──
            Rect markRect = new(rowRect.xMax - MarkButtonSize - 2f, rowRect.y + 4f, MarkButtonSize, MarkButtonSize);
            Color prevColor = GUI.color;
            try
            {
                GUI.color = marked ? GameComponent_PawnMark.DefaultMarkColor : new Color(0.4f, 0.4f, 0.45f);
                if (Widgets.ButtonText(markRect, "★"))
                {
                    markManager?.Toggle(pawn);
                    MarkDataDirty();
                }

                GUI.color = prevColor;
            }
            finally
            {
                GUI.color = prevColor;
            }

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
                    Rect rarityRect = new(markRect.x - RarityTagWidth - 4f, rowRect.y + 6f, RarityTagWidth, NameHeight - 4f);
                    TextAnchor prevAnchor = Text.Anchor;
                    GameFont prevFont = Text.Font;
                    try
                    {
                        Text.Font = GameFont.Tiny;
                        Text.Anchor = TextAnchor.MiddleCenter;
                        GUI.color = rarityDef.GetColor();
                        Widgets.Label(rarityRect, rarityDef.label ?? row.rarity.ToString());
                        GUI.color = prevColor;
                    }
                    finally
                    {
                        GUI.color = prevColor;
                        Text.Anchor = prevAnchor;
                        Text.Font = prevFont;
                    }
                }
            }

            // 头像：复用原版殖民者头像逻辑（PortraitsCache，自带缓存）
            Rect portraitRect = new(rowRect.x + 5f, rowRect.y + 5f, PortraitSize, PortraitSize);
            GUI.DrawTexture(portraitRect, PortraitsCache.Get(pawn, new Vector2(PortraitSize, PortraitSize), Rot4.South));

            float textX = portraitRect.xMax + 10f;
            float textWidth = row.rarity != TraitRaritySystem.RarityType.Unset
                ? rowRect.width - PortraitSize - 25f - MarkButtonSize - RarityTagWidth - 6f
                : rowRect.width - PortraitSize - 25f - MarkButtonSize;

            TextAnchor prevTextAnchor = Text.Anchor;
            GameFont prevTextFont = Text.Font;
            try
            {
                // 姓名（单行）：已标记的在名字前加星，即使竖条被滚动遮住也能认出
                Rect nameRect = new(textX, rowRect.y + 4f, textWidth, NameHeight);
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(nameRect, marked ? $"★ {pawn.LabelShortCap}" : pawn.LabelShortCap);

                // 特性列表：高度占满剩余空间（等于预算出的换行高度），多行文本不再被裁切
                Rect traitRect = new(textX, nameRect.yMax, textWidth, rowRect.height - NameHeight - 8f);
                Text.Font = GameFont.Tiny;
                GUI.color = Color.gray;
                Widgets.Label(traitRect, row.traitText);
            }
            finally
            {
                GUI.color = prevColor;
                Text.Font = prevTextFont;
                Text.Anchor = prevTextAnchor;
            }

            // 整行点击：跳转定位并选中该角色（窗口保持打开，便于连续查看）
            // 注意放在按钮之后：按钮已消费自己的点击区域，这里用排除法避免误跳转
            if (!Mouse.IsOver(markRect) && Widgets.ButtonInvisible(rowRect))
            {
                CameraJumper.TryJumpAndSelect(pawn);
            }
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
