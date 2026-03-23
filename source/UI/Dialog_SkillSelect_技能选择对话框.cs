using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.Sound;
using RimWorld;

namespace QING_Traits
{
    public class Dialog_SkillSelect : Window
    {
        // 逻辑字段
        private readonly Pawn targetPawn;
        private readonly List<SkillRecord> skills;
        private readonly Action<SkillRecord> onConfirm;
        private SkillRecord selectedSkill;
        private Vector2 scrollPositionList;
        private Vector2 scrollPositionDesc;
        private readonly string itemName;
        private readonly string actionName;

        // UI 美化颜色定义
        private static readonly Color HeaderBgColor = new(0.1f, 0.1f, 0.1f, 0.8f);
        private static readonly Color HeaderLineColor = new(0.3f, 0.7f, 0.9f);
        private static readonly Color ListBgColor = new(0.15f, 0.15f, 0.15f, 0.6f);
        private static readonly Color ItemAltColor = new(1f, 1f, 1f, 0.03f);
        private static readonly Color SelectedBgColor = new(0.2f, 0.6f, 0.8f, 0.2f);
        private static readonly Color SelectedBorderColor = new(0.3f, 0.7f, 0.9f, 0.8f);
        private static readonly Color DescriptionBgColor = new(0.08f, 0.08f, 0.08f, 0.6f);

        public override Vector2 InitialSize => new(750f, 600f);

        public Dialog_SkillSelect(Pawn targetPawn, List<SkillRecord> skills, string itemName, string actionName, Action<SkillRecord> onConfirm)
        {
            this.targetPawn = targetPawn;
            this.skills = skills;
            this.itemName = itemName;
            this.actionName = actionName;
            this.onConfirm = onConfirm;
            this.selectedSkill = skills.FirstOrDefault();

            this.forcePause = true;
            this.doCloseX = true;
            this.closeOnClickedOutside = true;
            this.absorbInputAroundWindow = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            // 1. 绘制顶部标题栏
            Rect headerRect = new(0f, 0f, inRect.width, 50f);
            DrawHeader(headerRect);

            // 2. 布局计算
            float contentTop = headerRect.yMax + 10f;
            float contentHeight = inRect.height - contentTop - 50f;

            Rect mainRect = new(0f, contentTop, inRect.width, contentHeight);

            // 左右分栏
            Rect leftOuterRect = new(mainRect.x, mainRect.y, mainRect.width * 0.35f, mainRect.height);
            Rect rightOuterRect = new(leftOuterRect.xMax + 10f, mainRect.y, mainRect.width - leftOuterRect.width - 10f, mainRect.height);

            // 3. 绘制左侧列表
            DrawLeftList(leftOuterRect);

            // 4. 绘制右侧详情
            DrawRightDescription(rightOuterRect);

            // 5. 绘制底部按钮栏
            Rect footerRect = new(0f, inRect.height - 40f, inRect.width, 40f);
            DrawFooter(footerRect);
        }

        private void DrawHeader(Rect rect)
        {
            Widgets.DrawBoxSolid(rect, HeaderBgColor);
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.yMax - 2f, rect.width, 2f), HeaderLineColor);

            Rect textRect = rect.ContractedBy(10f, 5f);
            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.MiddleLeft;

