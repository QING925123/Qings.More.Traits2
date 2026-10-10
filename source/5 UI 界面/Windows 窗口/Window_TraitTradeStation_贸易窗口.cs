using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 数据贸易通讯台 - 贸易窗口
    /// 货币类型从 QING_TradeCurrencyDef 读取，标签页从 QING_TradeTabDef 读取
    /// 兑换条目从 QING_TradeEntryDef 读取，全部由 XML 配置驱动
    /// 物品检测范围：全图储存区
    /// 交付方式：轨道运输仓投送（消息可跳转）
    /// 
    /// 继承自 Window_QingBase 轻量基类：
    /// - 构造函数默认值由基类统一处理（doCloseX/forcePause/draggable/resizeable/doCloseButton）
    /// - scrollPosition 字段由基类提供
    /// </summary>
    public class Window_TraitTradeStation : Window_QingBase
    {
        private string currentTab;

        /// <summary>缓存的货币定义列表（按order排序）</summary>
        private static List<QING_TradeCurrencyDef> cachedCurrencies;
        /// <summary>缓存的标签页定义列表</summary>
        private static List<QING_TradeTabDef> cachedTabs;
        /// <summary>缓存的货币库存数量（key=currency.order）</summary>
        private readonly Dictionary<int, int> currencyCounts = [];
        /// <summary>是否需要刷新库存</summary>
        private bool needRefreshCounts = true;

        /// <summary>本模组快捷键定义名（与 Patch_TraitTradeStationHotkey 保持一致）</summary>
        private const string HotkeyDefName = "QING_OpenTraitTradeStation";

        /// <summary>顶部头栏高度（标题 + 快捷键信息 + 编辑快捷键按钮）</summary>
        private const float HeaderHeight = 44f;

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
                currentTab = cachedTabs[0].tabKey;
        }

        public override Vector2 InitialSize => new(780f, 580f);

        /// <summary>刷新缓存的货币和标签页Def列表</summary>
        private static void RefreshCaches()
        {
            cachedCurrencies = [.. DefDatabase<QING_TradeCurrencyDef>.AllDefsListForReading.OrderBy(c => c.order)];
            cachedTabs = [.. DefDatabase<QING_TradeTabDef>.AllDefsListForReading];
        }

        public override void DoWindowContents(Rect inRect)
        {
            Map map = Find.CurrentMap;
            if (map == null)
            {
                Widgets.Label(inRect, "QING_TraitTradeStation_NoMap".Translate());
                return;
            }

            if (cachedTabs.Count == 0)
            {
                Widgets.Label(inRect, "QING_TraitTradeStation_NoData".Translate());
                return;
            }

            if (needRefreshCounts)
            {
                RefreshCurrencyCounts(map);
                needRefreshCounts = false;
            }

            // 顶部头栏：标题 + 快捷键信息 + 编辑快捷键按钮（与监视控制台保持一致）
            DrawHeader(new Rect(inRect.x, inRect.y, inRect.width, HeaderHeight));

            // 头栏以下为原内容区，整体下移
            Rect bodyRect = new(inRect.x, inRect.y + HeaderHeight + 4f, inRect.width,
                inRect.height - HeaderHeight - 4f);

            DrawResourceBar(bodyRect);

            Rect tabRect = new(bodyRect.x, bodyRect.y + 50f, bodyRect.width, 30f);
            DrawTabBar(tabRect);

            // 内容区高度 = 内容区可用高度 - 顶部偏移 - 底部预留（关闭按钮等）
            float contentTopOffset = tabRect.yMax - bodyRect.y;
            Rect contentRect = new(bodyRect.x, tabRect.yMax + 5f, bodyRect.width,
                bodyRect.height - contentTopOffset - 45f - 50f);
            DrawTradeContent(contentRect);
        }

        #region 顶部头栏与快捷键

        /// <summary>绘制顶部头栏：标题、快捷键显示、编辑快捷键按钮</summary>
        private void DrawHeader(Rect rect)
        {
            Widgets.DrawMenuSection(rect);

            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;
            try
            {
                // 标题
                Text.Font = GameFont.Medium;
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(new Rect(rect.x + 10f, rect.y + 2f, rect.width - 260f, 24f), WindowTitle);

                // 当前快捷键（走静态缓存，不再每帧查 DefDatabase）
                KeyBindingDef hotkey = GetHotkeyDef();
                string hotkeyText = hotkey != null && hotkey.MainKey != KeyCode.None ? hotkey.MainKeyLabel : "-";

                Text.Font = GameFont.Tiny;
                GUI.color = Color.gray;
                Widgets.Label(new Rect(rect.x + 12f, rect.y + 24f, rect.width - 260f, 18f),
                    "QING_TraitTradeStation_HotkeyLabel".Translate(hotkeyText));
                GUI.color = Color.white;
            }
            finally
            {
                Text.Font = prevFont;
                Text.Anchor = prevAnchor;
                GUI.color = Color.white;
            }

            // 编辑快捷键按钮 → 打开原版按键设置界面（右侧留出关闭按钮空间）
            Rect btnRect = new(rect.xMax - 250f, rect.y + 5f, 140f, 34f);
            if (Widgets.ButtonText(btnRect, "QING_TraitTradeStation_EditHotkey".Translate()))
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

        /// <summary>绘制顶部资源栏（动态显示所有配置的货币）</summary>
        private void DrawResourceBar(Rect rect)
        {
            Rect barRect = new(rect.x, rect.y, rect.width, 40f);
            Widgets.DrawMenuSection(barRect);
            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.MiddleLeft;

            float xOffset = barRect.x + 10f;
            foreach (QING_TradeCurrencyDef currency in cachedCurrencies)
            {
                if (currency.thingDef == null) continue;

                Rect iconRect = new(xOffset, barRect.y + 5f, 30f, 30f);
                Widgets.ThingIcon(iconRect, currency.thingDef);

                xOffset = iconRect.xMax + 5f;
                Rect labelRect = new(xOffset, barRect.y, 200f, 40f);
                Widgets.Label(labelRect, currency.label ?? currency.thingDef.LabelCap);

                xOffset = labelRect.xMax;
                Rect countRect = new(xOffset, barRect.y, 80f, 40f);
                int count = currencyCounts.TryGetValue(currency.order, out int c) ? c : 0;
                Widgets.Label(countRect, $"x {count}");

                xOffset = countRect.xMax + 20f;
            }

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        /// <summary>绘制标签页栏（从 QING_TradeTabDef 动态生成）</summary>
        private void DrawTabBar(Rect rect)
        {
            float tabWidth = rect.width / cachedTabs.Count;

            for (int i = 0; i < cachedTabs.Count; i++)
            {
                QING_TradeTabDef tabDef = cachedTabs[i];
                Rect tabButtonRect = new(rect.x + i * tabWidth, rect.y, tabWidth, rect.height);
                bool isActive = tabDef.tabKey == currentTab;

                if (isActive)
                {
                    Widgets.DrawBoxSolid(tabButtonRect, new Color(0.3f, 0.15f, 0.15f));
                }

                string displayLabel = tabDef.label ?? tabDef.tabKey;
                if (Widgets.ButtonText(tabButtonRect, displayLabel))
                {
                    currentTab = tabDef.tabKey;
                    scrollPosition = Vector2.zero;
                }

                if (isActive)
                {
                    Widgets.DrawBox(tabButtonRect, 1);
                }
            }
        }

        /// <summary>绘制交易内容列表</summary>
        private void DrawTradeContent(Rect rect)
        {
            List<QING_TradeEntryDef> currentItems = [.. DefDatabase<QING_TradeEntryDef>.AllDefsListForReading.Where(def => def.tab == currentTab)];

            Widgets.DrawMenuSection(rect);
            Rect innerRect = rect.ContractedBy(10f);

            float contentHeight = currentItems.Count * 60f;
            Rect scrollRect = new(0f, 0f, innerRect.width - 20f, Mathf.Max(contentHeight, innerRect.height));

            Widgets.BeginScrollView(innerRect, ref scrollPosition, scrollRect);
            Listing_Standard listing = new();
            listing.Begin(scrollRect);

            foreach (QING_TradeEntryDef entry in currentItems)
            {
                DrawTradeItem(listing, entry);
            }

            listing.End();
            Widgets.EndScrollView();
        }

        /// <summary>绘制单个兑换条目</summary>
        private void DrawTradeItem(Listing_Standard listing, QING_TradeEntryDef entry)
        {
            Rect itemRect = listing.GetRect(55f);
            listing.Gap(5f);
            Widgets.DrawMenuSection(itemRect);

            ThingDef def = entry.thingToReceive;
            if (def == null)
            {
                Widgets.Label(itemRect, $"Missing: {entry.defName}");
                return;
            }

            // 物品图标
            Rect iconRect = new(itemRect.x + 5f, itemRect.y + 5f, 45f, 45f);
            Widgets.ThingIcon(iconRect, def);

            // 物品名称
            Rect labelRect = new(iconRect.xMax + 10f, itemRect.y + 5f, 200f, 25f);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(labelRect, def.LabelCap);

            // 获得数量
            Rect countRect = new(iconRect.xMax + 10f, itemRect.y + 30f, 200f, 20f);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = Color.gray;
            Widgets.Label(countRect, $"x {entry.receiveCount}");
            GUI.color = Color.white;

            // 消耗显示区（右侧，动态遍历所有货币）
            float costX = itemRect.xMax - 300f;
            float costWidth = 145f;
            bool canAfford = true;
            int costLine = 0;

            foreach (QING_TradeCurrencyDef currency in cachedCurrencies)
            {
                int required = GetCurrencyCost(entry, currency.order);
                if (required <= 0) continue;

                int have = currencyCounts.TryGetValue(currency.order, out int h) ? h : 0;
                bool hasEnough = have >= required;
                if (!hasEnough) canAfford = false;

                Rect costRect = new(costX, itemRect.y + 5f + costLine * 22f, costWidth, 20f);
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleRight;
                GUI.color = hasEnough ? Color.white : Color.red;

                string currencyName = currency.label ?? (currency.thingDef?.LabelCap ?? "?");
                Widgets.Label(costRect, $"{currencyName}: {required}");

                costLine++;
            }
            GUI.color = Color.white;

            // 兑换按钮
            Rect buttonRect = new(itemRect.xMax - 140f, itemRect.y + 12f, 130f, 30f);
            if (canAfford)
            {
                if (Widgets.ButtonText(buttonRect, "QING_TraitTradeStation_Exchange".Translate()))
                {
                    TryExchange(entry);
                }
            }
            else
            {
                GUI.color = new Color(0.5f, 0.5f, 0.5f);
                Widgets.ButtonText(buttonRect, "QING_TraitTradeStation_NotEnough".Translate());
                GUI.color = Color.white;
            }

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        /// <summary>根据货币order从兑换条目获取对应消耗量</summary>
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
