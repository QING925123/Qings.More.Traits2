using System;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using QING_Traits.PatchSystem.UI;
using QING_Traits.TraitRaritySystem;
using Sheet = QING_Traits.TraitMechanismExtension.Sheet;

namespace QING_Traits;

/// <summary>依附于角色卡的短时浮窗。显示期间不暂停游戏，也不把角色信息写回共享描述。</summary>
internal sealed class Window_TraitMechanism : Window
{
    internal readonly Trait Subject;
    private readonly Sheet sheet;
    private readonly ActiveTip original;
    private Rect left;
    private const float Gap = 10f;
    private readonly bool hold;
    internal bool Pinned { get; private set; }
    private float panelOffset;
    private bool outsideClick;
    internal bool Released => !Pinned && ((hold && !TraitMechanismHover.Held) ||
        (!anchor.Contains(UI.MousePositionOnUIInverted) && !OverPanels));

    // 只连接相邻的边。来源行与面板之间的窄缝可通行，移动到其他行仍立即切换。
    internal bool OverPanels => ContainsPanel(UI.MousePositionOnUIInverted);
    private bool ContainsPanel(Vector2 p)
    {
        if (left.Contains(p)) return true;
        float x = left.xMax + Gap;
        float mainHeight = layout.Tabs ? height : Math.Min(height,112f + SourceHeight + bodyHeight);
        if (new Rect(x,left.y,layout.Main,mainHeight).Contains(p)) return true;
        if (new Rect(left.xMax,left.y,Gap,Math.Max(left.height,mainHeight)).Contains(p)) return true;
        if (!layout.Tabs && social != null)
        {
            float sideHeight = Math.Min(height,112f + SourceHeight + social.Height);
            if (new Rect(x + layout.Main,left.y,TraitPanelLayout.Gap,Math.Max(mainHeight,sideHeight)).Contains(p) ||
                new Rect(x + width - layout.Social,left.y,layout.Social,sideHeight).Contains(p)) return true;
        }
        float right = x + width;
        float bottom = left.y + Math.Max(height,left.height);
        if (anchor.xMax <= left.x || anchor.x >= right)
        {
            float start = anchor.xMax <= left.x ? anchor.xMax : right;
            float end = anchor.xMax <= left.x ? left.x : anchor.x;
            return p.x >= start && p.x <= end && p.y >= anchor.y - Gap && p.y <= anchor.yMax + Gap;
        }
        if (p.x < anchor.x - Gap || p.x > anchor.xMax + Gap) return false;
        return (p.y >= anchor.yMax && p.y <= left.y) || (p.y >= bottom && p.y <= anchor.y);
    }
    private readonly Rect anchor;
    private readonly Window owner;
    private readonly Color accent;
    private readonly string rarity;
    private readonly string origin;
    private readonly string displayTitle;
    private const float SourceHeight = 22f;
    private readonly bool[] linked;
    private readonly string[] guideHeadings;
    private static readonly Color Danger = new(.99f,.58f,.49f);
    private readonly float width, initialHeight;
    private float height;
    private float bodyHeight;
    private readonly System.Collections.Generic.HashSet<int> expandedBehaviors = [];
    private bool remeasureBehaviors;
    private int lastReading = -1;
    private readonly System.Collections.Generic.Dictionary<int,string> readings = [];
    private readonly TraitPanelLayout layout;
    private readonly TraitThoughtPanel social;
    private bool socialTab;
    private Vector2 scroll;
    private bool expired;
    private int lastTouch;
    private readonly Game game;
    private readonly Pawn selected;
    private static readonly Color Ink = new(.057f,.094f,.128f,.996f);
    private static readonly Color Paper = new(.94f,.92f,.85f);
    private static readonly Color Muted = new(.66f,.73f,.76f);
    private static readonly Color Aqua = new(.49f,.88f,.84f);
    private static readonly Color Gold = new(.97f,.79f,.49f);
    private static readonly Color Rule = new(.27f,.36f,.39f);
    private static readonly Color Inset = new(.094f,.15f,.19f);
    protected override float Margin => 0f;
    public override Vector2 InitialSize => new(width, height);

