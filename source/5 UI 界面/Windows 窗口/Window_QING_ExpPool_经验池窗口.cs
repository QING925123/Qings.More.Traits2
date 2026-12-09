using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 经验池分配窗口 —— 把池中经验手工分配给 12 个技能（简化版加点面板）
    ///
    /// 【交互设计】
    /// 单列表、每行一个技能、一个 [加点] 按钮，点了立刻生效、立刻反馈。
    /// 刻意不做「先分配 → 待确认清单 → 写回」的三段式：那套流程适合《博德之门3》
    /// 那种一次性大额加点，而本特性是持续小额积累，每次只加一级，多一步确认只会烦人。
    ///
    /// 【为什么不做 20 级内标记】
    /// 见 <see cref="Hediff_QING_ExpPool"/> 类注释。
    ///
    /// 【性能】
    /// 每帧构建一次技能列表（12 项），行内不分配闭包，高亮改为直绘，
    /// 避免 Win 平台 IMGUI 重绘时的 GC 抖动。
    /// </summary>
    public class Window_QING_ExpPool : Window_QingBase
    {
        private const float RowHeight = 32f;
        private const float HeaderHeight = 104f;
        private const float FooterHeight = 44f;

        /// <summary>原版技能面板的固定顺序（未列出的技能追加在末尾）</summary>
        private static readonly string[] PreferredSkillOrder =
        {
            "Shooting", "Melee", "Construction", "Mining", "Cooking", "Plants",
            "Animals", "Crafting", "Artistic", "Medical", "Social", "Intellectual"
        };

        private readonly Pawn pawn;
        private readonly Hediff_QING_ExpPool pool;

        /// <summary>窗口生命周期内的技能排序缓存（关闭窗口即释放，不会跨存档残留）</summary>
        private List<SkillDef> orderedSkills;

        public Window_QING_ExpPool(Pawn pawn, Hediff_QING_ExpPool pool)
        {
            this.pawn = pawn;
            this.pool = pool;
            absorbInputAroundWindow = true;
            closeOnAccept = false;
            closeOnCancel = true;
        }

        public override string WindowTitle => "QING_ExpPool_Window_Title".Translate().ToString();

        public override Vector2 InitialSize => new Vector2(760f, 660f);

        // ==================== 布局 ====================

        public override void DoWindowContents(Rect inRect)
        {
            // 角色或池子失效（读档中、角色死亡）时直接关窗，避免空引用
            if (pawn == null || pool == null || pawn.Dead)
            {
                Close();
                return;
            }

            Rect headerRect = new Rect(inRect.x, inRect.y, inRect.width, HeaderHeight);
            DrawHeader(headerRect);

            Rect footerRect = new Rect(inRect.x, inRect.yMax - FooterHeight, inRect.width, FooterHeight);
            DrawFooter(footerRect);

            Rect listRect = new Rect(
                inRect.x,
                headerRect.yMax + 6f,
                inRect.width,
                footerRect.y - 6f - (headerRect.yMax + 6f));
            DrawSkillList(listRect);
        }

        private void DrawHeader(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            Rect inner = rect.ContractedBy(10f);
            const float lineH = 26f;

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;

            Widgets.Label(
                new Rect(inner.x, inner.y, inner.width, lineH),
                "QING_ExpPool_Header_Pool".Translate(Mathf.Max(0f, pool.poolXp).ToString("F0")).ToString());

            Widgets.Label(
                new Rect(inner.x, inner.y + lineH, inner.width, lineH),
                "QING_ExpPool_Header_Effective".Translate(pool.EffectiveLevel, pool.TotalGrantedLevels).ToString());

            HediffComp_QING_ExpPoolDecay decayComp = pool.GetComp<HediffComp_QING_ExpPoolDecay>();
            float decayPerInterval = decayComp != null
                ? decayComp.LastDecayPerInterval
                : Hediff_QING_ExpPool.ComputeDecayPerInterval(pawn, pool.DecayReferenceLevel);

            string decayLine = decayPerInterval <= 0f
                ? "QING_ExpPool_Header_DecayNone".Translate().ToString()
                : "QING_ExpPool_Header_Decay".Translate(decayPerInterval.ToString("F1")).ToString();

            Widgets.Label(new Rect(inner.x, inner.y + lineH * 2f, inner.width, lineH), decayLine);
        }

        private void DrawSkillList(Rect outRect)
        {
            List<SkillDef> skills = GetOrderedSkills();
            float contentHeight = skills.Count * RowHeight + 4f;
            Rect viewRect = new Rect(0f, 0f, outRect.width - 20f, contentHeight);

            Widgets.BeginScrollView(outRect, ref scrollPosition, viewRect);

            float y = 0f;
            for (int i = 0; i < skills.Count; i++)
            {
                SkillDef skill = skills[i];
                Rect row = new Rect(0f, y, viewRect.width, RowHeight);
                // 隔行底色 + 悬停高亮改为直绘，避免 DrawDataRow 的闭包分配
                if (i % 2 == 0) Widgets.DrawLightHighlight(row);
                if (Mouse.IsOver(row)) Widgets.DrawHighlight(row);
                DrawSkillRow(row, skill);
                y += RowHeight;
            }

            Widgets.EndScrollView();
        }

        private void DrawSkillRow(Rect row, SkillDef skillDef)
        {
            SkillRecord record = pawn.skills?.GetSkill(skillDef);

            const float labelW = 160f;
            const float levelW = 60f;
            const float grantedW = 84f;
            const float costW = 100f;
            const float btnW = 96f;

            float x = row.x + 6f;

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;

            // 技能名
            string label = string.IsNullOrEmpty(skillDef.skillLabel)
                ? skillDef.LabelCap.ToString()
                : skillDef.skillLabel.CapitalizeFirst();
            Widgets.Label(new Rect(x, row.y, labelW, row.height), label);
            x += labelW;

            // 当前基础等级
            string levelText = record == null ? "-" : record.levelInt.ToString();
            Widgets.Label(new Rect(x, row.y, levelW, row.height), levelText);
            x += levelW;

            // 本池子已授予的层数
            int granted = pool.GetGranted(skillDef);
            Widgets.Label(new Rect(x, row.y, grantedW, row.height), granted > 0 ? "+" + granted : "—");
            x += grantedW;

            // 下一级所需经验 / 是否可点
            bool canInvest = false;
            string costText = "—";
            float need = 0f;
            if (record != null && !record.TotallyDisabled && record.levelInt < SkillRecord.MaxLevel)
            {
                need = SkillRecord.XpRequiredToLevelUpFrom(record.levelInt);
                if (need > 0f)
                {
                    costText = need.ToString("F0");
                    canInvest = pool.poolXp >= need;
                }
            }

            GUI.color = canInvest ? Color.white : new Color(0.65f, 0.65f, 0.65f);
            Widgets.Label(new Rect(x, row.y, costW, row.height), costText);
            GUI.color = Color.white;
            x += costW;

            // 加点按钮（不可点时置灰，不用 disabledReason 弹提示，避免每帧重建）
            Rect btnRect = new Rect(x, row.y + 4f, btnW, row.height - 8f);
            if (Widgets.ButtonText(btnRect, "QING_ExpPool_Btn_Invest".Translate().ToString(), true, true, canInvest))
            {
                InvestIn(skillDef);
            }

            Text.Anchor = TextAnchor.UpperLeft;
        }

        private void DrawFooter(Rect rect)
        {
            const float btnW = 210f;

            Rect resetRect = new Rect(rect.x, rect.y + 4f, btnW, 32f);
            if (DrawDangerButton(resetRect, "QING_ExpPool_Btn_Reset".Translate().ToString()))
            {
                ResetAll();
            }

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = new Color(0.75f, 0.75f, 0.75f);
            Widgets.Label(
                new Rect(resetRect.xMax + 10f, rect.y, rect.width - btnW - 10f, rect.height),
                "QING_ExpPool_Footer_Hint".Translate((Hediff_QING_ExpPool.RefundRate * 100f).ToString("F0")).ToString());
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        // ==================== 交互 ====================

        private void InvestIn(SkillDef skillDef)
        {
            if (pool.TryGrantNextLevel(skillDef, out float cost, out string failKey))
            {
                Messages.Message(
                    "QING_ExpPool_Msg_Invested".Translate(skillDef.LabelCap.ToString(), cost.ToString("F0")).ToString(),
                    MessageTypeDefOf.PositiveEvent,
                    false);
                return;
            }

            if (!string.IsNullOrEmpty(failKey))
            {
                Messages.Message(failKey.Translate().ToString(), MessageTypeDefOf.RejectInput, false);
            }
        }

        private void ResetAll()
        {
            float refund = pool.RefundAndReset();
            Messages.Message(
                "QING_ExpPool_Msg_Reset".Translate(refund.ToString("F0")).ToString(),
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
