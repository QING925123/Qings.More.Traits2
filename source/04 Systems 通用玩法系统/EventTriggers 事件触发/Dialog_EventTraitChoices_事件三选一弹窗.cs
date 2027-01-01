using static QING_Traits.EventSystem.QingTraitCardDrawing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using Verse;
using RimWorld;

namespace QING_Traits.EventSystem
{
    /// <summary>事件信的命运卡牌选择窗。基本贴图缺失时保留原有信纸与列表。</summary>
    public class Dialog_EventTraitChoices : Window
    {
        // ───────────────────────────────────────────────────────────
        // 布局常量
        // ───────────────────────────────────────────────────────────

        /// <summary>候选行高度。44 = 单行特性名 + 上下留白，触控感足够且三行不显拥挤</summary>
        private const float ItemHeight = 46f;

        /// <summary>候选行间距</summary>
        private const float ItemGap = 10f;

        /// <summary>底部蜡封按钮区总高</summary>
        private const float FooterHeight = 48f;

        /// <summary>信纸内边距（纸边到正文）</summary>
        private const float PaperPad = 14f;

        /// <summary>滚动视图 id（全局唯一，0x7A41 段为本窗口保留）</summary>
        private const int ScrollIdChoices = 0x7A41;

        /// <summary>关联的事件信（持有 pawn / 候选列表 / 事件 key）</summary>
        private readonly QING_EventTraitLetter letter;

        /// <summary>当前选中的特性</summary>
        private Trait chosenTrait;

        /// <summary>滚动条相关</summary>
        private Vector2 scrollPosition;

        public override Vector2 InitialSize => new(Math.Min(948f, UI.screenWidth - 16f), Math.Min(680f, UI.screenHeight - 16f));

        protected override float Margin => QingMailTheme.MailMargin;

        public Dialog_EventTraitChoices(QING_EventTraitLetter letter) : base(new QingMailWindowDrawing())
        {
            this.letter = letter;
            chosenTrait = letter.choices?.FirstOrDefault(t => !IsTraitOwned(t));

            // 弹窗强制暂停游戏，保证玩家从容选择
            forcePause = true;
            absorbInputAroundWindow = true;

            // 确认由 OK 按钮手动处理
            closeOnAccept = false;
            // 取消行为由 allowCancel 决定：允许取消则关闭弹窗保留信；否则不可关闭必须选择
            closeOnCancel = letter.allowCancel || chosenTrait == null;
        }

        // ═══════════════════════════════════════════════════════════
        // 主绘制
        // ═══════════════════════════════════════════════════════════

        public override void DoWindowContents(Rect inRect)
        {
            if (letter?.pawn == null || letter.choices == null || letter.choices.Count == 0)
            {
                // 防御：数据失效（如信被异常清理），直接关闭
                Close();
                return;
            }

            // 延迟领取后所有候选都已拥有时，只允许退回信箱，不核销奖励。
            if (chosenTrait != null && IsTraitOwned(chosenTrait))
                chosenTrait = letter.choices.FirstOrDefault(t => !IsTraitOwned(t));
            closeOnCancel = letter.allowCancel || chosenTrait == null;
            if (Ready && inRect.width >= 400f-2*Margin && inRect.height >= 360f-2*Margin)
            {
                DrawDestiny(inRect);
                return;
            }

            // ---- ① 顶部烫金绶带（压在信封纸顶沿，横跨整个内容宽度） ----
            Rect ribbon = new(inRect.x, inRect.y, inRect.width, QingMailTheme.RibbonHeight);
            QingMailWindowDrawing.DrawRibbonBanner(ribbon, letter.Label);

            // ---- ② 信纸本体 ----
            float paperTop = ribbon.yMax + 10f;
            float paperHeight = inRect.yMax - paperTop - FooterHeight;
            if (paperHeight < 80f)
            {
                paperHeight = 80f;
            }

            Rect paper = new(inRect.x, paperTop, inRect.width, paperHeight);
            QingMailWindowDrawing.DrawLetterPaper(paper, true);

            // 纸内区：底部再收 26px，给右下角火漆印章让位（正文不压章）
            Rect inner = paper.ContractedBy(PaperPad);
            inner.height -= 26f;

            if (inner.width > 40f && inner.height > 40f)
            {
                DrawLetterBody(inner);
            }

            // ---- ③ 底部蜡封按钮 ----
            DrawFooter(new Rect(inRect.x, inRect.yMax - FooterHeight + 8f, inRect.width, FooterHeight - 8f));
        }

