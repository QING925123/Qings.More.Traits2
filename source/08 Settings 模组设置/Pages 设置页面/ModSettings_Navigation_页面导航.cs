using UnityEngine;
using Verse;
using Verse.Sound;
using RimWorld;

namespace QING_Traits
{
    /// <summary>处理窗口绘制、快捷键和主次标签分派。任务与事件列表共享行布局常量。</summary>
    public partial class Qing_Mod
    {
        private bool drawingSettings;

        public override void DoSettingsWindowContents(Rect inRect)
        {
            // 控件即时保存也会调 WriteSettings，只有离开设置才释放撤销栈和页面状态。
            drawingSettings = true;
            try { DrawSettingsContents(inRect); }
            finally { drawingSettings = false; }
        }

        private void DrawSettingsContents(Rect inRect)
        {
            Qing_ModSettings.EnsureInitialized();

            // 每帧把设置项同步到动画层：在 视觉特效页拨动动画开关后立刻生效，不用关窗重开。
            // 开销只有一次 bool 赋值。
            QingUIAnim.Enabled = Settings.EnableUIAnimations;

            // 快捷键先处理：它可能改 currentTab，改完下面那段检测才能正确清理状态。
            HandleShortcuts();

            EnsureTabLabels();

            // 切页时丢弃滚动缓存与动画状态的插值目标。
            // 不清滚动：上一页残留的目标值会把新页首帧拽到越界位置再弹回来。
            // 不清动画：开关拇指会从上次的半途位置继续爬，看起来像"自己动了一下"。
            if (lastDrawnTab != currentTab)
            {
                QingUIScroll.ClearAll();
                QingUIAnim.ResetAll();
                QingUIControls.ResetDrag();
                lastDrawnTab = currentTab;
            }

            // 为原版标题留出 45 像素的空间
            float topMargin = 45f;

            // ── 自绘标签栏（P2）：等宽分段 + 选中态青条，替换原版斜面纸片
            Rect tabRect = new(inRect.x, inRect.y + topMargin, inRect.width, QingUITabs.Height);
            int clicked = QingUITabs.Draw(tabRect, mainTabLabels, (int)currentTab, QingUITabs.BarIdMain);

            if (clicked >= 0 && clicked != (int)currentTab)
            {
                // 统一走 SwitchTab：清转场/滚动/动画/拖动四样状态
                SwitchTab((SettingsTab)clicked);
            }

            // 内容区紧贴标签栏下方，只留 4 像素缝隙。
            // 原版用 tabRect.yMax - 15f 是为了让 TabDrawer 的斜面尖角插进内容区，
            // 自绘标签栏没有尖角，顶到下面反而干净。
            Rect contentRect = new(inRect.x, tabRect.yMax + QingTheme.GapS, inRect.width,
                inRect.height - topMargin - QingUITabs.Height - QingTheme.GapS);

            // 外层容器改为自绘科技面板：深底 + 1px 描边 + 顶部受光线 + 四角 L 形角标。
            // 原来的 Widgets.DrawMenuSection 是原版那张"灰纸"，与自绘内页风格冲突。
            QingUI.Panel(contentRect);

            // 内页区域扣掉面板内边距，不再各处写不同的 ContractedBy
            Rect inner = contentRect.ContractedBy(QingTheme.PanelPadX, QingTheme.PanelPadY);

            // ── 切页转场：内容横向滑入
            // slide 由 8 滑到 0，只改 x 不改宽度 —— 宽度一变，内部的 Text.CalcHeight 和
            // ScrollView 的 clamp 边界都会跟着抖，反而比不动画更难看。
            // x 最多右移 8 像素，而 inner 右侧本来就留了 PanelPadX(12) 的边距，
            // 溢出部分落在面板内边距里，肉眼看不出裁切，所以不需要 GUIClip。
            float slide = QingUITransition.SlideOffset(QingUITransition.Advance(ref mainTabTransitionStart));
            Rect drawInner = slide > 0.01f
                ? new Rect(inner.x + slide, inner.y, inner.width, inner.height)
                : inner;

            DispatchTabContent(drawInner);

            // ── 扫描线（P4）：一条极淡的青色光带在内容区缓慢下移，制造「设备正在运转」的暗示。
            // 必须画在 DispatchTabContent 之后：IMGUI 没有 z 序，只能靠"后画者在上"。
            // alpha 压到 0.09、厚度 3px —— 再亮就会干扰读文字，那就成了缺点而不是科技感。
            // 动画开关关闭时 ScanLine 内部第一行就 return，零开销。
            QingUIAnim.ScanLine(inner, QingTheme.AccentCyan, 3.2f, 3f, 0.09f);
        }

        /// <summary>标签页总数，供循环切页取模用</summary>
        private const int TabCount = 7;

