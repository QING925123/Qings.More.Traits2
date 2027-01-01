#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using QING_Traits.TraitPool;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits;

[StaticConstructorOnStartup]
internal static class BookArt
{
    internal static readonly Texture2D? Read = ContentFinder<Texture2D>.Get("UI/Glossary/Read", false);
    internal static readonly Texture2D? Spread = ContentFinder<Texture2D>.Get("UI/Glossary/Spread", false);
    internal static readonly Texture2D? Frontier = ContentFinder<Texture2D>.Get("UI/Glossary/Frontier", false);
    internal static readonly Texture2D? Cover = ContentFinder<Texture2D>.Get("UI/Glossary/Cover", false);
}

public partial class Window_GlossaryBook
{
    private readonly Stack<Location> forward = new();
    private readonly int[] distribution = new int[6];
    private readonly Dictionary<string, int> categories = [];
    private KeyValuePair<string, int>[] topTags = [];
    private readonly BookPage[] tabs = BookContentDef.AllPages.Where(x => x.depth == 0).ToArray();
    private readonly float[] tabHover = new float[BookContentDef.AllPages.Count];
    private bool showIndex;
    private bool compact;
    private double opened = -1, changed = -10, closing = -1;
    private bool chapterTurn;
    private int direction;
    private static double Now => Time.realtimeSinceStartupAsDouble;
    private static readonly Color[] colors = [new(.48f,.51f,.55f), new(.39f,.62f,.45f),
        new(.29f,.54f,.77f), new(.61f,.47f,.74f), new(.85f,.56f,.15f), new(.79f,.33f,.23f)];

    // Only stable identifiers go to disk. A removed mod must not prevent opening the handbook.
    private sealed record Mark(string Page, string? Def, int Degree)
    {
        public Selection? Resolve()
        {
            if (string.IsNullOrEmpty(Def)) return null;
            var trait = DefDatabase<TraitDef>.GetNamedSilentFail(Def);
            if (trait == null || TraitAvailability.IsInternal(trait)) return null;
            var degree = trait.degreeDatas.FirstOrDefault(x => x.degree == Degree);
            return degree == null ? null : new(trait, degree);
        }
    }

    private sealed class Reading
    {
        public Mark Last { get; set; } = new("home", null, 0);
        public List<Mark> Marks { get; set; } = [];
        public List<Mark> Recent { get; set; } = [];
        public float Scroll { get; set; }
        public float ListScroll { get; set; }
        public bool Night { get; set; }
        public bool Still { get; set; }
        public int Font { get; set; } = 1;
        public int Rank { get; set; } = -1;
        public string Source { get; set; } = "All";
        public string? Tag { get; set; }
        public bool Alphabetic { get; set; }
        public string Filter { get; set; } = "";
    }

    private Reading reading = new();
    private static string ReadingFile => Path.Combine(GenFilePaths.ConfigFolderPath, "QING_Manual.json");
    private Mark Here() => new(currentPageId, selected?.Def.defName, selected?.Data.degree ?? 0);

    private void LoadReading()
    {

        try
        {
            if (File.Exists(ReadingFile))
                reading = JsonSerializer.Deserialize<Reading>(File.ReadAllText(ReadingFile)) ?? new();
            reading.Marks ??= [];
            reading.Recent ??= [];
            reading.Last ??= new("home", null, 0);
            static bool Missing(Mark m) => m == null || string.IsNullOrEmpty(m.Page) ||
                BookContentDef.GetPage(m.Page) == null || (m.Def != null && m.Resolve() == null);
            reading.Marks.RemoveAll(Missing);
            reading.Recent.RemoveAll(Missing);
            if (!Missing(reading.Last))
            {
                currentPageId = reading.Last.Page;
                selected = reading.Last.Resolve();
                contentScroll.y = Math.Max(0, reading.Scroll);
                Reveal();
            }
            fontSizeLevel = Math.Clamp(reading.Font, 0, 2);
            browserRarityFilter = Math.Clamp(reading.Rank, -2, 5);
            browserSearchText = reading.Filter ?? "";
            byName = reading.Alphabetic;
            if (!string.IsNullOrEmpty(reading.Tag) && TraitPoolRegistry.GetTagDef(reading.Tag) != null)
                tagFilter = reading.Tag;
            if (reading.Source != "All" && reading.Source != null)
            {
                RefreshBrowserModSources();
                if (browserModSources.Contains(reading.Source)) browserModFilter = reading.Source;
            }
            if (currentPageId == "ch2_byrarity")
            {
                RefreshBrowserFilter();
                browserScroll.y = Math.Max(0, reading.ListScroll);
            }
        }
        catch (Exception ex) { LogUtil.ErrorOnce(ex); reading = new(); }
        QingBookTheme.Night = reading.Night;
    }