        private QingTraitCardDrawing.Card[] cards;
        private LoadedLanguage cardLanguage;
        private string letterBody, recipient, eventTitle;

        private void DrawDestiny(Rect area)
        {
            if (cards == null || cardLanguage != LanguageDatabase.activeLanguage)
            {
                cardLanguage = LanguageDatabase.activeLanguage;
                cards = letter.choices.Select(t => new QingTraitCardDrawing.Card(t)).ToArray();
                letterBody = RichColorTagRegex.Replace(letter.Text.Resolve(), NameInkTag);
                recipient = "QING_Mail_Recipient".Translate(letter.pawn.Named("PAWN")).Resolve().StripTags();
                eventTitle = letter.Label.ToString().StripTags();
            }

            using var scope = QingUI.With(Color.white, GameFont.Small, TextAnchor.UpperLeft);
            float width = area.width;
            float banner = Math.Min(490f, width * .66f);
            float header = Math.Max(48f, banner * .166f);
            Rect ribbon = new(area.center.x-banner/2, area.y-6, banner, header);
            Paint(ribbon, Ribbon, Color.white);
            float star = header * .25f;
            Paint(new Rect(ribbon.x+banner*.215f-star/2,ribbon.y+header*.28f,star,star), Star, Color.white);
            Paint(new Rect(ribbon.x+banner*.785f-star/2,ribbon.y+header*.28f,star,star), Star, Color.white);
            Line(new Rect(ribbon.x+banner*.25f,ribbon.y+2,banner*.50f,header*.75f),
                "QING_Mail_Title".Translate().ToString(), Cream, GameFont.Medium);
            bool canDelay = closeOnCancel;
            if (canDelay && CloseIcon != null)
            {
                Rect close = new(area.xMax-36,area.y+4,32,32);
                Paint(close, CloseIcon, Mouse.IsOver(close) ? Color.white : Cream);
                TooltipHandler.TipRegion(close, "QING_Event_Delay_Desc".Translate());
                if (Widgets.ButtonInvisible(close)) { CancelSelection(); return; }
            }

            Rect viewport = new(area.x+14, ribbon.yMax+2, width-28, area.yMax-ribbon.yMax-66);
            int columns = Math.Min(cards.Length, Math.Clamp((int)(viewport.width / 218f), 1, 3));
            int rows = (cards.Length + columns - 1) / columns;
            float contentWidth = viewport.width - QingTheme.ScrollbarW;
            float portrait = Math.Clamp(contentWidth*.135f, 78f, 118f);
            float bodyX = portrait + 16f;
            float bodyWidth = contentWidth - bodyX - 14f;
            float titleHeight = Text.CalcHeight(eventTitle, bodyWidth) + 3f;
            float intro = Math.Max(portrait, 32f + titleHeight + Text.CalcHeight(letterBody, bodyWidth));
            float top = intro + 48f;
            float cardW = Math.Min(280f, Math.Min((contentWidth-20f)/columns-16f,
                Math.Max(184f, (viewport.height-top-12f)*.8f)));
            float cardH = cardW * 1.25f;
            float total = top + rows*(cardH+16f)-6;
            bool scroll = total > viewport.height;
            if (scroll) QingUIScroll.Begin(viewport, ref scrollPosition, new Rect(0,0,contentWidth,total), ScrollIdChoices);
            else
            {
                scrollPosition = Vector2.zero;
                Widgets.BeginGroup(viewport);
            }
            try
            {
                float offset = scroll ? 0 : QingTheme.ScrollbarW/2;
                float mid = offset + contentWidth/2;
                float py = (intro-portrait)/2;
                Paint(new Rect(offset+contentWidth-184,0,184,108), Compass, new Color(1,1,1,.32f));
                if (Event.current.type == EventType.Repaint)
                    Paint(new Rect(offset+portrait*.13f,py+portrait*.13f,portrait*.74f,portrait*.74f),
                        PortraitsCache.Get(letter.pawn, new Vector2(108,108), Rot4.South), Color.white);
                Paint(new Rect(offset,py+portrait*.057f,portrait,portrait*.886f), Portrait, Color.white);
                float tx = offset + bodyX;
                Line(new Rect(tx,0,bodyWidth,30),recipient,Ink,GameFont.Medium,TextAnchor.MiddleLeft);
                DrawInkLabel(new Rect(tx,32,bodyWidth,titleHeight),eventTitle,QingMailTheme.Ribbon);
                DrawInkLabel(new Rect(tx,32+titleHeight,bodyWidth,intro),letterBody,Ink);
                float rule = Math.Min(236f,mid-104f);
                Paint(new Rect(mid-rule-96,intro+15,rule,10),Divider,Color.white);
                Paint(new Rect(mid+96,intro+15,rule,10),Divider,Color.white);
                Line(new Rect(mid-94,intro,188,39),"QING_Mail_Choose".Translate().ToString(),Ink,GameFont.Medium);

                for (int i=0; i<cards.Length; i++)
                {
                    int row = i/columns;
                    int count = Math.Min(columns,cards.Length-row*columns);
                    float cx = mid + (i%columns - (count-1)*.5f)*(cardW+16f);
                    Rect r = new(cx-cardW/2,top+row*(cardH+16f),cardW,cardH);
                    if (r.yMax < scrollPosition.y-12 || r.y > scrollPosition.y+viewport.height+12) continue;
                    var trait = letter.choices[i];
                    bool owned = IsTraitOwned(trait);
                    bool hover = Mouse.IsOver(r);
                    Rect visual = r;
                    if (hover && !owned) visual.y -= 3f;
                    Rect nameRect = DrawCard(visual,cards[i],!owned && trait == chosenTrait,hover,owned);
                    HandleChoice(r, nameRect, trait, owned);
                }
            }
            finally
            {
                if (scroll) QingUIScroll.End();
                else Widgets.EndGroup();
            }

            float bw = Math.Min(228f,(width-52f)*.47f);
            float y = area.yMax-54f;
            Paint(new Rect(area.center.x-12,y+12,24,24), Star, Color.white);
            if (canDelay && MailButton(new Rect(area.center.x-bw-24,y,bw,46),false,true))
            {
                CancelSelection();
                return;
            }
            if (MailButton(new Rect(area.center.x+24,y,bw,46),true,chosenTrait != null && !IsTraitOwned(chosenTrait)))
                ConfirmSelection();
        }