        /// <summary>
        /// 任务 / 事件列表行里「开关」到「名称」的水平间距。
        /// 数值 = QingUIControls.ToggleW (44) + QingTheme.GapL (12)。
        /// 写成常量而不是每次内联，是为了让三处行绘制（任务 / 青事件 / 原版事件）
        /// 与两个行高计算函数的 descWidth 永远保持一致 —— 这五处只要有一处漏改，
        /// 表现就是「描述最后一行被裁掉」，而且只在描述刚好压线的那几条上出现，极难察觉。
        /// </summary>
        private const float TaskLabelOffset = 56f;

        /// <summary>
        /// 切到指定标签页，并重置所有与该页绑定的瞬时状态。
        ///
        /// 抽成一个方法而不是各处直接写 <c>currentTab = x</c>，是为了保证
        /// 「点击标签栏」和「快捷键」两条入口的行为完全一致 ——
        /// 包括转场起点、滚动插值、动画状态、拖动状态这四样都必须一起清，
        /// 漏清一样就会出现「用快捷键切页后开关抖一下」这类只在特定路径复现的怪症。
        /// </summary>
        private void SwitchTab(SettingsTab tab)
        {
            if (tab == currentTab) return;

            currentTab = tab;
            mainTabTransitionStart = Time.realtimeSinceStartup;

            QingUIScroll.ClearAll();
            QingUIAnim.ResetAll();
            QingUIControls.ResetDrag();
            lastDrawnTab = tab;
        }

        /// <summary>
        /// 处理设置窗口的键盘快捷键。
        ///
        /// 【为什么需要这块】
        /// P2 把原版 <c>TabDrawer</c> 换成自绘标签栏后，TabDrawer 自带的
        /// 键盘/手柄导航（Tab 切换、方向键移动）一并失去。这里用显式快捷键
        /// 把它补回来，并且比原版覆盖更全。
        ///
        /// 【为什么以「无输入焦点」为前提】
        /// 设置页里有搜索框与数值输入框。若不做焦点守卫，玩家在搜索框里
        /// 打 Ctrl+1 会变成切页，正在输入的内容会被生生打断 —— 这是最招人烦的一类 bug。
        /// </summary>
        private void HandleShortcuts()
        {
            Event ev = Event.current;
            if (ev == null || ev.type != EventType.KeyDown) return;

            bool ctrl = ev.control || ev.command;

            // ── Ctrl+Shift+T：开关界面动画。
            // 放在焦点守卫之前：这个组合带 Shift，不与任何输入框的按键冲突，
            // 且「想立刻关掉晃眼动画」的玩家往往正被动画烦着，不该再要求他先移开焦点。
            if (ctrl && ev.shift && ev.keyCode == KeyCode.T)
            {
                Settings.EnableUIAnimations = !Settings.EnableUIAnimations;
                QingUIAnim.Enabled = Settings.EnableUIAnimations;
                WriteSettings();
                ev.Use();
                return;
            }

            // 有输入焦点就到此为止，下面的裸键（方向键等）一律不接管
            if (!GUI.GetNameOfFocusedControl().NullOrEmpty()) return;

            // ── Ctrl+数字：直跳指定页（1..7 对应七个标签）
            if (ctrl)
            {
                int index = -1;
                switch (ev.keyCode)
                {
                    case KeyCode.Alpha1:
                    case KeyCode.Keypad1: index = 0; break;
                    case KeyCode.Alpha2:
                    case KeyCode.Keypad2: index = 1; break;
                    case KeyCode.Alpha3:
                    case KeyCode.Keypad3: index = 2; break;
                    case KeyCode.Alpha4:
                    case KeyCode.Keypad4: index = 3; break;
                    case KeyCode.Alpha5:
                    case KeyCode.Keypad5: index = 4; break;
                    case KeyCode.Alpha6:
                    case KeyCode.Keypad6: index = 5; break;
                    case KeyCode.Alpha7:
                    case KeyCode.Keypad7: index = 6; break;
                    default: break;
                }

                if (index >= 0 && index < TabCount)
                {
                    SwitchTab((SettingsTab)index);
                    RimWorld.SoundDefOf.RowTabSelect.PlayOneShotOnCamera();
                    ev.Use();
                    return;
                }

                // ── Ctrl+Tab / Ctrl+Shift+Tab：循环切页（与浏览器、IDE 的习惯一致）
                if (ev.keyCode == KeyCode.Tab)
                {
                    int cur = (int)currentTab;
                    int next = ev.shift
                        ? (cur - 1 + TabCount) % TabCount
                        : (cur + 1) % TabCount;
                    SwitchTab((SettingsTab)next);
                    RimWorld.SoundDefOf.RowTabSelect.PlayOneShotOnCamera();
                    ev.Use();
                    return;
                }
            }

            // ── 左右方向键：无修饰键时切页
            if (ev.keyCode == KeyCode.LeftArrow || ev.keyCode == KeyCode.RightArrow)
            {
                int cur = (int)currentTab;
                int next = ev.keyCode == KeyCode.LeftArrow
                    ? (cur - 1 + TabCount) % TabCount
                    : (cur + 1) % TabCount;
                SwitchTab((SettingsTab)next);
                RimWorld.SoundDefOf.RowTabSelect.PlayOneShotOnCamera();
                ev.Use();
            }
        }