    internal Window_TraitMechanism(Trait trait, Sheet data, Rect source, Window parent, string originalTip, bool whileHeld)
    {
        Subject = trait;
        original = new ActiveTip(new TipSignal(originalTip, 1742951));
        hold = whileHeld;
        Pinned = Qing_Mod.Settings?.PinTraitMechanismsByDefault == true;
        sheet = data;
        if (trait.pawn == null) layer = WindowLayer.Super;
        owner = parent;
        anchor = source;
        game = Current.Game;
        selected = trait.pawn == null ? null : Find.Selector?.SingleSelectedThing as Pawn;
        preventCameraMotion = doWindowBackground = closeOnAccept = false;
        // 未固定时中键位于来源行，不能让 WindowStack 先把它当作点击外部吞掉。
        closeOnClickedOutside = false;
        soundAppear = soundClose = null;
        bool declared = TraitColorLoader.HasPanelRarity(trait.def, trait.Degree);
        accent = declared ? TraitColorCache.GetTraitColor(trait) : Muted;
        rarity = declared ? TraitColorLoader.GetTraitRarityType(trait.def, trait.Degree).ToString() : "—";
        var pack = trait.def.modContentPack;
        string name = pack?.Name;
        if (name.NullOrEmpty()) name = pack?.PackageIdPlayerFacing;
        origin = "QING_Mech_Source".Translate(name.NullOrEmpty() ? L("Unknown") : name.StripTags()).ToString();
        displayTitle = ((trait.pawn == null ? trait.CurrentData.label : trait.LabelCap) ?? trait.CurrentData.label ?? trait.def.label ?? "").StripTags();
        linked = sheet.Links.ConvertAll(link => Window_GlossaryBook.MechanismHeading(link.page, link.heading) >= 0).ToArray();
        guideHeadings = sheet.Behaviors.ConvertAll(item =>
        {
            if (item.Guide == null) return null;
            string heading = L("Guide" + item.Guide);
            return Window_GlossaryBook.MechanismHeading("ch3_common", heading) >= 0 ? heading : null;
        }).ToArray();
        var font = Text.Font;
        try
        {
            Text.Font = GameFont.Small;
            left = original.TipRect;
            layout = TraitPanelLayout.Fit(UI.screenWidth - left.width - Gap - 16f, true, sheet.Thoughts.Groups.Count > 0);
            width = layout.Width;
            if (layout.Main > 0) bodyHeight = Body(layout.Main - 60f, false);
            if (layout.Social > 0) social = new TraitThoughtPanel(sheet.Thoughts, layout.Social);
        }
        finally { Text.Font = font; }
        initialHeight = height = Math.Min(112f + SourceHeight + Math.Max(bodyHeight, social?.Height ?? 0f), UI.screenHeight - 20f);
        Touch();
    }

    protected override void SetInitialSizeAndPosition()
    {
        // 一次定位整组，优先避开特性标签。两侧不足时移到标签上方或下方。
        float total = left.width + Gap + width;
        float tallest = Math.Max(left.height, height);
        float x = anchor.xMax + Gap;
        float y = anchor.center.y - 42f;
        if (x + total > UI.screenWidth - 8f)
        {
            x = anchor.x - total - Gap;
            if (x < 8f)
            {
                x = anchor.center.x - left.width - Gap / 2;
                y = anchor.yMax + Gap + tallest <= UI.screenHeight - 8f
                    ? anchor.yMax + Gap : anchor.y - tallest - Gap;
            }
        }
        left.x = Math.Clamp(x, 8f, Math.Max(8f, UI.screenWidth - total - 8f));
        left.y = Math.Clamp(y, 8f, Math.Max(8f, UI.screenHeight - tallest - 8f));
        windowRect = new Rect(left.xMax + Gap, left.y, width, height);
    }

    // 原版自身创建 Super 层即时窗，独立使用它的字体、背景、宽度及边距。
    // ExtraOnGUI 位于窗口局部坐标系外，两个窗口共享屏幕坐标。
    public override void ExtraOnGUI()
    {
        base.ExtraOnGUI();
        // WindowStack 先调用 ExtraOnGUI，再绘制编辑器行。先处理按键，避免底层按钮接走点击。
        TraitMechanismHover.ConsumeRelease();
        if (TraitMechanismHover.PinPressed && !Released)
        {
            var mouse = UI.MousePositionOnUIInverted;
            var top = Find.WindowStack.GetWindowAt(mouse);
            if ((OverPanels && (top == this || top == owner || top == null || left.Contains(mouse))) ||
                (anchor.Contains(mouse) && (top == owner || top == null)))
                ToggleFromKey();
        }
        if (Event.current.type != EventType.Repaint || Released) return;
        var font = Text.Font;
        try { original.DrawTooltip(left.position); }
        finally { Text.Font = font; }
    }

