using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>触类旁通的即时分配面板。余额和技能实时读取，窗口仅保存排序和短暂的升级反馈。</summary>
    public class Window_QING_CLPT : Window_QingBase
    {
        private const float RowHeight = 34f;
        private const float HeaderHeight = 134f;
        private const float FooterHeight = 68f;
        private static readonly Color Panel = new(0.09f, 0.14f, 0.16f);
        private static readonly Color Track = new(0.19f, 0.26f, 0.29f);
        private static readonly Color Cyan = new(0.35f, 0.79f, 0.84f);
        private static readonly Color Gold = new(0.90f, 0.74f, 0.41f);
        private static readonly Color Mint = new(0.51f, 0.84f, 0.63f);
        private static readonly Color Muted = new(0.65f, 0.72f, 0.76f);
        private SkillDef lastInvested;
        private long flashUntil;
        private Vector2 compactScroll;

        /// <summary>原版技能面板的固定顺序（未列出的技能追加在末尾）</summary>
        private static readonly string[] PreferredSkillOrder =
        {
            "Shooting", "Melee", "Construction", "Mining", "Cooking", "Plants",
            "Animals", "Crafting", "Artistic", "Medical", "Social", "Intellectual"
        };

        private readonly Pawn pawn;

        /// <summary>窗口生命周期内的技能排序缓存（关闭窗口即释放，不会跨存档残留）</summary>
        private List<SkillDef> orderedSkills;

        public Window_QING_CLPT(Pawn pawn)
        {
            this.pawn = pawn;
            absorbInputAroundWindow = true;
            closeOnAccept = false;
            closeOnCancel = true;

            // 覆盖基类 Window_QingBase 的 forcePause = true：
            // 分配经验时游戏继续跑，玩家可以一边看池子一边观察角色干活。
            // 原版 Window.PostOpen 读的就是这个字段，构造函数里改掉即可，
            // 不需要额外补丁（1.7 下它是 public field，不是虚属性）。
            forcePause = false;
        }

        public override string WindowTitle => "QING_CLPT_Window_Title".Translate().ToString();

        public override Vector2 InitialSize => new(844f, 720f);

        public override void DoWindowContents(Rect inRect)
        {
            if (pawn == null || pawn.Dead)
            {
                Close();
                return;
            }

            CLPTPoolData pool = GameComponent_QING_CLPTManager.Instance?.TryGet(pawn);
            if (pool == null)
            {
                DrawEmptyState(inRect, "QING_CLPT_Empty_NoPool".Translate().ToString());
                return;
            }

            inRect.height -= Window.CloseButSize.y + 6f;
            if (inRect.height <= 0f) return;
            var oldFont = Text.Font;
            var oldAnchor = Text.Anchor;
            var oldColor = GUI.color;
            bool oldWrap = Text.WordWrap;
            // 极小窗口改为整页滚动，避免列重叠或把重置按钮挤到原版关闭按钮下面。
            bool compact = inRect.width < 700f || inRect.height < HeaderHeight + FooterHeight + 3 * RowHeight;
            try
            {
                Text.WordWrap = false;
                GUI.color = Color.white;
                var skills = GetOrderedSkills();
                float rowsHeight = skills.Count * RowHeight;
                Rect page = inRect;
                if (compact)
                {
                    page = new(0, 0, System.Math.Max(700f, inRect.width - 20f), HeaderHeight + rowsHeight + FooterHeight);
                    Widgets.BeginScrollView(inRect, ref compactScroll, page);
                }
                DrawHeader(page, pool, skills);
                Rect list = new(page.x, page.y + HeaderHeight, page.width, page.height - HeaderHeight - FooterHeight);
                Rect view = new(0, 0, list.width - 20f, rowsHeight);
                if (!compact) Widgets.BeginScrollView(list, ref scrollPosition, view);
                for (int i = 0; i < skills.Count; i++)
                {
                    Rect row = new(compact ? list.x : 0, (compact ? list.y : 0) + i * RowHeight, view.width, RowHeight);
                    DrawSkillRow(row, skills[i], pool, i % 2 == 0);
                }
                if (!compact) Widgets.EndScrollView();
                DrawFooter(new(page.x, page.yMax - FooterHeight, page.width, FooterHeight), pool);
                if (compact) Widgets.EndScrollView();
            }
            finally
            {
                Text.WordWrap = oldWrap;
                Text.Font = oldFont;
                Text.Anchor = oldAnchor;
                GUI.color = oldColor;
            }
        }

        private static void Caption(Rect rect, string value, Color color,
            TextAnchor anchor = TextAnchor.MiddleLeft, GameFont font = GameFont.Small)
        {
            Text.Font = font;
            Text.Anchor = anchor;
            GUI.color = color;
            Widgets.Label(rect, value);
            GUI.color = Color.white;
        }

        private static string Xp(float value) => System.MathF.Floor(value).ToString("N0");

        // 与 TryGrantNextLevel 一致，基础等级不含天赋修正。
        private static float Price(SkillRecord record) =>
            record == null || record.TotallyDisabled || record.levelInt >= SkillRecord.MaxLevel
                ? 0f : SkillRecord.XpRequiredToLevelUpFrom(record.levelInt);

        private void DrawHeader(Rect page, CLPTPoolData pool, List<SkillDef> skills)
        {
            float x = page.x, y = page.y, w = page.width;
            int ready = 0;
            foreach (SkillDef skill in skills)
            {
                float price = Price(pawn.skills?.GetSkill(skill));
                if (price > 0 && pool.poolXp >= price) ready++;
            }
            Caption(new(x, y, w - 240, 32), WindowTitle + "   /   " + pawn.LabelShortCap.ToString(),
                Color.white, TextAnchor.MiddleLeft, GameFont.Medium);
            Caption(new(page.xMax - 232, y, 200, 32), "QING_CLPT_Header_Ready".Translate(ready).ToString(),
                Mint, TextAnchor.MiddleRight);

            int level = pool.EffectiveLevel;
            float remaining = pool.poolXp;
            for (int i = 0; i < level; i++) remaining -= SkillRecord.XpRequiredToLevelUpFrom(i);
            float next = level < SkillRecord.MaxLevel ? SkillRecord.XpRequiredToLevelUpFrom(level) : 0f;
            float fraction = next > 0 ? System.Math.Clamp(remaining / next, 0f, 1f) : 1f;
            float a = w * 0.39f, b = w * 0.34f;
            DrawMetric(new(x, y + 36, a - 4, 64), "QING_CLPT_Header_Available".Translate().ToString(),
                Xp(pool.poolXp) + " XP", Cyan);
            Rect equivalent = new(x + a, y + 36, b - 4, 64);
            DrawMetric(equivalent, "QING_CLPT_Header_Level".Translate().ToString(), level.ToString(), Cyan);
            Rect track = new(equivalent.x + 58, equivalent.y + 40, equivalent.width - 72, 7);
            Widgets.DrawBoxSolid(track, Track);
            track.width *= fraction;
            if (track.width > 0) Widgets.DrawBoxSolid(track, Cyan);
            if (Mouse.IsOver(equivalent))
                TooltipHandler.TipRegion(equivalent, "QING_CLPT_Header_Explain".Translate().ToString() + "\n" +
                    (next > 0 ? Xp(remaining) + " / " + Xp(next) + " XP" : "QING_CLPT_Row_Max".Translate().ToString()));
            DrawMetric(new(x + a + b, y + 36, w - a - b, 64), "QING_CLPT_Header_Granted".Translate().ToString(),
                "+" + pool.TotalGrantedLevels, Gold);

            var c = GetColumns(new Rect(x, y + 102, w - 20, 30));
            Caption(c.Name, "QING_CLPT_Col_Skill".Translate().ToString(), Muted);
            Caption(c.Bar, "QING_CLPT_Col_Level".Translate().ToString(), Muted);
            Caption(c.Granted, "QING_CLPT_Col_Granted".Translate().ToString(), Gold, TextAnchor.MiddleCenter);
            Caption(c.Cost, "QING_CLPT_Col_Cost".Translate().ToString(), Muted, TextAnchor.MiddleRight);
        }

        private static void DrawMetric(Rect rect, string label, string value, Color accent)
        {
            Widgets.DrawBoxSolid(rect, Panel);
            Widgets.DrawBoxSolid(new(rect.x, rect.y, 3, rect.height), accent);
            Caption(new(rect.x + 14, rect.y + 3, rect.width - 20, 24), label, Muted);
            Caption(new(rect.x + 14, rect.y + 24, rect.width - 20, 36), value, accent,
                TextAnchor.MiddleLeft, GameFont.Medium);
        }

        private static (Rect Name, Rect Level, Rect Bar, Rect Granted, Rect Cost, Rect Action)
            GetColumns(Rect row) => (
                new(row.x + 8, row.y, 126, row.height),
                new(row.x + 160, row.y, 32, row.height),
                new(row.x + 200, row.y, row.width - 486, row.height),
                new(row.xMax - 280, row.y, 76, row.height),
                new(row.xMax - 204, row.y, 92, row.height),
                new(row.xMax - 100, row.y + 3, 96, row.height - 6));

        private void DrawSkillRow(Rect row, SkillDef skill, CLPTPoolData pool, bool alternate)
        {
            var c = GetColumns(row);
            SkillRecord record = pawn.skills?.GetSkill(skill);
            bool disabled = record == null || record.TotallyDisabled;
            float cost = Price(record);
            bool ready = cost > 0 && pool.poolXp >= cost;
            bool preview = ready && Mouse.IsOver(c.Action);
            bool flash = lastInvested == skill && System.Environment.TickCount64 < flashUntil;
            if (alternate) Widgets.DrawBoxSolid(row, Panel);
            if (Mouse.IsOver(row)) Widgets.DrawHighlight(row);

            string name = string.IsNullOrEmpty(skill.skillLabel) ? skill.LabelCap.ToString() : skill.skillLabel.CapitalizeFirst();
            Text.Font = GameFont.Small;
            string shortName = name.Truncate(c.Name.width);
            Caption(c.Name, shortName, disabled ? Muted : Color.white);
            if (shortName != name) TooltipHandler.TipRegion(c.Name, name);
            if (!disabled && record.passion != Passion.None)
                GUI.DrawTexture(new Rect(c.Name.xMax, row.y + 6, 22, 22),
                    record.passion == Passion.Major ? SkillUI.PassionMajorIcon : SkillUI.PassionMinorIcon);

            int level = disabled ? 0 : record.levelInt;
            Caption(c.Level, disabled ? "—" : level.ToString(), flash ? Gold : Color.white, TextAnchor.MiddleCenter);
            float step = c.Bar.width / SkillRecord.MaxLevel;
            for (int i = 0; i < SkillRecord.MaxLevel; i++)
            {
                bool lit = (preview && i == level) || (flash && i == level - 1);
                Color fill = lit ? Gold : i < level ? Cyan : Track;
                float height = disabled ? 2 : lit ? 18 : 12;
                Widgets.DrawBoxSolid(new(c.Bar.x + i * step, row.y + (row.height - height) / 2,
                    step - (i % 5 == 4 ? 3 : 1), height), fill);
            }

            int granted = pool.GetGranted(skill);
            if (granted > 0)
                Widgets.DrawBoxSolid(new(c.Granted.x + 10, row.y + 5, c.Granted.width - 20, 24), new Color(.28f, .23f, .14f));
            Caption(c.Granted, granted > 0 ? "+" + granted : "—", granted > 0 ? Gold : Muted, TextAnchor.MiddleCenter);
            Caption(c.Cost, cost > 0 ? Xp(cost) : "—", ready ? Color.white : Muted, TextAnchor.MiddleRight);

            if (ready)
            {
                Widgets.DrawBoxSolid(c.Action, preview ? Mint : new Color(.13f, .30f, .25f));
                Caption(c.Action, "QING_CLPT_Btn_Invest".Translate().ToString() + " +1",
                    preview ? Panel : Mint, TextAnchor.MiddleCenter);
                if (preview)
                    TooltipHandler.TipRegion(c.Action, "QING_CLPT_Row_Preview".Translate(level, level + 1, Xp(pool.poolXp - cost)).ToString());
                if (Widgets.ButtonInvisible(c.Action)) InvestIn(skill, pool);
            }
            else if (cost > 0)
            {
                string missing = System.MathF.Ceiling(cost - pool.poolXp).ToString("N0");
                Caption(c.Action, "QING_CLPT_Row_Short".Translate(missing).ToString(), Muted, TextAnchor.MiddleCenter, GameFont.Tiny);
            }
            else
            {
                Caption(c.Action, (disabled ? "QING_CLPT_Row_Disabled" : "QING_CLPT_Row_Max").Translate().ToString(),
                    disabled ? Muted : Cyan, TextAnchor.MiddleCenter);
            }
        }

        private void DrawFooter(Rect rect, CLPTPoolData pool)
        {
            Widgets.DrawBoxSolid(new(rect.x, rect.y, rect.width, 1), Track);
            float w = rect.width - 184;
            Caption(new(rect.x + 6, rect.y + 5, w / 2, 28),
                "QING_CLPT_Footer_Spent".Translate(Xp(pool.spentXp)).ToString(), Gold);
            Caption(new(rect.x + 6 + w / 2, rect.y + 5, w / 2, 28),
                "QING_CLPT_Footer_Refund".Translate(Xp(pool.spentXp * CLPTPoolData.RefundRate)).ToString(), Mint);
            Caption(new(rect.x + 6, rect.y + 33, w, 28),
                "QING_CLPT_Footer_Hint".Translate((CLPTPoolData.RefundRate * 100f).ToString("F0")).ToString(),
                Muted, TextAnchor.MiddleLeft, GameFont.Tiny);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            if (DrawDangerButton(new(rect.xMax - 166, rect.y + 16, 160, 34), "QING_CLPT_Btn_Reset".Translate().ToString()))
                ResetAll(pool);
        }

        // ==================== 交互 ====================

        private void InvestIn(SkillDef skillDef, CLPTPoolData pool)
        {
            if (pool.TryGrantNextLevel(pawn, skillDef, out float cost, out string failKey))
            {
                lastInvested = skillDef;
                flashUntil = System.Environment.TickCount64 + 550;
                Messages.Message(
                    "QING_CLPT_Msg_Invested".Translate(skillDef.LabelCap.ToString(), Xp(cost)).ToString(),
                    MessageTypeDefOf.PositiveEvent,
                    false);
                return;
            }

            if (!string.IsNullOrEmpty(failKey))
            {
                Messages.Message(failKey.Translate().ToString(), MessageTypeDefOf.RejectInput, false);
            }
        }

        private void ResetAll(CLPTPoolData pool)
        {
            float refund = pool.RefundAndReset();
            lastInvested = null;
            Messages.Message(
                "QING_CLPT_Msg_Reset".Translate(Xp(refund)).ToString(),
                MessageTypeDefOf.NeutralEvent,
                false);
        }

        // ==================== 技能排序 ====================

        private List<SkillDef> GetOrderedSkills()
        {
            if (orderedSkills != null) return orderedSkills;

            orderedSkills = new List<SkillDef>();
            List<SkillDef> all = DefDatabase<SkillDef>.AllDefsListForReading;

            // 先按原版面板顺序排，其余（Mod 新增技能）按 Def 加载顺序追加
            for (int i = 0; i < PreferredSkillOrder.Length; i++)
            {
                SkillDef found = all.Find(d => d.defName == PreferredSkillOrder[i]);
                if (found != null) orderedSkills.Add(found);
            }
            for (int i = 0; i < all.Count; i++)
            {
                if (!orderedSkills.Contains(all[i])) orderedSkills.Add(all[i]);
            }
            return orderedSkills;
        }
    }
}