        /// <summary>
        /// 按当前标签页分发到各页绘制方法。
        /// 单独抽出来是为了让转场逻辑只作用于「一个 Rect」，不必重复分支。
        /// </summary>
        private void DispatchTabContent(Rect inner)
        {
            if (currentTab == SettingsTab.General) DoGeneralSettings(inner.ContractedBy(QingTheme.GapS));
            else if (currentTab == SettingsTab.Traits) DoTraitSettings(inner);
            else if (currentTab == SettingsTab.Events) DoEventsSettings(inner.ContractedBy(QingTheme.GapXS));
            else if (currentTab == SettingsTab.Visuals) DoVisualSettings(inner.ContractedBy(QingTheme.GapXS));
            else if (currentTab == SettingsTab.Other) DoOtherSettings(inner.ContractedBy(QingTheme.GapXS));
            else if (currentTab == SettingsTab.Notice) DoNoticeSettings(inner.ContractedBy(QingTheme.GapXS));
            else DoAuthorNoteSettings(inner.ContractedBy(QingTheme.GapXS));
        }

        /// <summary>
        /// 惰性重建标签文本缓存。
        /// 只在第一次绘制（或关窗后重开）时翻译，避免每帧多次 Translate。
        /// </summary>
        private void EnsureTabLabels()
        {
            if (mainTabLabels.Count != TabCount)
            {
                mainTabLabels.Clear();
                mainTabLabels.Add("QING_Settings_Tab_General".Translate());
                mainTabLabels.Add("QING_Settings_Tab_Traits".Translate());
                mainTabLabels.Add("QING_Settings_Tab_Events".Translate());
                mainTabLabels.Add("QING_Settings_Tab_Visuals".Translate());
                mainTabLabels.Add("QING_Settings_Tab_Other".Translate());
                mainTabLabels.Add("QING_Settings_Tab_Notice".Translate());
                mainTabLabels.Add("QING_Settings_Tab_AuthorNote".Translate());
            }

            if (eventsTabLabels.Count != 2)
            {
                eventsTabLabels.Clear();
                eventsTabLabels.Add("QING_Settings_Events_Tab_Tasks".Translate());
                eventsTabLabels.Add("QING_Settings_Events_Tab_GameEvents".Translate());
            }

            if (traitsTabLabels.Count != 3)
            {
                traitsTabLabels.Clear();
                traitsTabLabels.Add("QING_Settings_Traits_Tab_Traits".Translate());
                traitsTabLabels.Add("QING_Settings_Traits_Tab_Tags".Translate());
                traitsTabLabels.Add("QING_Settings_Markers_Title".Translate());


            // 特性列表页「编辑列」四段单选：索引必须与绘制处的 activeEditMode 计算保持一致
            if (traitsEditLabels.Count != 4)
            {
                traitsEditLabels.Clear();
                traitsEditLabels.Add("QING_Settings_EditMode_Chance".Translate());
                traitsEditLabels.Add("QING_Settings_EditMode_Level".Translate());
                traitsEditLabels.Add("QING_Settings_EditMode_Price".Translate());
                traitsEditLabels.Add("QING_Settings_EditMode_Color".Translate());
            }
            }
        }

        /// <summary>
        /// 绘制事件控制设置页面（含 任务 / 游戏事件 二级标签页）
        /// </summary>
        private void DoEventsSettings(Rect inRect)
        {
            EnsureTabLabels();

            // 二级标签页：任务 / 游戏事件（同样自绘，但比主标签栏矮一档，形成层级）
            Rect subTabRect = new(inRect.x, inRect.y, inRect.width, QingUITabs.Height);
            int clicked = QingUITabs.Draw(subTabRect, eventsTabLabels, (int)currentEventsSubTab, QingUITabs.BarIdEvents);

            if (clicked >= 0 && clicked != (int)currentEventsSubTab)
            {
                currentEventsSubTab = (EventsSubTab)clicked;
                eventsTabTransitionStart = Time.realtimeSinceStartup;
            }

            // 转场：只改 x 不改宽度，理由同主标签页（宽度变化会让 Text.CalcHeight 抖）
            float slide = QingUITransition.SlideOffset(QingUITransition.Advance(ref eventsTabTransitionStart));

            Rect contentRect = new(inRect.x + slide, subTabRect.yMax + QingTheme.GapS, inRect.width,
                inRect.height - QingUITabs.Height - QingTheme.GapS);

            if (currentEventsSubTab == EventsSubTab.Tasks)
                DoTasksSettings(contentRect);
            else
                DoGameEventsSettings(contentRect);
        }
    }
}