    internal void Touch() => lastTouch = Time.frameCount;

    internal void ToggleFromKey()
    {
        if (TraitMechanismHover.CapturePin()) TogglePin();
    }

    internal void PinFromOpeningKey()
    {
        TraitMechanismHover.CapturePin();
        Pinned = true;
    }

    private void TogglePin()
    {
        outsideClick = false;
        Pinned = !Pinned;
        Touch();
    }

    public override void Notify_ClickOutsideWindow()
    {
        base.Notify_ClickOutsideWindow();
        // 同层窗口点击后可能先被提到栈顶，原版的 closeOnClickedOutside 只处理它上方的窗口。
        // 通知在遍历窗口栈时发出，留到下一帧关闭，避免修改正在遍历的集合。
        if (Pinned && !TraitMechanismHover.PinPressed) outsideClick = true;
    }

    public override void WindowUpdate()
    {
        base.WindowUpdate();
        // 固定后把原版提示也纳入窗口命中区域。等下一帧再改坐标，避免改变当前 GUI 事件的局部坐标。
        if (Pinned && panelOffset == 0f)
        {
            panelOffset = windowRect.x - left.x;
            windowRect = new Rect(left.x, windowRect.y, panelOffset + width, Math.Max(left.height, height));
        }
        else if (!Pinned && panelOffset != 0f)
        {
            windowRect = new Rect(left.xMax + Gap, left.y, width, height);
            panelOffset = 0f;
        }
        // 鼠标停留在面板时，来源行不再收到悬停事件。
        expired = Released || (!Pinned && !OverPanels && Time.frameCount - lastTouch > 1);
        if (outsideClick || expired || game != Current.Game || (owner != null && !owner.IsOpen) ||
            (Subject.pawn != null && selected != (Find.Selector?.SingleSelectedThing as Pawn)))
            Close(false);
    }

    public override void PostClose()
    {
        // 在别处关闭已锁定的浮窗后，重新进入原行应立即响应。
        if (!expired && anchor.Contains(UI.MousePositionOnUIInverted) && !Released)
            TraitMechanismHover.Dismiss(Subject);
        base.PostClose();
    }

    private static string L(string name) => ("QING_Mech_" + name).Translate().ToString();
    private static void Fill(float x, float y, float w, float h, Color color) =>
        Widgets.DrawBoxSolid(new Rect(x, y, w, h), color);

    private static void Star(float x,float y,float radius,Color color)
    {
        Fill(x-radius,y,2*radius+1,1,color);
        Fill(x,y-radius,1,2*radius+1,color);
        Fill(x-1,y-1,3,3,color);
    }

    private static void Label(Rect rect, string text, Color color, GameFont size = GameFont.Small,
        TextAnchor align = TextAnchor.MiddleLeft)
    {
        GUI.color = color;
        Text.Font = size;
        Text.Anchor = align;
        Widgets.Label(rect, text);
        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;
        Text.Font = GameFont.Small;
    }