        private static bool MailButton(Rect rect, bool primary, bool enabled)
        {
            var tint = !enabled ? new Color(.65f,.65f,.65f,.75f) : Mouse.IsOver(rect) ? Color.white : new Color(.94f,.94f,.94f);
            Paint(rect,primary ? Primary : Secondary,tint);
            Line(rect.ContractedBy(6f),(primary ? "QING_Mail_Accept" : "QING_Mail_Later").Translate().ToString(),
                primary ? Cream : Ink,GameFont.Medium);
            TooltipHandler.TipRegion(rect,(primary ? "QING_Mail_ConfirmDesc" : "QING_Event_Delay_Desc").Translate());
            return enabled && Widgets.ButtonInvisible(rect);
        }

        /// <summary>
        /// 信纸内部：收件人行 → 分隔 → 正文 → 选择提示 → 候选列表（可滚动）。
        /// </summary>
        private void DrawLetterBody(Rect inner)
        {
            Text.Font = GameFont.Small;
            float y = inner.y;

            // ── 收件人抬头：不用信纸材质，改成一块深褐压印条 ──
            // 名字是游戏固定的棕金色（富文本自带 color），压在米黄纸上几乎糊掉；
            // 深色条一衬，棕金立刻读得出来，同时像信封上的收件人栏。
            string recipient = "QING_Mail_Recipient".Translate(letter.pawn.Named("PAWN")).Resolve();
            Rect heraldRect = new(inner.x, y, inner.width, 24f);
            Widgets.DrawBoxSolidWithOutline(heraldRect, QingMailTheme.HeraldBand,
                QingUI.Alpha(QingMailTheme.PaperHi, 0.22f), 1);
            Widgets.DrawBoxSolid(new Rect(heraldRect.x, heraldRect.y, 3f, heraldRect.height),
                QingMailTheme.Ribbon);
            QingUI.Label(
                new Rect(heraldRect.x + 12f, heraldRect.y, heraldRect.width - 24f, heraldRect.height),
                recipient, QingMailTheme.GildingBright, GameFont.Small, TextAnchor.MiddleLeft);
            y += 26f;

            // ── 分隔线（三段渐隐，比硬直线更"印刷"） ──
            QingUI.FadeLine(inner.x, y, inner.width, QingUI.Alpha(QingMailTheme.InkLine, 0.85f));
            y += 8f;

            // ── 信件正文 ──
            // 名字那层富文本色改成深棕，正文其余标记原样保留
            string descText = RichColorTagRegex.Replace(letter.Text.Resolve(), NameInkTag);
            float descHeight = Text.CalcHeight(descText, inner.width);
            DrawInkLabel(new Rect(inner.x, y, inner.width, descHeight), descText, QingMailTheme.Ink);

            y += descHeight + 10f;

            // ── 选择提示（次级墨色，比正文弱一档） ──
            string promptText = RichColorTagRegex.Replace(
                "QING_Event_ChooseTraitPrompt".Translate(letter.pawn.Named("PAWN")).Resolve(), NameInkTag);
            float promptHeight = Text.CalcHeight(promptText, inner.width);
            DrawInkLabel(new Rect(inner.x, y, inner.width, promptHeight), promptText, QingMailTheme.InkSoft);

            y += promptHeight + 12f;

            // ── 候选列表（占满剩余高度，超出则平滑滚动） ──
            float listHeight = inner.yMax - y;
            if (listHeight < ItemHeight)
            {
                return;
            }

            Rect listRect = new(inner.x, y, inner.width, listHeight);
            float viewHeight = letter.choices.Count * (ItemHeight + ItemGap);
            if (viewHeight < listRect.height)
            {
                viewHeight = listRect.height;
            }

            // 滚动内容用内容坐标系（原点 0,0，宽扣掉滚动条宽度），由 QingUIScroll 内部平移
            Rect viewRect = new(0f, 0f, listRect.width - QingTheme.ScrollbarW, viewHeight);
            QingUIScroll.Begin(listRect, ref scrollPosition, viewRect, ScrollIdChoices);

            float itemY = 0f;
            for (int i = 0; i < letter.choices.Count; i++)
            {
                DrawChoiceRow(new Rect(0f, itemY, viewRect.width, ItemHeight), letter.choices[i]);
                itemY += ItemHeight + ItemGap;
            }

            QingUIScroll.End();
        }

