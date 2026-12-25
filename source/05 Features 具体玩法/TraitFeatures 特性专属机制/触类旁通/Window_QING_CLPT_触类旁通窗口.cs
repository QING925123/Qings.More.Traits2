using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 「触类旁通」经验分配窗口 —— 把池中经验手工分配给各技能（简化版加点面板）
    ///
    /// 【交互设计】
    /// 单列表、每行一个技能、一个 [加点] 按钮，点了立刻生效、立刻反馈。
    /// 刻意不做「先分配 → 待确认清单 → 写回」的三段式：那套流程适合《博德之门3》
    /// 那种一次性大额加点，而本特性是持续小额积累，每次只加一级，多一步确认只会烦人。
    ///
    /// 【布局要点 —— 关闭按钮占位】
    /// <c>Window.doCloseButton = true</c> 时，原版会在窗口底部**正中**绘制一个
    /// <see cref="Window.CloseButSize"/> 大小的关闭按钮，绘制时机在 DoWindowContents 之后、
    /// 且不参与内容区裁剪。旧版把提示文字横跨整个 footer，正好被这个按钮压住。
    /// 现在的做法是：整个内容区先扣掉 <c>CloseButSize.y + 6</c>，footer 全部上移，
    /// 提示文字再单独占一行、按钮另起一行 —— 三者互不重叠。
    ///
    /// 【性能】
    /// 每帧构建一次技能列表（十几项），行内不分配闭包，高亮改为直绘，
    /// 避免 Windows 平台 IMGUI 重绘时的 GC 抖动。
    /// </summary>
    public class Window_QING_CLPT : Window_QingBase
    {
        private const float RowHeight = 32f;

        /// <summary>顶部两行摘要区高度</summary>
        private const float HeaderHeight = 76f;

        /// <summary>提示行高度（独占一行，不再与关闭按钮抢位置）</summary>
        private const float HintHeight = 24f;

        /// <summary>重置按钮高度</summary>
        private const float ButtonHeight = 30f;

        /// <summary>footer 总高 = 提示行 + 间距 + 按钮行</summary>
        private const float FooterHeight = HintHeight + 8f + ButtonHeight;

        /// <summary>内容区底部额外留白（给原版关闭按钮让位）</summary>
        private const float CloseButtonPadding = 6f;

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

        public override Vector2 InitialSize => new Vector2(780f, 680f);

        // ==================== 布局 ====================

        public override void DoWindowContents(Rect inRect)
        {
            // 角色失效（读档中、角色死亡）时直接关窗，避免空引用
            if (pawn == null || pawn.Dead)
            {
                Close();
                return;
            }

            // 每帧取一次：数据在 GameComponent 里，读档/特性增删后不会拿到过期引用
            CLPTPoolData pool = GameComponent_QING_CLPTManager.Instance?.TryGet(pawn);
            if (pool == null)
            {
                // 特性被移除或数据还没建立：给出空状态，别让玩家看着一张空白面板发懵
                DrawEmptyState(inRect, "QING_CLPT_Empty_NoPool".Translate().ToString());
                return;
            }

            // 先让出底部关闭按钮的位置，之后所有区域都在 usable 内排布
            Rect usable = new Rect(inRect.x, inRect.y, inRect.width, inRect.height - Window.CloseButSize.y - CloseButtonPadding);
            if (usable.height < HeaderHeight + FooterHeight + RowHeight) return;

            Rect headerRect = new Rect(usable.x, usable.y, usable.width, HeaderHeight);
            DrawHeader(headerRect, pool);

            Rect footerRect = new Rect(usable.x, usable.yMax - FooterHeight, usable.width, FooterHeight);
            DrawFooter(footerRect, pool);

            Rect listRect = new Rect(
                usable.x,
                headerRect.yMax + 6f,
                usable.width,
                footerRect.y - 6f - (headerRect.yMax + 6f));
            DrawSkillList(listRect, pool);
        }

        private void DrawHeader(Rect rect, CLPTPoolData pool)
        {
            Widgets.DrawMenuSection(rect);
            Rect inner = rect.ContractedBy(10f);
            const float lineH = 26f;

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;

            Widgets.Label(
                new Rect(inner.x, inner.y, inner.width, lineH),
                "QING_CLPT_Header_Pool".Translate(Mathf.Max(0f, pool.poolXp).ToString("F0")).ToString());

            Widgets.Label(
                new Rect(inner.x, inner.y + lineH, inner.width, lineH),
                "QING_CLPT_Header_Effective".Translate(pool.EffectiveLevel, pool.TotalGrantedLevels).ToString());
        }

        private void DrawSkillList(Rect outRect, CLPTPoolData pool)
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
                DrawSkillRow(row, skill, pool);
                y += RowHeight;
            }

            Widgets.EndScrollView();
        }

        private void DrawSkillRow(Rect row, SkillDef skillDef, CLPTPoolData pool)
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
            if (Widgets.ButtonText(btnRect, "QING_CLPT_Btn_Invest".Translate().ToString(), true, true, canInvest))
            {
                InvestIn(skillDef, pool);
            }

            Text.Anchor = TextAnchor.UpperLeft;
        }

        /// <summary>
        /// 底部区：提示文字独占第一行，重置按钮在第二行。
        /// 顺序固定 —— 文字在上、按钮在下，两者都不会碰到窗口正中的关闭按钮。
        /// </summary>
        private void DrawFooter(Rect rect, CLPTPoolData pool)
        {
            const float btnW = 210f;

            // 第 1 行：提示文字（灰色小字，横跨整宽）
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = new Color(0.75f, 0.75f, 0.75f);
            Widgets.Label(
                new Rect(rect.x, rect.y, rect.width, HintHeight),
                "QING_CLPT_Footer_Hint".Translate((CLPTPoolData.RefundRate * 100f).ToString("F0")).ToString());
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;

            // 第 2 行：重置按钮（靠左，远离中央关闭按钮）
            Rect resetRect = new Rect(rect.x, rect.y + HintHeight + 8f, btnW, ButtonHeight);
            if (DrawDangerButton(resetRect, "QING_CLPT_Btn_Reset".Translate().ToString()))
            {
                ResetAll(pool);
            }
        }

        // ==================== 交互 ====================

        private void InvestIn(SkillDef skillDef, CLPTPoolData pool)
        {
            if (pool.TryGrantNextLevel(pawn, skillDef, out float cost, out string failKey))
            {
                Messages.Message(
                    "QING_CLPT_Msg_Invested".Translate(skillDef.LabelCap.ToString(), cost.ToString("F0")).ToString(),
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
            Messages.Message(
                "QING_CLPT_Msg_Reset".Translate(refund.ToString("F0")).ToString(),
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