    // 展开状态和实时值只属于此窗口。鼠标操作后下一次绘制前重测，不改变锚点或整组位置。
    private float BehaviorRows(float y, float w, bool draw)
    {
        if (sheet.Behaviors.Count == 0) return y;
        y += 8f;
        if (draw)
        {
            Fill(0,y+5,3,18,Aqua);
            Label(new Rect(12,y,w-12,28),"QING_Behavior_Title".Translate().ToString(),Aqua);
        }
        y += 34f;
        for (int i=0; i<sheet.Behaviors.Count; i++)
        {
            var item = sheet.Behaviors[i];
            // 重要机制默认展开，长条目可手动折叠。标题跳转和折叠使用独立热区。
            bool compact = item.Guide == null && item.Config == null && item.Supplement && sheet.Behaviors.Count > 3;
            bool open = expandedBehaviors.Contains(i) != compact;
            string heading = guideHeadings[i];
            float guideWidth = heading == null ? 0f : Math.Min(112f,w * .4f);
            float titleWidth = Math.Max(40f,w-36f-guideWidth);
            float line = Math.Max(32f,Text.CalcHeight(item.Name,titleWidth)+8f);
            if (draw)
            {
                Color accentColor = item.Danger ? Danger : Gold;
                Rect button = new(0,y,w-guideWidth,line);
                Fill(0,y,w,line,Mouse.IsOver(button) ? Rule : Inset);
                Fill(0,y,2,line,accentColor);
                Label(new Rect(8,y,20,line),open ? "−" : "+",accentColor);
                Label(new Rect(28,y,titleWidth,line),item.Name,accentColor);
                if (Widgets.ButtonInvisible(button,false))
                {
                    if (!expandedBehaviors.Add(i)) expandedBehaviors.Remove(i);
                    remeasureBehaviors = true;
                }
                if (heading != null)
                {
                    Rect link = new(w-guideWidth,y,guideWidth-4f,line);
                    Label(link,L("Guide") + "  ›",Mouse.IsOver(link) ? Color.white : Aqua,GameFont.Tiny,TextAnchor.MiddleRight);
                    if (Widgets.ButtonInvisible(link))
                    {
                        Close(false);
                        Window_GlossaryBook.OpenMechanism("ch3_common",heading);
                    }
                }
            }
            y += line;
            if (open)
            {
                float detail = Text.CalcHeight(item.Text,w-24f)+12f;
                if (draw) Label(new Rect(12,y+5f,w-24f,detail-5f),item.Text,Paper,GameFont.Small,TextAnchor.UpperLeft);
                y += detail;
            }
            if (readings.TryGetValue(i,out var reading))
            {
                float live = Text.CalcHeight(reading,w-24f)+4f;
                if (draw) Label(new Rect(24,y,w-24f,live),reading,
                    item.Config is QING_HediffCompProperties_DynamicTrigger && reading == TraitBehaviorResolver.Active(false) ? Muted : Aqua);
                y += live;
            }
            y += 5f;
        }
        return y;
    }

    private void RefreshReadings()
    {
        if (Subject.pawn == null || sheet.HideProgress || sheet.Behaviors.Count == 0 || Find.TickManager == null ||
            lastReading == GenTicks.TicksGame) return;
        lastReading = GenTicks.TicksGame;
        for (int i=0;i<sheet.Behaviors.Count;i++)
        {
            var value = Subject.Suppressed ? null : sheet.Behaviors[i].Read(Subject.pawn);
            if (value == null) remeasureBehaviors |= readings.Remove(i);
            else
            {
                if (!readings.ContainsKey(i)) remeasureBehaviors = true;
                readings[i] = value;
            }
        }
    }