        /// <summary>
        /// 单个候选行：纸片卡 + 自绘单选圈 + 特性名 + 选中标记。
        /// 选中态 = 亮纸底 + 酒红左边条 + 酒红描边 + 右侧「已选」烫金字；
        /// 悬停态 = 纸色向 PaperHi 提亮（不用白色 Lerp，避免纸上泛灰）。
        /// </summary>
        private void DrawChoiceRow(Rect row, Trait trait)
        {
            // 候选是「发信时」的快照：玩家可能在延迟领取期间通过其他奖励/道具
            // 已获得该特性。此时若仍允许选中，确认后执行器会因 HasTrait 直接跳过，
            // 表现为「选了一个已有特性、奖励被静默吞掉」。
            bool alreadyOwned = IsTraitOwned(trait);
            bool selected = !alreadyOwned && chosenTrait == trait;
            bool hover = Mouse.IsOver(row);

            // 深色卡底：特性名自带颜色标签（白/灰/紫/绿都有），米黄纸底压不住浅色字，
            // 换成深牛皮色后任何颜色都能读出对比，同时与米黄信纸形成"贴在纸上的卡"层次。
            Color bg = selected ? QingMailTheme.RowBgSel : QingMailTheme.RowBg;
            if (hover && !selected)
            {
                bg = QingMailTheme.RowBgHover;
            }

            Widgets.DrawBoxSolidWithOutline(
                row, bg,
                selected ? QingMailTheme.Ribbon : QingUI.Alpha(QingMailTheme.PaperHi, 0.20f),
                selected ? 2 : 1);

            // 选中：左侧 3px 酒红竖条（与信封底部封边同色，视觉上成一套）
            if (selected)
            {
                Widgets.DrawBoxSolid(new Rect(row.x, row.y, 3f, row.height), QingMailTheme.Ribbon);
            }

            // 自绘单选圈（框 + 中心实心块；1.7 没有画圆的基础方法）
            DrawRadio(new Rect(row.x + 10f, row.center.y - 7f, 14f, 14f), selected);

            // 特性名
            QingUI.Label(
                new Rect(row.x + 34f, row.y, row.width - 110f, row.height), trait.LabelCap,
                selected ? QingMailTheme.RowText : QingUI.Alpha(QingMailTheme.RowText, 0.86f),
                GameFont.Small, TextAnchor.MiddleLeft);

            // 右侧「已选」烫金小字；已拥有的候选则标注为不可选，避免误触
            if (selected)
            {
                QingUI.Label(
                    new Rect(row.xMax - 72f, row.y, 62f, row.height),
                    "QING_Mail_Chosen".Translate(), QingMailTheme.GildingBright, GameFont.Tiny, TextAnchor.MiddleRight);
            }
            else if (alreadyOwned)
            {
                QingUI.Label(
                    new Rect(row.xMax - 96f, row.y, 86f, row.height),
                    "QING_Mail_AlreadyOwned".Translate(), QingUI.Alpha(QingMailTheme.RowText, 0.55f), GameFont.Tiny, TextAnchor.MiddleRight);
            }

            HandleChoice(row, row, trait, alreadyOwned);
        }