    public override void PostClose()
    {
        base.PostClose();
        try
        {
            reading.Last = Here();
            reading.Scroll = contentScroll.y;
            reading.ListScroll = browserScroll.y;
            reading.Font = fontSizeLevel;
            reading.Rank = browserRarityFilter;
            reading.Tag = tagFilter;
            reading.Source = browserModFilter;
            reading.Filter = browserSearchText;
            reading.Alphabetic = byName;
            string path = ReadingFile;
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(reading));
            File.Move(path + ".tmp", path, true);
        }
        catch (Exception ex) { LogUtil.ErrorOnce(ex); }
    }

    private bool CanTurn => !reading.Still && BookArt.Cover != null && BookArt.Spread != null;
    private bool bindingVisible, closeSound;
    private float closeFrom;
    private const float OpenSeconds = .78f, CloseSeconds = .45f;

    public override void Close(bool doCloseSound = true)
    {
        if (!CanTurn || opened < 0) { base.Close(doCloseSound); return; }
        if (closing >= 0) return;
        closeSound = doCloseSound;
        closing = Now;
        closeFrom = Math.Clamp((float)(closing-opened)/OpenSeconds,0,1);
        resizeable = draggable = false;
        bindingVisible = true;
    }

    public override void WindowUpdate()
    {
        base.WindowUpdate();
        if (closing < 0 && opened >= 0 && !bindingVisible) resizeable = draggable = true;
        if (closing >= 0 && Now-closing >= CloseSeconds*closeFrom) base.Close(closeSound);
    }

    private static float Ease(float x)
    {
        x = Math.Clamp(x,0,1);
        return x*x*(3-2*x);
    }

    // 以第一次实际绘制为起点。封面越过垂直面后显示左页，合书沿同一轨迹返回。
    private bool DrawBinding(Rect rect)
    {
        if (opened < 0 && Event.current.type == EventType.Repaint) opened = Now;
        float t = closing >= 0 ? closeFrom-(float)(Now-closing)/CloseSeconds :
            opened < 0 ? 0 : (float)(Now-opened)/OpenSeconds;
        bindingVisible = CanTurn && t < 1;
        if (bindingVisible) resizeable = draggable = false;
        if (!bindingVisible || Event.current.type != EventType.Repaint) return bindingVisible;
        float appear = Ease(t/.205f), turn = Ease((t-.205f)/.64f);
        float scale = .79f+.12f*appear+.09f*turn;
        float half = rect.width*.5f*scale, height = rect.height*scale;
        float y = rect.center.y-height*.5f;
        float hinge = rect.center.x-half*.5f*(1-turn);
        float cos = MathF.Cos(MathF.PI*turn);
        float lift = MathF.Sin(MathF.PI*turn)*.055f*height;
        var saved = GUI.color;
        try
        {
            GUI.color = reading.Night ? new Color(.22f,.22f,.24f,appear) : new Color(1,1,1,appear);
            if (turn > 0)
                GUI.DrawTextureWithTexCoords(new Rect(hinge,y,half,height),BookArt.Spread,new Rect(.5f,0,.5f,1),true);
            float edge = hinge+half*cos;
            float shadow = Math.Min(hinge+half-Math.Max(hinge,edge), lift*2);
            GUI.color = Color.white;
            if (shadow > 0)
                Widgets.DrawBoxSolid(new Rect(Math.Max(hinge,edge),y,shadow,height),new Color(.10f,.07f,.04f,.18f));
            float w = Math.Abs(half*cos);
            if (w <= 1)
            {
                Widgets.DrawBoxSolid(new Rect(hinge-1,y-lift,2,height+2*lift),QingBookTheme.InkEdge);
                return true;
            }
            bool front = cos >= 0;
            float shade = (front || !reading.Night ? 1f : .22f)*(1-.32f*MathF.Sin(MathF.PI*turn));
            GUI.color = new Color(shade,shade,shade,appear);
            int strips = turn is <= 0 or >= 1 ? 1 : 40;
            for (int i=0;i<strips;i++)
            {
                float a = (float)i/strips, b = (float)(i+1)/strips;
                float x = front ? hinge : edge;
                float l = MathF.Round(x+w*a), r = MathF.Round(x+w*b);
                if (r <= l) continue;
                float rise = lift*(front ? a : 1-b);
                float uv = front ? 1f : .5f;
                GUI.DrawTextureWithTexCoords(new Rect(l,y-rise,r-l,height+2*rise),
                    front ? BookArt.Cover : BookArt.Spread,new Rect(a*uv,0,(b-a)*uv,1),true);
            }
        }
        finally { GUI.color = saved; }
        return true;
    }

    private float Phase(double start, double duration)
    {
        if (reading.Still) return 1;
        float t = (float)Math.Clamp((Now - start) / duration, 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static int PageNumber(string id) => BookContentDef.AllPages.IndexOf(BookContentDef.GetPage(id)) + 1;

    private void TurnTo(string id, Selection? trait)
    {
        var target = BookContentDef.GetPage(id);
        var source = BookContentDef.GetPage(currentPageId);
        chapterTurn = (target?.parentId ?? id) != (source?.parentId ?? currentPageId);
        direction = Math.Sign(PageNumber(id) - PageNumber(currentPageId));
        changed = Now;
        showIndex = false;
        var mark = new Mark(id, trait?.Def.defName, trait?.Data.degree ?? 0);
        if (id != "home")
        {
            reading.Recent.Remove(mark);
            reading.Recent.Insert(0, mark);
            if (reading.Recent.Count > 12) reading.Recent.RemoveAt(12);
        }
    }

    private void Library()
    {
        var here = Here();
        var choices = new List<FloatMenuOption>
        {
            new(Manual(reading.Marks.Contains(here) ? "Unpin" : "Pin"), () =>
            {
                if (!reading.Marks.Remove(here)) reading.Marks.Add(here);
            }),
            new(Manual(reading.Night ? "Light" : "Dark"), () =>
            {
                QingBookTheme.Night = reading.Night = !reading.Night;
            }),
            new(Manual(reading.Still ? "Animate" : "Still"), () => reading.Still = !reading.Still)
        };
        void Add(List<Mark> marks, string group)
        {
            foreach (var m in marks)
            {
                var trait = m.Resolve();
                var page = BookContentDef.GetPage(m.Page);
                if (page == null) continue;
                string name = trait == null ? GetPageDisplayLabel(page) : trait.Data.LabelCap.ToString().StripTags();
                choices.Add(new FloatMenuOption(Manual(group) + "   /   " + name, () => Visit(m.Page, trait)));
            }
        }
        Add(reading.Marks, "Saved");
        Add(reading.Recent, "Recent");
        Find.WindowStack.Add(new FloatMenu(choices));
    }

    private void Browse(int rank, string? tag)
    {
        browserModFilter = LoadedModManager.GetMod<Qing_Mod>().Content.Name;
        browserRarityFilter = rank;
        browserSearchText = "";
        SetTag(tag);
        NavigateTo("ch2_byrarity");
    }

    private void DrawDistribution(float width, float y)
    {
        float t = Phase(Math.Max(opened+(CanTurn ? OpenSeconds : 0), changed), .34);
        Caption(new Rect(0,y,width,24), Manual("Distribution"), QingBookTheme.TextHeading);
        y += 24;
        int max = Math.Max(1, distribution.Max());
        for (int i = 0; i < 6; i++, y += 24)
        {
            Rect row = new(0,y,width,24);
            if (Mouse.IsOver(row)) Widgets.DrawBoxSolid(row,QingBookTheme.RowHoverBg);
            Caption(new Rect(0,y,48,24),GetRarityInfo(FilterIndexToRarity(i)).tag,QingBookTheme.TextBody);
            Rect bar = new(50,y+7,width-102,10);
            Widgets.DrawBoxSolid(bar,QingBookTheme.RowStripe);
            bar.width *= t * distribution[i] / max;
            if (bar.width > 0) Widgets.DrawBoxSolid(bar,colors[i]);
            Caption(new Rect(width-48,y,48,24),distribution[i].ToString(),QingBookTheme.TextBody,true);
            if (Widgets.ButtonInvisible(row)) Browse(i,null);
        }
        Caption(new Rect(0,y,width,26), Manual("Categories"), QingBookTheme.TextHeading);
        y += 26;
        foreach (var item in topTags)
        {
            Rect row = new(0,y,width,26);
            Widgets.DrawBoxSolid(new Rect(0,y,width*t*item.Value/topTags[0].Value,26), QingBookTheme.RowActiveBg);
            if (PaperButton(row,TraitPoolUtility.GetTagLabel(item.Key)+"   ·   "+item.Value)) Browse(-1,item.Key);
            y += 28;
        }
    }

    private void Step(bool next)
    {
        var page = next ? BookContentDef.GetNextPage(currentPageId) : BookContentDef.GetPrevPage(currentPageId);
        if (page != null) NavigateTo(page.id);
    }

    private void DrawSpread(Rect bounds)
    {
        if (bounds.width < 390 || bounds.height < 322)
        {
            Caption(bounds,Manual("Resize"),QingBookTheme.TextBody,true);
            return;
        }
        var oldFont = Text.Font;
        var oldColor = GUI.color;
        var oldAnchor = Text.Anchor;
        try
        {
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            compact = bounds.width < 840;
            bool gallery = currentPageId == "ch2_byrarity";
            float pad = Math.Max(compact ? 10 : 36,(bounds.width+52)*.055f-26);
            float vertical = Math.Max(8,(bounds.height+52)*.072f-26);
            Rect body = new(pad,vertical,bounds.width-2*pad,bounds.height-2*vertical);
            Rect left = new(body.x,body.y,compact ? body.width : body.width/2-25,body.height);
            Rect right = new(body.xMax-left.width,body.y,left.width,body.height);
            bool index = compact && showIndex && query.Length == 0;
            if (!compact) DrawTitleBar(new Rect(left.x,left.y,left.width,34));
            float menu = compact ? 76 : 0;
            if (compact)
            {
                Rect toggle = new(left.x,left.y,72,32);
                Widgets.DrawBoxSolidWithOutline(toggle,index ? QingBookTheme.RowActiveBg : QingBookTheme.PaperBgAlt,
                    QingBookTheme.SeparatorIn,1);
                for (int line=0;line<3;line++)
                    Widgets.DrawBoxSolid(new Rect(left.x+6,left.y+10+5*line,12,2),QingBookTheme.TextBody);
                Caption(new Rect(left.x+20,left.y,50,32),Manual("Index"),QingBookTheme.TextBody,true);
                if (Widgets.ButtonInvisible(toggle))
                {
                    query = "";
                    showIndex = !showIndex;
                }
            }
            float ribbonWidth = Math.Clamp(Text.CalcSize(Manual("Library")).x+36,82,130);
            DrawSearchBox(new Rect(right.x+menu,right.y,right.width-menu-ribbonWidth-4,32));
            Rect library = new(right.xMax-ribbonWidth,right.y,ribbonWidth,32);
            Widgets.DrawBoxSolidWithOutline(library,Mouse.IsOver(library) ? QingBookTheme.RowHoverBg :
                QingBookTheme.PaperBgAlt,QingBookTheme.SeparatorIn,1);
            Caption(new Rect(library.x+22,right.y,ribbonWidth-26,32),Manual("Library"),QingBookTheme.TextBody,true);
            if (Widgets.ButtonInvisible(library)) Library();
            float bx = library.x+8, by = library.y+7;
            var ribbon = reading.Night ? QingBookTheme.Amber : QingBookTheme.Gilding;
            Widgets.DrawBoxSolid(new Rect(bx,by,10,13),ribbon);
            for (int i=0;i<4;i++)
            {
                Widgets.DrawBoxSolid(new Rect(bx,by+13+i,5-i,1),ribbon);
                Widgets.DrawBoxSolid(new Rect(bx+5+i,by+13+i,5-i,1),ribbon);
            }
            left.yMin += 44;
            right.yMin += 44;
            left.height -= 42;
            right.height -= 42;
            void Rule(Rect page)
            {
                Widgets.DrawBoxSolid(new Rect(page.x,page.y-7,page.width,1),QingBookTheme.GildingDim);
                Widgets.DrawBoxSolid(new Rect(page.x,page.y-9,66,4),QingBookTheme.Amber);
            }
            Rule(left);
            if (!compact) Rule(right);
            if (Event.current.type == EventType.Repaint)
                browserFadeAlpha = reading.Still ? 1 : Math.Min(1,browserFadeAlpha+Time.deltaTime*5);
            if (index || !compact)
            {
                if (!compact && gallery && query.Length == 0) DrawTraitBrowser(left);
                else DrawSidebar(left);
            }
            if (!index)
            {
                if (query.Length > 0) DrawMatches(right);
                else if (selected != null) DrawDetails(right);
                else if (gallery && compact) DrawTraitBrowser(right);
                else if (gallery) DrawGalleryIntro(right);
                else if (currentPageId is "home" or "ch1_status") DrawHome(right,currentPageId == "home");
                else DrawContentArea(right);
            }
            DrawFoot(left,right,body.yMax-32);
            if (!compact) DrawTabs(bounds);
            if (CanTurn && Event.current.type == EventType.Repaint)
            {
                float veil = 1-Phase(opened+OpenSeconds,.12);
                if (veil > 0)
                {
                    var paper = QingBookTheme.PaperBg;
                    paper.a = veil;
                    Widgets.DrawBoxSolid(new Rect(body.x,body.y,left.width,body.height),paper);
                    if (!compact) Widgets.DrawBoxSolid(new Rect(right.x,body.y,right.width,body.height),paper);
                }
            }
            var e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode is KeyCode.LeftArrow or KeyCode.RightArrow &&
                GUI.GetNameOfFocusedControl().NullOrEmpty() && GUIUtility.keyboardControl == 0 &&
                Find.WindowStack.Windows.LastOrDefault() == this)
            {
                Step(e.keyCode == KeyCode.RightArrow);
                e.Use();
            }
            if (e.type == EventType.Repaint) AnimateBook(bounds,right);
        }
        finally
        {
            GUI.color = oldColor;
            Text.Font = oldFont;
            Text.Anchor = oldAnchor;
        }
    }

    private void DrawGalleryIntro(Rect r)
    {
        Text.Font = GameFont.Medium;
        Caption(new Rect(r.x,r.y,r.width,45),Manual("ch2_traits"),QingBookTheme.TextHeading,true);
        Text.Font = GameFont.Small;
        Caption(new Rect(r.x,r.y+48,r.width,32),GetStatsInfoLabel(),QingBookTheme.TextMuted,true);
        Caption(new Rect(r.x,r.y+82,r.width,32),Manual("Read"),QingBookTheme.TextBody,true);
        if (PaperButton(new Rect(r.x+10,r.y+120,r.width-20,34),Manual("Home"),false,true)) NavigateTo("home");
        if (!reading.Night && BookArt.Frontier != null && r.height > 220)
            GUI.DrawTexture(new Rect(r.x,r.y+160,r.width,r.height-160),BookArt.Frontier,ScaleMode.ScaleToFit);
    }

    private void DrawFoot(Rect left, Rect right, float y)
    {
        Text.Font = GameFont.Small;
        float x = left.x;
        bool Button(float w,string label)
        {
            var r = new Rect(x,y,w-3,30);
            x += w;
            if (label is not ("<" or ">" or "<<" or ">>")) return PaperButton(r,label,false,true);
            var ink = QingBookTheme.TextBody;
            if (Mouse.IsOver(r)) Widgets.DrawBoxSolid(r,QingBookTheme.RowHoverBg);
            float sign = label[0] == '<' ? -1 : 1;
            float cx = r.center.x, cy = r.center.y;
            if (label.Length == 1)
            {
                Widgets.DrawLine(new Vector2(cx-8,cy),new Vector2(cx+8,cy),ink,2);
                cx += 4*sign;
            }
            for (int i=0;i<label.Length;i++)
            {
                float x = cx+(i-(label.Length-1)*.5f)*8;
                var tip = new Vector2(x+sign*3,cy);
                Widgets.DrawLine(new Vector2(x-sign*3,cy-6),tip,ink,2);
                Widgets.DrawLine(tip,new Vector2(x-sign*3,cy+6),ink,2);
            }
            return Widgets.ButtonInvisible(r);
        }
        TooltipHandler.TipRegion(new Rect(x,y,33,30),Manual("Back"));
        if (Button(36,"<")) GoBack();
        TooltipHandler.TipRegion(new Rect(x,y,33,30),Manual("Forward"));
        if (Button(36,">")) Travel(forward,history);
        if (!compact)
        {
            if (Button(110,Manual("Home"))) NavigateTo("home");
            if (Button(left.xMax-x,Manual("ch2_byrarity"))) NavigateTo("ch2_byrarity");
            x = right.x;
        }
        if (Button(42,"A-")) fontSizeLevel = Math.Max(0,fontSizeLevel-1);
        if (Button(42,"A+")) fontSizeLevel = Math.Min(2,fontSizeLevel+1);
        TooltipHandler.TipRegion(new Rect(x,y,35,30),Manual("Prior"));
        if (Button(38,"<<")) Step(false);
        int number = PageNumber(currentPageId)+1, total = BookContentDef.AllPages.Count+1;
        float gap = right.xMax-x-38;
        Caption(new Rect(x,y,gap,28),$"{number} / {total}",QingBookTheme.TextBody,true);
        Widgets.DrawBoxSolid(new Rect(x,y+28,gap*number/total,2), QingBookTheme.Amber);
        x += gap;
        TooltipHandler.TipRegion(new Rect(x,y,35,30),Manual("Next"));
        if (Button(38,">>")) Step(true);
    }

    private void DrawTabs(Rect r)
    {
        float h = Math.Min(54,(r.height-60)/tabs.Length);
        for (int i=0;i<tabs.Length;i++)
        {
            var tab = tabs[i];
            bool active = currentPageId == tab.id || BookContentDef.GetPage(currentPageId)?.parentId == tab.id;
            Rect box = new(r.xMax-28,r.center.y+(i-tabs.Length*.5f)*h,28,h-4);
            bool hover = Mouse.IsOver(box);
            if (Event.current.type == EventType.Repaint)
                tabHover[i] = Math.Clamp(tabHover[i]+(hover ? 1 : -1)*Time.deltaTime*9,0,1);
            box.xMin -= 7*(reading.Still ? 0 : tabHover[i]);
            Widgets.DrawBoxSolidWithOutline(box,active ? QingBookTheme.Amber : colors[i%6],QingBookTheme.InkEdge,1);
            Text.Font = GameFont.Tiny;
            Widgets.DrawBoxSolid(box.ContractedBy(3), active ? QingBookTheme.Amber : QingBookTheme.PaperBg);
            Caption(box,TwoDigitNumbers[i+1],active ? Color.black : QingBookTheme.TextBody,true);
            TooltipHandler.TipRegion(box,GetPageDisplayLabel(tab));
            if (Widgets.ButtonInvisible(box)) NavigateTo(tab.id);
        }
    }

    private void AnimateBook(Rect bounds,Rect right)
    {
        if (reading.Still) return;
        float t = Phase(changed,chapterTurn ? .35 : .28);
        if (t >= 1) return;
        if (direction == 0 || compact)
        {
            var tint = QingBookTheme.PaperBg;
            tint.a = .65f*(1-t);
            Widgets.DrawBoxSolid(right,tint);
            return;
        }
        if (chapterTurn)
        {
            DrawLeaf(bounds,Math.Min(1,t*1.32f));
            DrawLeaf(bounds,Math.Clamp((t-.12f)*1.32f,0,1));
            t = Math.Max(0,(t-.24f)*1.32f);
        }
        DrawLeaf(bounds,t);
    }

    // The edge crosses the binding halfway through the turn. Never transform live input rectangles.
    private void DrawLeaf(Rect bounds, float t)
    {
        if (t <= 0 || t >= 1) return;
        float extent = bounds.width * .48f;
        float fold = bounds.center.x + direction * extent * MathF.Cos(t*MathF.PI);
        float w = Math.Min(44,Math.Min(fold,bounds.width-fold));
        float length = Math.Abs(fold-bounds.center.x);
        float opacity = Math.Min(1,Math.Min(t,1-t)*7);
        var saved = GUI.color;
        if (BookArt.Spread != null && length > 1)
        {
            GUI.color = reading.Night ? new Color(.22f,.22f,.24f,opacity) : new Color(1,1,1,opacity);
            Rect leaf = new(Math.Min(fold,bounds.center.x),10,length,bounds.height-20);
            GUI.DrawTextureWithTexCoords(leaf,BookArt.Spread,new Rect(.53f,.08f,.41f,.84f),true);
            GUI.color = saved;
        }
        for (int j=0;j<12;j++)
        {
            float f = j/12f;
            Rect strip = new(fold-w+2*w*f,8,w/6+1,bounds.height-16);
            Widgets.DrawBoxSolid(strip, f < .5f ? new Color(.07f,.06f,.04f,f*.56f*opacity)
                : new Color(.98f,.93f,.82f,(1-f)*.78f*opacity));
        }
    }
}