    // 以同一套行距进行测量与绘制，长译文通过滚动区展示。
    private float Body(float w, bool draw)
    {
        if (!sheet.HasMechanics)
        {
            var text = L("Empty");
            float emptyHeight = Math.Max(64f, Text.CalcHeight(text,w) + 24f);
            if (draw) Label(new Rect(0,0,w,emptyHeight),text,Muted,GameFont.Small,TextAnchor.MiddleCenter);
            return emptyHeight;
        }
        float y = 4f;
        if (!sheet.Intro.NullOrEmpty())
        {
            float intro = Text.CalcHeight(sheet.Intro, w) + 6f;
            if (draw) Label(new Rect(0,y,w,intro),sheet.Intro,Paper,GameFont.Small,TextAnchor.UpperLeft);
            y += intro + 8f;
        }
        if (sheet.HasState || (sheet.Links.Count > 0 && sheet.Intro.NullOrEmpty() && sheet.Skills.Count == 0))
        {
            if (draw)
            {
                Fill(0,y+5,3,18,Aqua);
                Label(new Rect(12,y,w-12,28),L("Passive"),Aqua);
            }
            y += 32f;
        }
        for (int i = 0; i < sheet.Links.Count; i++)
        {
            var link = sheet.Links[i];
            if (linked[i] && link.page == "ch3_common" && guideHeadings.Contains(link.heading)) continue;
            float available = linked[i] ? w - 112f : w;
            float row = Math.Max(28f, Text.CalcHeight(link.label, available) + 4f);
            if (draw)
            {
                var chip = new Rect(0,y,w,row);
                bool over = linked[i] && Mouse.IsOver(chip);
                Label(new Rect(0,y,available,row),link.label,linked[i] ? (over ? Color.white : Aqua) : Muted);
                if (linked[i])
                {
                    Fill(0,y+row-3,Math.Min(available,Text.CalcSize(link.label).x),1,Aqua);
                    Label(chip,L("Guide") + "   ›",over ? Color.white : Aqua,GameFont.Tiny,TextAnchor.MiddleRight);
                    if (Widgets.ButtonInvisible(chip))
                    {
                        Close(false);
                        Window_GlossaryBook.OpenMechanism(link.page, link.heading);
                    }
                }
            }
            y += row + 8f;
        }
        if (sheet.BondTitle != null)
        {
            if (draw) Label(new Rect(0,y,w,32), sheet.BondTitle, Gold, GameFont.Medium);
            y += 40f;
        }
        foreach (var meter in sheet.Meters)
        {
            if (draw)
            {
                int? current = sheet.HideProgress || Subject.pawn == null || Subject.Suppressed ? null : meter.Completed(Subject.pawn);
                int max = meter.Config.maxCount;
                Label(new Rect(0,y,w-85,25), meter.Label, Paper);
                Label(new Rect(w-86,y,86,25), current.HasValue ? $"{current} / {max}" : max.ToString(),
                    Gold, GameFont.Small, TextAnchor.MiddleRight);
                if (current.HasValue) Fill(0,y+29,w,4,Rule);
                if (current > 0) Fill(0,y+29,w*current.Value/max,4,Aqua);
            }
            y += sheet.HideProgress ? 30f : 45f;
        }
        float h = sheet.Text.NullOrEmpty() ? 0 : Text.CalcHeight(sheet.Text, w) + 6f;
        if (draw && h > 0) Label(new Rect(0,y,w,h),sheet.Text,Paper,GameFont.Small,TextAnchor.UpperLeft);
        y += h;
        y = BehaviorRows(y,w,draw);
        if (sheet.Skills.Count > 0)
        {
            y += 8f;
            if (draw)
            {
                Fill(0,y+5,3,18,Gold);
                Label(new Rect(12,y,w-12,28),L("Action"),Gold);
            }
            y += 34f;
        }
        foreach (var skill in sheet.Skills)
        {
            float heading = Math.Max(28f, Text.CalcHeight(skill.Name,w-45f) + 4f);
            float detail = Text.CalcHeight(skill.Detail ?? "",w-30f) + 6f;
            if (draw)
            {
                Fill(0,y,w,detail+heading+26,Inset);
                Fill(0,y,2,detail+heading+26,Gold);
                Star(17,y+22,5,Gold);
                Label(new Rect(31,y+8,w-45,heading),skill.Name,Gold);
                Label(new Rect(15,y+12+heading,w-30,detail),skill.Detail ?? "",Paper,GameFont.Small,TextAnchor.UpperLeft);
            }
            y += detail + heading + 32f;
        }
        foreach (var section in sheet.Sections)
        {
            if (!section.Name.NullOrEmpty())
            {
                float title = Text.CalcHeight(section.Name, w) + 8f;
                if (draw) Label(new Rect(0,y,w,title),section.Name,Gold);
                y += title;
            }
            float detail = Text.CalcHeight(section.Detail,w) + 8f;
            if (draw) Label(new Rect(0,y,w,detail),section.Detail,Paper,GameFont.Small,TextAnchor.UpperLeft);
            y += detail;
        }
        return y+6f;
    }