        private void HandleChoice(Rect row, Rect nameRect, Trait trait, bool alreadyOwned)
        {
            // 悬停提示 = 原版特性说明（「特性池：xxx」那行由
            // PatchManager_UI.Trait_TipString_Patch 统一补，这里不再重复拼）
            if (Mouse.IsOver(nameRect))
            {
                string traitTip = trait.TipString(letter.pawn);
                if (alreadyOwned)
                    traitTip += "\n\n" + "QING_Mail_AlreadyOwnedTip".Translate().ToString();
                TraitMechanismHover.Selection(nameRect, trait.def, trait.CurrentData, traitTip);
            }

            if (!alreadyOwned && Widgets.ButtonInvisible(row))
            {
                chosenTrait = trait;
            }
        }

        /// <summary>
        /// 该候选特性是否已经被目标角色拥有。
        /// 与奖励执行器 ExecuteTraitGiveReward 的判定保持一致（只比 Def，不比 degree）。
        /// </summary>
        private bool IsTraitOwned(Trait trait)
        {
            if (trait?.def == null || letter?.pawn?.story?.traits == null)
            {
                return false;
            }

            return letter.pawn.story.traits.HasTrait(trait.def);
        }

        /// <summary>
        /// 正文里的富文本色标签。游戏给角色名固定的是棕金色（NameFullColored），
        /// 压在米黄信纸上对比极低、几乎糊掉，所以这里只改名字那一层色值。
        /// </summary>
        private static readonly Regex RichColorTagRegex =
            new(@"<color=#[0-9A-Fa-f]{3,8}>", RegexOptions.Compiled);

        /// <summary>
        /// 名字在米黄信纸上的替代色：深藏蓝。
        /// 用棕/黑系都会和正文墨字糊成一类，藏蓝在米黄纸上是印刷品常用的第二色，
        /// 既保证对比，又能一眼看出「这是人名、不是正文」。
        /// </summary>
        private const string NameInkTag = "<color=#1B3A6B>";
        /// <summary>
        /// 画多行墨色文字。
        /// 单行文字走 QingUI.Label 已经正常，但多行（TextAnchor.UpperLeft）在 1.7 的
        /// ImGui 后端会丢掉 GUI.color、画成浅灰白 —— 这里把颜色同时写进
        /// Text.CurFontStyle.normal.textColor，让「取样式色」和「取 GUI.color」两条路径都被覆盖；
        /// 即便后端把两者相乘，得到的也只会更深，不会发白。
        /// </summary>
        private static void DrawInkLabel(Rect rect, string text, Color color)
        {
            GUIStyle style = Text.CurFontStyle;
            Color prevTextColor = style.normal.textColor;
            TextAnchor prevAnchor = Text.Anchor;
            Color prevGuiColor = GUI.color;

            style.normal.textColor = color;
            GUI.color = color;
            Text.Anchor = TextAnchor.UpperLeft;

            Widgets.Label(rect, text);

            style.normal.textColor = prevTextColor;
            GUI.color = prevGuiColor;
            Text.Anchor = prevAnchor;
        }