            string titleText = "QING_SkillSelect_Header".Translate(itemName, actionName, targetPawn.LabelShort);
            Widgets.Label(textRect, titleText);

            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
        }

        private void DrawLeftList(Rect rect)
        {
            Widgets.DrawBoxSolid(rect, ListBgColor);
            GUI.color = new Color(1f, 1f, 1f, 0.2f);
            Widgets.DrawBox(rect, 1);
            GUI.color = Color.white;

            Rect viewRect = new(0f, 0f, rect.width - 16f, skills.Count * 40f);
            Widgets.BeginScrollView(rect.ContractedBy(2f), ref scrollPositionList, viewRect);

            float curY = 0f;
            for (int i = 0; i < skills.Count; i++)
            {
                SkillRecord skill = skills[i];
                Rect rowRect = new(0f, curY, viewRect.width, 40f);
                bool isSelected = (selectedSkill == skill);

                // 隔行变色
                if (!isSelected && i % 2 == 1)
                {
                    Widgets.DrawBoxSolid(rowRect, ItemAltColor);
                }

                // 选中状态
                if (isSelected)
                {
                    Widgets.DrawBoxSolid(rowRect, SelectedBgColor);
                    Widgets.DrawBoxSolid(new Rect(rowRect.x, rowRect.y, 4f, rowRect.height), SelectedBorderColor);
                }

                // 悬停高亮
                Widgets.DrawHighlightIfMouseover(rowRect);

                // 点击逻辑
                if (Widgets.ButtonInvisible(rowRect))
                {
                    selectedSkill = skill;
                    SoundStarter.PlayOneShotOnCamera(SoundDefOf.Click, null);
                }

                // 文本绘制
                Rect labelRect = rowRect.ContractedBy(10f, 0f);
                Text.Anchor = TextAnchor.MiddleLeft;

                // 选中时文字更亮
                if (isSelected) GUI.color = new Color(0.8f, 0.95f, 1f);
                else GUI.color = new Color(0.8f, 0.8f, 0.8f);

                // 显示技能名称和等级
                string skillText = $"{skill.def.label} (等级 {skill.Level})";
                Widgets.Label(labelRect, skillText);

                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;

                curY += 40f;
            }

            Widgets.EndScrollView();
        }

        private void DrawRightDescription(Rect rect)
        {
            Widgets.DrawBoxSolid(rect, DescriptionBgColor);
            GUI.color = new Color(1f, 1f, 1f, 0.2f);
            Widgets.DrawBox(rect, 1);
            GUI.color = Color.white;

            if (selectedSkill != null)
            {
                Rect innerRect = rect.ContractedBy(15f);

                // 技能名称
                Rect titleRect = new(innerRect.x, innerRect.y, innerRect.width, 40f);
                Text.Font = GameFont.Medium;
                Widgets.Label(titleRect, selectedSkill.def.label);
                Text.Font = GameFont.Small;

                // 分割线
                GUI.color = new Color(1f, 1f, 1f, 0.3f);
                Widgets.DrawLineHorizontal(innerRect.x, titleRect.yMax, innerRect.width);
                GUI.color = Color.white;

                // 技能描述
                string desc = "QING_SkillSelect_Description".Translate(
                    selectedSkill.Level.ToString(),
                    (selectedSkill.Level - 3).ToString(),
                    (selectedSkill.passion + 1).ToString()
                );
                Rect scrollOutRect = new(innerRect.x, titleRect.yMax + 10f, innerRect.width, innerRect.height - 50f);
                float contentHeight = Text.CalcHeight(desc, scrollOutRect.width - 16f);

                Rect scrollViewRect = new(0f, 0f, scrollOutRect.width - 16f, contentHeight);

                Widgets.BeginScrollView(scrollOutRect, ref scrollPositionDesc, scrollViewRect);
                Widgets.Label(scrollViewRect, desc);
                Widgets.EndScrollView();
            }
            else
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = Color.gray;
                Widgets.Label(rect, "QING_SkillSelect_NoSelection".Translate());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
            }
        }

        private void DrawFooter(Rect rect)
        {
            Widgets.DrawBoxSolid(rect, new Color(0.1f, 0.1f, 0.1f, 0.3f));

            float btnWidth = 120f;
            float btnHeight = 35f;
            float spacing = 15f;

            // 按钮右对齐
            Rect confirmRect = new(rect.xMax - btnWidth - spacing, rect.y + (rect.height - btnHeight) / 2, btnWidth, btnHeight);
            Rect cancelRect = new(confirmRect.x - btnWidth - spacing, confirmRect.y, btnWidth, btnHeight);

            // 取消按钮
            if (Widgets.ButtonText(cancelRect, "QING_Cancel".Translate()))
            {
                Close();
            }

            // 确定按钮
            bool canConfirm = selectedSkill != null;
            if (!canConfirm) GUI.color = Color.gray;

            if (Widgets.ButtonText(confirmRect, "QING_Confirm".Translate()))
            {
                if (canConfirm)
                {
                    onConfirm(selectedSkill);
                    Close();
                }
            }
            GUI.color = Color.white;
        }
    }
}