    public override void DoWindowContents(Rect r)
    {
        if (Released) return;
        var color = GUI.color;
        var font = Text.Font;
        var align = Text.Anchor;
        var wrap = Text.WordWrap;
        try
        {
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.WordWrap = true;
            Text.Anchor = TextAnchor.UpperLeft;
            if (layout.Main > 0)
            {
                RefreshReadings();
                if (remeasureBehaviors)
                {
                    bodyHeight = Body(layout.Main-60,false);
                    // 仅向下扩张可用区域，屏幕边缘保持原位置并使用滚动条。
                    height = Math.Max(initialHeight, Math.Min(UI.screenHeight-windowRect.y-8f,112f+SourceHeight+Math.Max(bodyHeight,social?.Height ?? 0f)));
                    windowRect.height = height;
                    scroll.y = Math.Min(scroll.y, Math.Max(0,bodyHeight - (height-112f-SourceHeight)));
                    remeasureBehaviors = false;
                }
            }
            var main = new Rect(panelOffset,0,layout.Main,layout.Tabs ? height : Math.Min(height,112f+SourceHeight+bodyHeight));
            var side = new Rect(panelOffset+width-layout.Social,0,layout.Social,Math.Min(height,112f+SourceHeight+(social?.Height ?? 0f)));
            // 不等高的栏下方和栏间空隙属于外部；移过空隙仍可正常浏览。
            if (Pinned && Event.current.type == EventType.MouseDown &&
                !left.Contains(UI.MousePositionOnUIInverted) && !main.Contains(Event.current.mousePosition) &&
                !side.Contains(Event.current.mousePosition))
            {
                Event.current.Use();
                Close(false);
                return;
            }
            if (layout.Tabs) Panel(main, socialTab);
            else
            {
                if (layout.Main > 0) Panel(main,false);
                if (social != null) Panel(side,true);
            }
        }
        finally
        {
            Text.Font = font;
            Text.Anchor = align;
            Text.WordWrap = wrap;
            GUI.color = color;
        }
    }

    // 用与标题书签相同的绘制方式画锁，避免依赖字体中的锁形字符。
    // 开锁的锁梁向右偏移，闭锁后对齐锁身，整组窗口共用固定状态。
    private void DrawPin(Rect button)
    {
        bool over = Mouse.IsOver(button);
        if (Widgets.ButtonInvisible(button, false)) TogglePin();
        if (over) Fill(button.x,button.y,button.width,button.height,Rule);
        Color tint = over ? Color.white : Pinned ? Gold : Muted;
        float x = button.x + 9f, y = button.y + 7f;
        float bow = x + (Pinned ? 2f : 11f);
        Fill(bow+2,y,8,2,tint);
        Fill(bow,y+2,2,7,tint);
        Fill(bow+10,y+2,2,Pinned ? 7 : 4,tint);
        Fill(x+1,y+8,14,12,tint);
        Fill(x,y+9,16,10,tint);
        Fill(x+6,y+11,4,4,Ink);
        Fill(x+7,y+14,2,3,Ink);
    }

