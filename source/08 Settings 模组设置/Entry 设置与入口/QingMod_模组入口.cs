using System.Collections.Generic;
using UnityEngine;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>模组启动、设置加载与保存入口。字段集中声明以保持初始化顺序，页面绘制与切换见导航分部。</summary>
    [StaticConstructorOnStartup]
    public partial class Qing_Mod : Mod
    {
        public static Qing_ModSettings Settings;

        // 窗口状态与懒加载纹理按原顺序声明。各页面共享同一组字段，不另存副本。
        // 自定义纹理 (懒加载，防止非主线程加载报错)
        private static Texture2D _texCheckboxOn;
        private static Texture2D TexCheckboxOn => _texCheckboxOn ??= ContentFinder<Texture2D>.Get("UI/Settings/CheckboxOn");

        private static Texture2D _texCheckboxOff;
        private static Texture2D TexCheckboxOff => _texCheckboxOff ??= ContentFinder<Texture2D>.Get("UI/Settings/CheckboxOff");

        private static Texture2D _texCheckboxPartial;
        private static Texture2D TexCheckboxPartial => _texCheckboxPartial ??= ContentFinder<Texture2D>.Get("UI/Settings/CheckboxPartial");

        private Vector2 scrollPosition;
        private string searchKey = "";
        private string selectedModSource = "All";

        /// <summary>
        /// 特性列表页的「池」筛选当前值。"All" 表示不按池筛。
        /// 可选值来自 TraitPoolRegistry.GetFilterablePoolKeys()（级别池 + 已标注池 + 标签池）。
        /// </summary>
        private string selectedTraitPoolFilter = "All";

        private bool showActiveOnly = false;
        private bool showDisabledOnly = false;

        // 拖动相关状态
        private bool isDragging = false;
        private bool dragTargetState = true;
        private bool isDraggingPasteColor = false;
        private bool isDraggingPasteCommonality = false;
        private bool isDraggingPastePrice = false;
        private bool isDraggingPasteRarity = false;
        private bool isDraggingResetRow = false;

        /// <summary>
        /// 设置窗口的主标签页。
        ///
        /// 索引即标签栏位置，也即 Ctrl+数字 的落点 —— 顺序与 <see cref="EnsureTabLabels"/>
        /// 里的 Add 次序、以及 <see cref="HandleShortcuts"/> 的按键映射必须三处一致，
        /// 任一处漏改的表现是「点了标签栏跳到别的页」或「快捷键跳空」。
        ///
        /// 公告排在作者说明之前：公告带未读计数，是玩家更常回访的一页。
        /// </summary>
        private enum SettingsTab { General, Traits, Events, Visuals, Other, Notice, AuthorNote }
        private SettingsTab currentTab = SettingsTab.General;

        /// <summary>上一次绘制时的标签页，用于检测切页并丢弃滚动插值缓存</summary>
        private SettingsTab lastDrawnTab = SettingsTab.General;

        // ── P2 自绘标签栏相关状态 ────────────────────────────────────────

        /// <summary>
        /// 主标签栏六段文本（已翻译）。缓存起来是因为自绘标签栏要按索引取文本，
        /// 每帧重新 Translate 六次虽然不贵，但没必要。
        /// 语言切换后在 WriteSettings（即关窗）时清空，下次打开自动重建。
        /// </summary>
        private readonly List<string> mainTabLabels = new(TabCount);

        /// <summary>事件页二级标签栏两段文本（已翻译）</summary>
        private readonly List<string> eventsTabLabels = new(2);

        /// <summary>主标签页转场起始时刻，负数表示当前不在转场中</summary>
        private float mainTabTransitionStart = -1f;

        /// <summary>事件页二级标签转场起始时刻，负数表示当前不在转场中</summary>
        private float eventsTabTransitionStart = -1f;

        /// <summary>
        /// 事件控制页面的二级标签页 - 任务 / 游戏事件
        /// </summary>
        private enum EventsSubTab { Tasks, GameEvents }
        private EventsSubTab currentEventsSubTab = EventsSubTab.Tasks;

        /// <summary>
        /// 特性页面的二级标签页 —— 特性列表 / 标签管理 / 特性标记
        /// </summary>
        /// <remarks>
        /// 第二个页签原本叫「特性池」（列出一堆池并带开关），但池只是筛选口径，
        /// 单独占一整页对玩家没有价值 —— 池筛选挪进了特性列表页的工具栏。
        /// 这一页改成「标签管理」：看现有标签、建/改/删自定义标签、给特性打标签。
        /// </remarks>
        private enum TraitsSubTab { Traits, Tags, Markers }
        private TraitsSubTab currentTraitsSubTab = TraitsSubTab.Traits;

        /// <summary>特性页二级标签栏三段文本（已翻译）</summary>
        private readonly List<string> traitsTabLabels = new(3);


        /// <summary>
        /// 特性列表页「编辑列」四段单选的文本（几率 / 等级 / 价格 / 颜色）。
        /// 顺序即索引：0 几率、1 等级、2 价格、3 颜色；与三个 *SettingEnabled 开关的映射写在绘制处。
        /// 惰性翻译，由 EnsureTabLabels 填充 —— 避免每帧四次 Translate。
        /// </summary>
        private readonly List<string> traitsEditLabels = new(4);

        /// <summary>特性页二级标签转场起始时刻，负数表示当前不在转场中</summary>
        private float traitsTabTransitionStart = -1f;

        /// <summary>
        /// 特性设置页面的子模式 - 用于切换不同的编辑视图
        /// </summary>
        public enum TraitEditMode
        {
            Probability,  // 概率调节模式（默认）
            Color,        // 颜色设置模式
            Price,        // 价格设置模式
            Rarity        // 稀有度设置模式
        }

        /// <summary>
        /// 当前特性编辑模式
        /// </summary>
        public TraitEditMode currentTraitEditMode = TraitEditMode.Probability;

        // 排序模式
        private enum SortMode { Fixed, RefreshRate, Level, Value }
        private SortMode currentSortMode = SortMode.Fixed;

        private Vector2 scrollPositionAuthor;
        private Vector2 scrollPositionOther;
        private Vector2 scrollPositionEvents;
        private Vector2 scrollPositionTasks;
        private Vector2 scrollPositionNotice;

        public Qing_Mod(ModContentPack content) : base(content)
        {
            // 启动计时（一）：Mod 构造本身 + 设置对象加载。
            // 注意这里只包住同步部分，ExecuteWhenFinished 的回调在长事件结束后才跑，
            // 把它包进 using 会得到一个毫无意义的「几毫秒」。
            using (StartupTiming.Measure("mod.ctor"))
            {
                // 设置读取和后续生命周期都可能访问缓存，先绑定清单，保留按需初始化。
                CacheSystem.CacheRegistry.BindCacheHosts(CacheHostCatalog.CreateHosts);
                EventBus.Qing_EventManager.BindMethodWarmup(EventBus.EventMethodWarmup.Run);
                Settings = GetSettings<Qing_ModSettings>();
                // 读取当前设置实例，切换开关或替换实例后无需重新绑定。
                LogUtil.BindDebugEnabledProvider(static () => Settings?.ShowDebugLog == true);
                // 只绑定读取入口，缓存仍按原有时机注册。
                PerfMonitor.BindCacheTotalsProvider(CacheSystem.CacheRegistry.ReadCacheTotals);

                // 在 Mod 初始化完成后应用设置
                // 使用延迟执行确保 DefDatabase 已加载
                LongEventHandler.ExecuteWhenFinished(() =>
                {
                    // 执行顺序：
                    // 1. EnsureInitialized() 记录XML原始值
                    // 2. ApplyRaritySettings() 修改原始值记录（作为新的"原始值"）
                    // 3. ApplySettings() 应用控制面板的自定义设置（覆盖一切）
                    //
                    // 每个步骤各占一段启动耗时：这几步都会遍历 DefDatabase，
                    // 一旦哪段变慢（特性数量膨胀、稀有度规则写复杂），启动就会跟着变慢。

                    // 先确保原始值已记录
                    using (StartupTiming.Measure("settings.ensureInitialized"))
                    {
                        Qing_ModSettings.EnsureInitialized();
                    }

                    // 应用特性稀有度设置（修改原始值记录）
                    using (StartupTiming.Measure("rarity.apply"))
                    {
                        TraitRaritySystem.TraitColorLoader.ApplyRaritySettings();
                    }

                    // 应用控制面板的自定义设置（覆盖一切）
                    using (StartupTiming.Measure("settings.apply"))
                    {
                        Settings.ApplySettings();
                    }

                    // 应用价格偏移设置
                    using (StartupTiming.Measure("settings.price"))
                    {
                        Settings.ApplyPriceSettings();
                    }

                    // 应用特性修饰工作台设置
                    using (StartupTiming.Measure("settings.workbench"))
                    {
                        ApplyTraitWorkbenchSettings();
                    }

                    Settings.ApplyDataGeneratorNotifications();

                    // 应用任务开关设置（禁用任务将其 rootSelectionWeight 置 0，不再被游戏生成）
                    using (StartupTiming.Measure("settings.tasks"))
                    {
                        Settings.ApplyTaskSettings();
                    }

                    if (Settings.ShowDebugLog)
                        LogUtil.Message("Mod 初始化完成，已应用所有模组设置");

                    // 启动计时（收尾）：必须放在本回调最后。
                    // 此刻 Def 已加载、稀有度已应用、PatchRegistry 的静态构造（含补丁装配）
                    // 也早已跑完，是所有分段都齐了的唯一时机。
                    StartupTiming.Dump();
                });
            }
        }

        public override string SettingsCategory() => "QING_Settings_Category".Translate();

        /// <summary>
        /// 设置窗口关闭时调用（学习自 Vanilla Events Expanded：DefsAlterer.DoAlteration 在 WriteSettings 时执行）
        /// 确保任务开关的修改在关闭设置窗口时立即生效，无需重启游戏
        /// </summary>
        public override void WriteSettings()
        {
            base.WriteSettings();
            Settings?.ApplyTaskSettings();
            Settings?.ApplyDataGeneratorNotifications();

            // ✅ 设置类缓存统一失效（CacheScope.Settings）
            // 关闭设置窗口是本模组唯一会「改变静态设置缓存」的时机，例如：
            //   - TraitSortSettingsCache：排序按钮显示开关
            //   - ModDetectionUtility_模组检测缓存：模组检测结果
            // 之所以集中放在这里、而不是写进每个控件，是为了避免拖动滑块时反复重建昂贵缓存
            // （模组检测缓存重建需要重扫全部已加载程序集）。
            // 用完全限定名调用，避免本文件为一行代码新增 using。
            QING_Traits.CacheSystem.CacheRegistry.EnsureInitialized();
            QING_Traits.CacheSystem.CacheRegistry.ClearByScope(QING_Traits.CacheSystem.CacheScope.Settings);

            if (drawingSettings) return;
            batchHistory.Clear();
            audioRows.Clear();

            // 关窗时清掉自绘标签栏的文本缓存与悬停记录：
            //   1. 玩家可能在两次打开之间切换了语言，缓存不清就会一直显示旧语言；
            //   2. 悬停记录不清的话，下次打开时鼠标若正好停在第一段上，不会响悬停音效。
            QingUITabs.ResetHover();
            mainTabLabels.Clear();
            eventsTabLabels.Clear();
            visualTabs.Clear();
            activeRows.Clear();
            passiveRows.Clear();
            visualPage = 0;

            // 顺带清掉动画与拖动状态：窗口已关，这些插值残留没有任何意义，
            // 留着只会让下次打开时开关拇指从半途继续爬。
            QingUIAnim.ResetAll();
            QingUIControls.ResetDrag();
        }
    }
}