        /// <summary>自绘单选圈：未选＝空心方框，已选＝方框 + 中心实心块</summary>
        private static void DrawRadio(Rect rect, bool on)
        {
            // 深底适配：未选＝亮米白空心框；已选＝酒红底 + 亮金描边 + 金芯，像一枚小火漆印。
            Widgets.DrawBoxSolidWithOutline(
                rect,
                on ? QingMailTheme.Ribbon : QingUI.Alpha(QingMailTheme.RowBg, 0.55f),
                on ? QingMailTheme.GildingBright : QingMailTheme.RowText,
                1);

            if (on)
            {
                Widgets.DrawBoxSolid(rect.ContractedBy(4f), QingMailTheme.GildingBright);
            }
        }

        /// <summary>
        /// 底部按钮区：左「延迟拆阅」（次按钮，纸色），右「确认领取」（主按钮，酒红烫金）。
        /// </summary>
        private void DrawFooter(Rect area)
        {
            const float bw = 132f;
            const float bh = 32f;

            if (closeOnCancel)
            {
                Rect delayRect = new(area.x, area.y, bw, bh);
                if (QingMailWindowDrawing.DrawWaxButton(delayRect, "QING_Event_Delay".Translate(), false))
                {
                    CancelSelection();
                }

                TooltipHandler.TipRegion(delayRect, "QING_Event_Delay_Desc".Translate());
            }

            Rect okRect = new(area.xMax - bw, area.y, bw, bh);
            if (QingMailWindowDrawing.DrawWaxButton(okRect, "OK".Translate(), true) && chosenTrait != null && !IsTraitOwned(chosenTrait))
            {
                ConfirmSelection();
            }

            TooltipHandler.TipRegion(okRect, "QING_Mail_ConfirmDesc".Translate());
        }

        // ═══════════════════════════════════════════════════════════
        // 业务逻辑（与原实现完全一致，仅排版变化）
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 确认选择：桥接通用奖励执行器发放所选特性；核实到手后才核销信件并关闭。
        /// 未到手时保留信件，避免「发信已锁定冷却 / 一生一次」被无奖励消耗。
        /// </summary>
        private void ConfirmSelection()
        {
            if (chosenTrait?.def == null || letter?.pawn == null)
            {
                Close();
                return;
            }

            // 防御：目标在弹窗打开期间死亡/销毁则放弃发放并移除信
            if (letter.pawn.Dead || letter.pawn.Destroyed)
            {
                Find.LetterStack.RemoveLetter(letter);
                Close();
                return;
            }

            try
            {
                // 构造 TraitGive 奖励，桥接 QING_TraitRewardExecutor 统一发放（含防重复/日志/消息）
                var rewards = new List<TraitRewardConfig>
                {
                    new() {
                        rewardType = TraitRewardType.TraitGive,
                        target = TraitRewardTarget.Self,
                        traitDef = chosenTrait.def,
                        traitDegree = chosenTrait.Degree
                    }
                };
                QING_TraitRewardExecutor.ExecuteRewardListSimple(rewards, letter.pawn);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_EventSystem] 事件特性发放异常: {ex}");
            }

            // 复核「特性是否真的到手」，再核销信件。
            // 执行器遇到已有同 Def 特性会静默跳过，异常也可能只在内部记日志；
            // 而发信时已 RecordTriggerState 锁定冷却/一生一次，核销后无法补发，
            // 因此失败必须保留信件，让玩家可以换一个候选或稍后再领。
            if (letter?.pawn?.story?.traits?.HasTrait(chosenTrait.def) != true)
            {
                Messages.Message(
                    "QING_Mail_TraitNotGranted".Translate(chosenTrait.def.label),
                    letter?.pawn,
                    MessageTypeDefOf.RejectInput,
                    false);
                return;
            }

            // 已处理完：标记信为已处理（历史中再点开仅只读展示），并移除信件
            letter.processed = true;
            Find.LetterStack.RemoveLetter(letter);
            Close();
        }

        /// <summary>
        /// 延迟选择：关闭弹窗，信件保留（可稍后再开）
        /// </summary>
        private void CancelSelection()
        {
            Close();
        }
    }
}
