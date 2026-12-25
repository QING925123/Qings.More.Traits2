using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 数据贸易通讯台 - 贸易窗口（未来金属风格皮肤版）
    ///
    /// 视觉层全部走工程自带的 QingUI 皮肤栈（QingTheme / QingUI / QingUIControls /
    /// QingUITabs / QingUIScroll），不再使用原版的 Widgets.DrawMenuSection 灰纸与
    /// Widgets.ButtonText 斜面纸片按钮：
    ///   · 面板底层 = PanelTech.png 九宫格（深蓝黑底 + 45° 切角 + 内侧受光高光）
    ///   · 强调色   = AccentCyan（青色科技蓝）；贵重数值用 AccentAmber（金）
    ///   · 标签栏   = 分段控制器形态（QingUITabs），选中态底部青条
    ///   · 条目     = RowCard 卡片（悬停转青底 + 左侧 2px 青竖条）
    ///   · 滚动     = QingUIScroll 指数插值平滑滚动
    ///
    /// 业务逻辑保持原样，一行未改：
    ///   货币统计 / 消耗扣除 / 轨道运输仓投送 / 消息位置跳转 / 快捷键编辑器。
    ///
    /// 货币类型从 QING_TradeCurrencyDef 读取，标签页从 QING_TradeTabDef 读取，
    /// 兑换条目从 QING_TradeEntryDef 读取，全部由 XML 配置驱动。
    /// 物品检测范围：全图储存区。
    ///
    /// 继承自 Window_QingBase 轻量基类：
    ///   - 构造函数默认值由基类统一处理（doCloseX/forcePause/draggable/resizeable/doCloseButton）
    ///   - scrollPosition 字段由基类提供
    /// </summary>
    public class Window_TraitTradeStation : Window_QingBase
    {
        private string currentTab;

        /// <summary>当前选中标签索引（与 currentTab 同步；QingUITabs.Draw 需要索引而非 key）</summary>
        private int currentTabIndex;

        /// <summary>缓存的货币定义列表（按 order 排序）</summary>
        private static List<QING_TradeCurrencyDef> cachedCurrencies;

        /// <summary>缓存的标签页定义列表</summary>
        private static List<QING_TradeTabDef> cachedTabs;

        /// <summary>
        /// 缓存的标签栏文本列表。
        ///
        /// 为什么要单独缓存：QingUITabs.Draw 的签名要求每帧传入 IList&lt;string&gt;，
        /// 若在 DrawTabBar 里现构造，每帧都会 new 一个 List&lt;string&gt; 触发 GC。
        /// 标签文本来自 Def（运行期不变），因此在 RefreshCaches 时构造一次即可。
        /// </summary>
        private static List<string> cachedTabLabels;

        /// <summary>缓存的货币库存数量（key = currency.order）</summary>
        private readonly Dictionary<int, int> currencyCounts = [];

        /// <summary>是否需要刷新库存</summary>
        private bool needRefreshCounts = true;

        /// <summary>本模组快捷键定义名（与 Patch_TraitTradeStationHotkey 保持一致）</summary>
        private const string HotkeyDefName = "QING_OpenTraitTradeStation";

        /// <summary>顶部头栏高度（标题 + 快捷键信息 + 编辑快捷键按钮）</summary>
        private const float HeaderHeight = 48f;

        /// <summary>顶部资源栏高度（货币图标 30 + 上下留白）</summary>
        private const float ResourceBarHeight = 44f;

        /// <summary>单个兑换条目卡片的高度（图标 40 + 上下呼吸）</summary>
        private const float TradeItemHeight = 62f;

        /// <summary>标签栏标识：仅用于区分悬停音效状态，同一窗口内唯一即可</summary>
        private const int TabBarId = 0x7A31;

        /// <summary>内容区滚动视图标识：切页时要按此 id 重置平滑滚动目标</summary>
        private const int ScrollIdContent = 0x7A32;

        /// <summary>快捷键定义缓存（惰性解析，避免每帧查 DefDatabase）</summary>
        private static KeyBindingDef cachedHotkeyDef;

        /// <summary>是否已经尝试解析过快捷键定义</summary>
        private static bool hotkeyDefResolved;

        /// <summary>窗口标题（用于顶部头栏显示）</summary>
        public override string WindowTitle => "QING_TraitTradeStation_Title".Translate();

        public Window_TraitTradeStation()
        {
            absorbInputAroundWindow = true;

            RefreshCaches();
            if (cachedTabs.Count > 0)
            {
                currentTabIndex = 0;
                currentTab = cachedTabs[0].tabKey;
            }
        }

        public override Vector2 InitialSize => new(780f, 580f);

        /// <summary>刷新缓存的货币、标签页 Def 列表与标签栏文本</summary>
        private static void RefreshCaches()
        {
            cachedCurrencies = [.. DefDatabase<QING_TradeCurrencyDef>.AllDefsListForReading.OrderBy(c => c.order)];
            cachedTabs = [.. DefDatabase<QING_TradeTabDef>.AllDefsListForReading];

            // 标签文本一次性缓存，避免每帧分配（详见字段注释）
            cachedTabLabels = new List<string>(cachedTabs.Count);
            for (int i = 0; i < cachedTabs.Count; i++)
            {
                cachedTabLabels.Add(cachedTabs[i].label ?? cachedTabs[i].tabKey);
            }
        }

        public override void DoWindowContents(Rect inRect)
        {
            Map map = Find.CurrentMap;
            if (map == null)
            {
                QingUI.Label(inRect, "QING_TraitTradeStation_NoMap".Translate(),
                    QingTheme.TextMuted, GameFont.Small, TextAnchor.MiddleCenter);
                return;
            }

            if (cachedTabs.Count == 0)
            {
                QingUI.Label(inRect, "QING_TraitTradeStation_NoData".Translate(),
                    QingTheme.TextMuted, GameFont.Small, TextAnchor.MiddleCenter);
                return;
            }

            if (needRefreshCounts)
            {
                RefreshCurrencyCounts(map);
                needRefreshCounts = false;
            }

            // 顶部头栏：标题 + 快捷键信息 + 编辑快捷键按钮
            DrawHeader(new Rect(inRect.x, inRect.y, inRect.width, HeaderHeight));

            // 头栏以下为内容区，整体下移
            Rect bodyRect = new(inRect.x, inRect.y + HeaderHeight + QingTheme.GapS, inRect.width,
                inRect.height - HeaderHeight - QingTheme.GapS);

            DrawResourceBar(bodyRect);

            Rect tabRect = new(bodyRect.x, bodyRect.y + ResourceBarHeight + QingTheme.GapS,
                bodyRect.width, QingUITabs.Height);
            DrawTabBar(tabRect);

            // 内容区高度 = 内容区可用高度 - 顶部偏移 - 底部预留（原版关闭按钮 + 呼吸空间）
            float contentTopOffset = tabRect.yMax - bodyRect.y;
            float contentHeight = Mathf.Max(80f,
                bodyRect.height - contentTopOffset - QingTheme.GapM - 45f - 50f);
            Rect contentRect = new(bodyRect.x, tabRect.yMax + QingTheme.GapM, bodyRect.width, contentHeight);
            DrawTradeContent(contentRect);
        }

        #region 顶部头栏与快捷键

        /// <summary>
        /// 绘制顶部头栏：金属面板 + 青竖条 + 标题 + 快捷键提示 + 编辑快捷键按钮。
        ///
        /// 与旧实现的三点区别：
        ///   1. Widgets.DrawMenuSection（原版灰纸）→ QingUI.Panel（PanelTech 九宫格切角）
        ///   2. 手工保存/还原 Text.Font + Text.Anchor + GUI.color（try/finally）
        ///      → 全部走 QingUI.Label 与 using 作用域，提前 return 也不会串色
        ///   3. 底部整条实线 → QingUI.FadeLine 的三段渐隐「光刃」
        /// </summary>
        private void DrawHeader(Rect rect)
        {
            QingUI.Panel(rect);

            // 标题左侧 3px 青色竖条：与区块标题（QingUI.SectionHeader）同一套视觉语言
            float barH = rect.height - 12f;
            if (barH > 0f)
            {
                Widgets.DrawBoxSolid(
                    new Rect(rect.x + QingTheme.GapL, rect.y + 6f, QingTheme.AccentBarW, barH),
                    QingTheme.AccentCyan);
            }

            float textX = rect.x + QingTheme.GapL + QingTheme.AccentBarW + QingTheme.GapM;
            float textW = Mathf.Max(0f, rect.width - 300f);

            // 标题（Medium 字号，主文字色）
            QingUI.Label(new Rect(textX, rect.y + 4f, textW, 24f),
                WindowTitle, QingTheme.TextMain, GameFont.Medium, TextAnchor.MiddleLeft);

            // 当前快捷键（走静态缓存，不再每帧查 DefDatabase）
            KeyBindingDef hotkey = GetHotkeyDef();
            string hotkeyText = hotkey != null && hotkey.MainKey != KeyCode.None ? hotkey.MainKeyLabel : "-";

            QingUI.Label(new Rect(textX, rect.y + 26f, textW, 18f),
                "QING_TraitTradeStation_HotkeyLabel".Translate(hotkeyText),
                QingTheme.TextMuted, GameFont.Tiny, TextAnchor.MiddleLeft);

            // 底部分隔光刃（三段渐隐，绕开 1.7 没有渐变贴图也能出「数据流」观感）
            QingUI.FadeLine(rect.x + QingTheme.GapL, rect.yMax - 2f,
                Mathf.Max(0f, rect.width - QingTheme.GapL * 2f), QingUI.Alpha(QingTheme.AccentCyan, 0.45f));

            // 编辑快捷键按钮 → 打开原版按键设置界面（右侧留出关闭按钮空间）
            Rect btnRect = new(rect.xMax - 250f, rect.y + (rect.height - QingTheme.RowH) * 0.5f,
                140f, QingTheme.RowH);
            if (QingUIControls.Button(btnRect, "QING_TraitTradeStation_EditHotkey".Translate()))
            {
                OpenHotkeyEditor();
            }
        }

        /// <summary>取快捷键定义（静态缓存），失败返回 null 而非抛异常</summary>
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

        /// <summary>刷新所有货币的库存数量</summary>
        private void RefreshCurrencyCounts(Map map)
        {
            currencyCounts.Clear();
            foreach (QING_TradeCurrencyDef currency in cachedCurrencies)
            {
                if (currency.thingDef != null)
                {
                    currencyCounts[currency.order] = CountItemsOnMap(map, currency.thingDef);
                }
                else
                {
                    currencyCounts[currency.order] = 0;
                }
            }
        }

        /// <summary>统计地图上指定物品在储存区中的总数量</summary>
        private int CountItemsOnMap(Map map, ThingDef def)
        {
            if (def == null || map == null) return 0;
            List<Thing> things = map.listerThings.ThingsOfDef(def);
            if (things == null) return 0;
            int count = 0;
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i].IsInAnyStorage())
                {
                    count += things[i].stackCount;
                }
            }
            return count;
        }

        /// <summary>
        /// 绘制顶部资源栏（动态显示所有配置的货币）。
        ///
        /// 皮肤要点：
        ///   · 小面板关掉四角角标（corners:false）——省 8 次 DrawTexture，且矮面板上角标会糊
        ///   · 货币名用次级文字色，数量用 AccentAmber 金色（「贵重物资」语义）
        ///   · 货币之间插 1px 半透明青竖线做分隔（QingUI.Divider 只能画横线，竖线手画）
        /// </summary>
        private void DrawResourceBar(Rect rect)
        {
            Rect barRect = new(rect.x, rect.y, rect.width, ResourceBarHeight);
            QingUI.Panel(barRect, corners: false);

            float xOffset = barRect.x + QingTheme.GapL;
            bool firstCurrency = true;

            foreach (QING_TradeCurrencyDef currency in cachedCurrencies)
            {
                if (currency.thingDef == null) continue;

                // 货币之间的竖直分隔线
                if (!firstCurrency)
                {
                    Widgets.DrawBoxSolid(
                        new Rect(xOffset - QingTheme.GapM, barRect.y + 8f, 1f, barRect.height - 16f),
                        QingUI.Alpha(QingTheme.AccentCyan, 0.16f));
                }
                firstCurrency = false;

                // 货币图标（沿用原版图标渲染，不自绘）
                Rect iconRect = new(xOffset, barRect.y + (barRect.height - 30f) * 0.5f, 30f, 30f);
                Widgets.ThingIcon(iconRect, currency.thingDef);

                // 货币名
                Rect labelRect = new(iconRect.xMax + QingTheme.GapM, barRect.y, 150f, barRect.height);
                QingUI.Label(labelRect, currency.label ?? currency.thingDef.LabelCap,
                    QingTheme.TextDim, GameFont.Small, TextAnchor.MiddleLeft);

                // 库存数量（金色强调）
                int count = currencyCounts.TryGetValue(currency.order, out int c) ? c : 0;
                Rect countRect = new(labelRect.xMax, barRect.y, 90f, barRect.height);
                QingUI.Label(countRect, $"x {count}",
                    QingTheme.AccentAmber, GameFont.Medium, TextAnchor.MiddleLeft);

                xOffset = countRect.xMax + QingTheme.GapXL;
            }
        }

        /// <summary>
        /// 绘制标签页栏（从 QING_TradeTabDef 动态生成）。
        ///
        /// 整段交给 QingUITabs：等宽分段控制器 + 选中态底部青条 + 顶部内高光，
        /// 替换掉原来「Widgets.ButtonText + 硬编码暗红底色 new Color(0.3f,0.15f,0.15f)」的做法。
        /// </summary>
        private void DrawTabBar(Rect rect)
        {
            if (cachedTabLabels == null || cachedTabLabels.Count == 0) return;

            int clicked = QingUITabs.Draw(rect, cachedTabLabels, currentTabIndex, TabBarId);
            if (clicked < 0 || clicked >= cachedTabs.Count || clicked == currentTabIndex) return;

            // 切页：同步索引与 key，并把滚动位置（含平滑滚动的目标值）一并归零
            currentTabIndex = clicked;
            currentTab = cachedTabs[clicked].tabKey;
            scrollPosition = Vector2.zero;
            QingUIScroll.Reset(ScrollIdContent);
        }

        /// <summary>
        /// 绘制交易内容列表。
        ///
        /// 与旧实现的两点关键差异：
        ///   1. 不再使用 Listing_Standard —— 它按原版行距排版，与自绘卡片的高度/间隙
        ///      不一致，会让卡片间距忽大忽小。改为手工 y 游标，排版完全确定。
        ///   2. Widgets.BeginScrollView → QingUIScroll，滚轮带指数插值惯性；
        ///      切页时通过 QingUIScroll.Reset 把目标值一起清掉，否则会从旧位置滑过来。
        /// </summary>
        private void DrawTradeContent(Rect rect)
        {
            List<QING_TradeEntryDef> currentItems =
                [.. DefDatabase<QING_TradeEntryDef>.AllDefsListForReading.Where(def => def.tab == currentTab)];

            QingUI.Panel(rect);

            if (currentItems.Count == 0)
            {
                QingUI.Label(rect, "QING_TraitTradeStation_NoData".Translate(),
                    QingTheme.TextMuted, GameFont.Small, TextAnchor.MiddleCenter);
                return;
            }

            Rect innerRect = rect.ContractedBy(QingTheme.PanelPadX + 2f, QingTheme.PanelPadY + 2f);

            // 内容总高与卡片排版严格一致：每张卡片 + 一个间隙（最后一格间隙留在底部无妨）
            float contentHeight = currentItems.Count * (TradeItemHeight + QingTheme.GapS);
            Rect viewRect = new(0f, 0f, Mathf.Max(0f, innerRect.width - QingTheme.ScrollbarW),
                Mathf.Max(contentHeight, innerRect.height));

            QingUIScroll.Begin(innerRect, ref scrollPosition, viewRect, ScrollIdContent);

            float y = 0f;
            for (int i = 0; i < currentItems.Count; i++)
            {
                DrawTradeItem(new Rect(0f, y, viewRect.width, TradeItemHeight), currentItems[i]);
                y += TradeItemHeight + QingTheme.GapS;
            }

            QingUIScroll.End();
        }

        /// <summary>
        /// 绘制单个兑换条目卡片。
        ///
        /// 皮肤要点：
        ///   · QingUI.RowCard：深底卡片，悬停转青底 + 左侧 2px 青竖条
        ///   · 物品名主文字色，获得数量金色（AccentAmber）
        ///   · 消耗项：库存够 → 次级文字色；不够 → Danger 红（替掉原来的 Color.red 裸改 GUI.color）
        ///   · 兑换按钮：够 → QingUIControls.Button(primary)；不够 → 画静态禁用块
        ///     （禁用态刻意不调用 Button：自绘按钮没有「禁用」参数，包一层 if 之外
        ///       再调用它仍会吃掉点击并播放悬停反馈，所以直接画一块不可交互的方框最干净）
        /// </summary>
        private void DrawTradeItem(Rect itemRect, QING_TradeEntryDef entry)
        {
            QingUI.RowCard(itemRect);

            ThingDef def = entry.thingToReceive;
            if (def == null)
            {
                QingUI.Label(itemRect.ContractedBy(QingTheme.GapM), $"Missing: {entry.defName}",
                    QingTheme.Danger, GameFont.Small, TextAnchor.MiddleLeft);
                return;
            }

            // 物品图标（40×40，垂直居中）
            Rect iconRect = new(itemRect.x + QingTheme.GapM,
                itemRect.y + (itemRect.height - 40f) * 0.5f, 40f, 40f);
            Widgets.ThingIcon(iconRect, def);

            // 物品名称
            Rect labelRect = new(iconRect.xMax + QingTheme.GapM, itemRect.y + 8f, 180f, 22f);
            QingUI.Label(labelRect, def.LabelCap, QingTheme.TextMain, GameFont.Small, TextAnchor.MiddleLeft);

            // 获得数量（金色）
            Rect countRect = new(iconRect.xMax + QingTheme.GapM, itemRect.y + 30f, 180f, 18f);
            QingUI.Label(countRect, $"x {entry.receiveCount}",
                QingTheme.AccentAmber, GameFont.Tiny, TextAnchor.MiddleLeft);

            // 消耗显示区（右侧，动态遍历所有货币）
            float costX = itemRect.xMax - 300f;
            const float costWidth = 145f;
            bool canAfford = true;
            int costLine = 0;

            foreach (QING_TradeCurrencyDef currency in cachedCurrencies)
            {
                int required = GetCurrencyCost(entry, currency.order);
                if (required <= 0) continue;

                int have = currencyCounts.TryGetValue(currency.order, out int h) ? h : 0;
                bool hasEnough = have >= required;
                if (!hasEnough) canAfford = false;

                Rect costRect = new(costX, itemRect.y + 8f + costLine * 22f, costWidth, 20f);
                string currencyName = currency.label ?? (currency.thingDef?.LabelCap ?? "?");
                QingUI.Label(costRect, $"{currencyName}: {required}",
                    hasEnough ? QingTheme.TextDim : QingTheme.Danger,
                    GameFont.Tiny, TextAnchor.MiddleRight);

                costLine++;
            }

            // 兑换按钮
            Rect buttonRect = new(itemRect.xMax - 140f,
                itemRect.y + (itemRect.height - QingTheme.RowH) * 0.5f, 130f, QingTheme.RowH);

            if (canAfford)
            {
                if (QingUIControls.Button(buttonRect, "QING_TraitTradeStation_Exchange".Translate(), primary: true))
                {
                    TryExchange(entry);
                }
            }
            else
            {
                // 禁用态：静态方框，不响应任何鼠标事件
                Widgets.DrawBoxSolid(buttonRect, QingTheme.CardBg);
                using (QingUI.WithColor(QingTheme.BorderDim))
                {
                    Widgets.DrawBox(buttonRect, 1, null);
                }
                QingUI.Label(buttonRect, "QING_TraitTradeStation_NotEnough".Translate(),
                    QingTheme.TextMuted, GameFont.Small, TextAnchor.MiddleCenter);
            }
        }

        /// <summary>根据货币 order 从兑换条目获取对应消耗量</summary>
        private static int GetCurrencyCost(QING_TradeEntryDef entry, int order)
        {
            if (order == 0) return entry.traitDataCost;
            if (order == 1) return entry.advancedDataCost;
            return 0;
        }

        /// <summary>执行兑换操作（消耗储存区货币 → 轨道运输仓投送物品，消息可跳转到投送点）</summary>
        private void TryExchange(QING_TradeEntryDef entry)
        {
            Map map = Find.CurrentMap;
            if (map == null) return;

            ThingDef def = entry.thingToReceive;
            if (def == null) return;

            // 重新刷新库存，确保数据准确
            RefreshCurrencyCounts(map);

            // 检查所有货币是否充足
            foreach (QING_TradeCurrencyDef currency in cachedCurrencies)
            {
                int required = GetCurrencyCost(entry, currency.order);
                if (required <= 0) continue;
                int have = currencyCounts.TryGetValue(currency.order, out int h) ? h : 0;
                if (have < required) return;
            }

            // 消耗储存区中的货币
            foreach (QING_TradeCurrencyDef currency in cachedCurrencies)
            {
                int required = GetCurrencyCost(entry, currency.order);
                if (required > 0)
                {
                    ConsumeItemsOnMap(map, currency.thingDef, required);
                }
            }

            // 生成兑换物品
            Thing thing = ThingMaker.MakeThing(def);
            thing.stackCount = entry.receiveCount;

            IntVec3 dropSpot = DropCellFinder.TradeDropSpot(map);
            if (dropSpot == IntVec3.Invalid)
            {
                dropSpot = map.Center;
            }

            // 使用轨道运输仓投送（带着陆特效）
            ActiveTransporterInfo transporterInfo = new();
            transporterInfo.innerContainer.TryAdd(thing, entry.receiveCount);
            transporterInfo.openDelay = 120;
            transporterInfo.leaveSlag = false;
            transporterInfo.despawnPodBeforeSpawningThing = true;
            transporterInfo.spawnWipeMode = WipeMode.Vanish;
            DropPodUtility.MakeDropPodAt(dropSpot, map, transporterInfo, null);

            // 带位置跳转的成功消息
            Messages.Message(
                "QING_TraitTradeStation_ExchangeSuccess".Translate(def.LabelCap, entry.receiveCount),
                new TargetInfo(dropSpot, map),
                MessageTypeDefOf.PositiveEvent
            );

            // 标记需要刷新库存显示
            needRefreshCounts = true;
        }

        /// <summary>从地图储存区消耗指定数量的物品</summary>
        private void ConsumeItemsOnMap(Map map, ThingDef def, int amount)
        {
            if (def == null || map == null || amount <= 0) return;

            List<Thing> things = map.listerThings.ThingsOfDef(def);
            if (things == null) return;

            int remaining = amount;
            for (int i = 0; i < things.Count && remaining > 0; i++)
            {
                Thing thing = things[i];
                if (!thing.IsInAnyStorage()) continue;

                int toRemove = Mathf.Min(remaining, thing.stackCount);
                thing.SplitOff(toRemove).Destroy(DestroyMode.Vanish);
                remaining -= toRemove;
            }
        }
    }
}