    // 同一个 Window 承载两块独立滚动区域，移过间距时不会触发关闭。
    private void Panel(Rect r, bool mood)
    {
        GUI.BeginGroup(r);
        try
        {
            float w = r.width;
            var accent = mood ? TraitThoughtPanel.Violet : this.accent;
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Fill(0,0,w,r.height,Rule);
            Fill(1,1,w-2,r.height-2,Ink);
            Fill(1,1,w-2,3,accent);
            Fill(1,4,w-2,66,Inset);
            // 锁和关闭按钮各有独立的点击区，窄屏点锁不切换页签。
            // 窄屏时避开右上方可能覆盖标题的原版教学助手。
            var pin = new Rect(layout.Tabs ? 4 : w-76,13,34,34);
            // 来源独占底部一行，避免长模组名覆盖固定提示。
            r.height -= SourceHeight;
            Text.Font = GameFont.Tiny;
            var sourceRect = new Rect(21,r.height-6,w-42,SourceHeight);
            Label(sourceRect,origin.Truncate(sourceRect.width),Muted,GameFont.Tiny);
            if (Mouse.IsOver(sourceRect)) TooltipHandler.TipRegion(sourceRect,origin);
            if (layout.Tabs)
            {
                float half = (w-42-pin.xMax)/2;
                for (int i=0;i<2;i++)
                {
                    var tab = new Rect(pin.xMax+i*half,0,half,70);
                    var tint = i==1 ? TraitThoughtPanel.Violet : this.accent;
                    bool active = (i==1) == mood;
                    Label(tab,L(i==1 ? "MoodSocial" : "MoodTab"),active || Mouse.IsOver(tab) ? tint : Muted,GameFont.Small,TextAnchor.MiddleCenter);
                    if (active) Fill(tab.x,63,half,2,tint);
                    if (Widgets.ButtonInvisible(tab))
                    {
                        socialTab = i==1;
                    }
                }
            }
            else
            {
                // 标题点击仅固定，重复点击不解除，关闭按钮保留独立热区。
                if (!mood && !Pinned && Widgets.ButtonInvisible(new Rect(0,0,pin.x,70),false)) Pinned = true;
                // 书签与星轨纹样
                Fill(20,4,36,48,accent);
                for (int i=0;i<9;i++)
                {
                    Fill(20,52+i,18-i*2,1,accent);
                    Fill(38+i*2,52+i,18-i*2,1,accent);
                }
                Label(new Rect(20,12,36,32),rarity,Ink,GameFont.Small,TextAnchor.MiddleCenter);
                Label(new Rect(70,8,pin.x-70,22),L(mood ? "MoodSocial" : "Title"),Muted,GameFont.Tiny);
                var title = displayTitle;
                Text.Font = GameFont.Medium;
                float titleWidth = Text.CalcSize(title).x;
                Text.Font = GameFont.Small;
                var titleSize = titleWidth > pin.x-73 ? GameFont.Small : GameFont.Medium;
                Text.Font = titleSize;
                Label(new Rect(69,26,pin.x-69,36),title.Truncate(pin.x-73),Paper,titleSize);
                if (titleWidth < pin.x-200)
                {
                    float x = pin.x-114;
                    Color line = new(accent.r,accent.g,accent.b,.38f);
                    Widgets.DrawLine(new Vector2(x,43),new Vector2(x+26,26),line,1);
                    Widgets.DrawLine(new Vector2(x+26,26),new Vector2(x+63,42),line,1);
                    Widgets.DrawLine(new Vector2(x+63,42),new Vector2(x+92,19),line,1);
                    Star(x,43,2,accent);
                    Star(x+26,26,5,accent);
                    Star(x+63,42,3,accent);
                    Star(x+92,19,2,accent);
                }
            }
            if (!mood) DrawPin(pin);
            var close = new Rect(w-41,14,30,32);
            Label(close,"×",Mouse.IsOver(close) ? Color.white : Muted,GameFont.Medium,TextAnchor.MiddleCenter);
            if (Widgets.ButtonInvisible(close)) { Close(false); return; }
            if (mood)
            {
                if (social.Draw(r.height))
                {
                    remeasureBehaviors = true;
                    height = Math.Max(initialHeight,Math.Min(UI.screenHeight-windowRect.y-8f,
                        112f+SourceHeight+Math.Max(bodyHeight,social.Height)));
                    windowRect.height = height;
                }
            }
            else
            {
                var view = new Rect(22,77,w-26,r.height-112);
                Widgets.BeginScrollView(view,ref scroll,new Rect(0,0,w-60,bodyHeight));
                try { Body(w-60,true); }
                finally { Widgets.EndScrollView(); }
            }
            Fill(21,r.height-32,w-42,1,Rule);
            string status = Subject.pawn == null ? L("Preview") : Subject.Suppressed ? L("Suppressed") :
                mood ? L("MoodBase") : Subject.pawn.LabelShortCap.ToString();
            float footer = w - 42f;
            if (!mood)
            {
                var key = TraitMechanismHover.PinKey;
                string hint = key == null || key.MainKey == KeyCode.None
                    ? L(Pinned ? "ClickUnpin" : "ClickPin")
                    : (Pinned ? "QING_Mech_Pinned" : "QING_Mech_Pin")
                        .Translate(TraitMechanismHover.BindingLabel(key)).ToString();
                float reserved = Math.Min(footer, Text.CalcSize(hint).x + 8f);
                var area = new Rect(w-21-reserved,r.height-31,reserved,28);
                Label(area,hint.Truncate(reserved),Muted,GameFont.Tiny,TextAnchor.MiddleRight);
                if (Mouse.IsOver(area)) TooltipHandler.TipRegion(area,hint);
                footer -= reserved;
            }
            if (footer > 24f)
                Label(new Rect(21,r.height-31,footer,28),status.Truncate(footer),
                    Subject.Suppressed ? Gold : Muted,GameFont.Tiny);
        }
        finally { GUI.EndGroup(); }
    }
}
