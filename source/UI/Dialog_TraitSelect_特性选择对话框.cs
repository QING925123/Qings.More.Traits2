using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.Sound;
using RimWorld;

namespace QING_Traits
{
    public class Dialog_TraitSelect : Window
    {
        // --- 逻辑字段保持不变 ---
        private readonly Pawn targetPawn;
        private readonly List<Trait> traits;
        private readonly Action<Trait> onConfirm;
        private Trait selectedTrait;
        private Vector2 scrollPositionList;
        private Vector2 scrollPositionDesc;
        private readonly string itemName;
        private readonly string actionName;

        // --- UI 美化颜色定义 ---
        private static readonly Color HeaderBgColor = new(0.1f, 0.1f, 0.1f, 0.8f);
        private static readonly Color HeaderLineColor = new(0.3f, 0.7f, 0.9f); // 科技蓝
        private static readonly Color ListBgColor = new(0.15f, 0.15f, 0.15f, 0.6f);
        private static readonly Color ItemAltColor = new(1f, 1f, 1f, 0.03f); // 隔行变色
        private static readonly Color SelectedBgColor = new(0.2f, 0.6f, 0.8f, 0.2f); // 选中项背景
        private static readonly Color SelectedBorderColor = new(0.3f, 0.7f, 0.9f, 0.8f); // 选中项边缘
        private static readonly Color DescriptionBgColor = new(0.08f, 0.08f, 0.08f, 0.6f);

        public override Vector2 InitialSize => new(750f, 600f);

        public Dialog_TraitSelect(Pawn targetPawn, List<Trait> traits, string itemName, string actionName, Action<Trait> onConfirm)
        {
            this.targetPawn = targetPawn;
            this.traits = traits;
            this.itemName = itemName;
            this.actionName = actionName;
            this.onConfirm = onConfirm;
            this.selectedTrait = traits.FirstOrDefault();

            this.forcePause = true;
            this.doCloseX = true;
            this.closeOnClickedOutside = true;
            this.absorbInputAroundWindow = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            // 1. 绘制顶部标题栏 (Header)
            Rect headerRect = new(0f, 0f, inRect.width, 50f);
            DrawHeader(headerRect);

            // 2. 布局计算
            // 留出底部按钮的高度 (50f) 和 顶部标题的高度 (50f + 10f gap)
            float contentTop = headerRect.yMax + 10f;
            float contentHeight = inRect.height - contentTop - 50f;

            Rect mainRect = new(0f, contentTop, inRect.width, contentHeight);

            // 左右分栏 (左侧 35%, 右侧 剩余)
            Rect leftOuterRect = new(mainRect.x, mainRect.y, mainRect.width * 0.35f, mainRect.height);
            Rect rightOuterRect = new(leftOuterRect.xMax + 10f, mainRect.y, mainRect.width - leftOuterRect.width - 10f, mainRect.height);

            // 3. 绘制左侧列表 (Selection List)
            DrawLeftList(leftOuterRect);

            // 4. 绘制右侧详情 (Description)
            DrawRightDescription(rightOuterRect);

            // 5. 绘制底部按钮栏 (Footer)
            Rect footerRect = new(0f, inRect.height - 40f, inRect.width, 40f);
            DrawFooter(footerRect);
        }

        // --- 模块化绘制函数 ---

        private void DrawHeader(Rect rect)
        {
            // 背景暗色条
            Widgets.DrawBoxSolid(rect, HeaderBgColor);

            // 底部亮色线条
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.yMax - 2f, rect.width, 2f), HeaderLineColor);

            // 文本内容
            Rect textRect = rect.ContractedBy(10f, 5f);
            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.MiddleLeft;

            // 使用富文本增加颜色层次
            // 使用 {0} {1} {2} 占位符
            string titleText = "QING_TraitSelect_Header".Translate(itemName, actionName, targetPawn.LabelShort);
            Widgets.Label(textRect, titleText);

            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
        }

        private void DrawLeftList(Rect rect)
        {
            // 列表背景
            Widgets.DrawBoxSolid(rect, ListBgColor);
            GUI.color = new Color(1f, 1f, 1f, 0.2f);
            Widgets.DrawBox(rect, 1); // 淡淡的边框
            GUI.color = Color.white;

            Rect viewRect = new(0f, 0f, rect.width - 16f, traits.Count * 40f); // 稍微增加行高到40f
            Widgets.BeginScrollView(rect.ContractedBy(2f), ref scrollPositionList, viewRect);

            float curY = 0f;
            for (int i = 0; i < traits.Count; i++)
            {
                Trait trait = traits[i];
                Rect rowRect = new(0f, curY, viewRect.width, 40f);
                bool isSelected = (selectedTrait == trait);

                // A. 隔行变色背景
                if (!isSelected && i % 2 == 1)
                {
                    Widgets.DrawBoxSolid(rowRect, ItemAltColor);
                }

                // B. 选中状态背景
                if (isSelected)
                {
                    Widgets.DrawBoxSolid(rowRect, SelectedBgColor);
                    // 左侧高亮指示条
                    Widgets.DrawBoxSolid(new Rect(rowRect.x, rowRect.y, 4f, rowRect.height), SelectedBorderColor);
                }

                // C. 悬停高亮
                Widgets.DrawHighlightIfMouseover(rowRect);

                // D. 点击逻辑
                if (Widgets.ButtonInvisible(rowRect))
                {
                    selectedTrait = trait;
                    SoundStarter.PlayOneShotOnCamera(SoundDefOf.Click, null);
                }

                // E. 文本绘制
                Rect labelRect = rowRect.ContractedBy(10f, 0f); // 左右留空
                Text.Anchor = TextAnchor.MiddleLeft;

                // 选中时文字更亮
                if (isSelected) GUI.color = new Color(0.8f, 0.95f, 1f);
                else GUI.color = new Color(0.8f, 0.8f, 0.8f);

                Widgets.Label(labelRect, trait.LabelCap);

                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;

                curY += 40f;
            }

            Widgets.EndScrollView();
        }

        private void DrawRightDescription(Rect rect)
        {
            // 详情背景
            Widgets.DrawBoxSolid(rect, DescriptionBgColor);
            GUI.color = new Color(1f, 1f, 1f, 0.2f);
            Widgets.DrawBox(rect, 1);
            GUI.color = Color.white;

            if (selectedTrait != null)
            {
                Rect innerRect = rect.ContractedBy(15f);

                // 1. 特性名称 (大标题)
                Rect titleRect = new(innerRect.x, innerRect.y, innerRect.width, 40f);
                Text.Font = GameFont.Medium;
                Widgets.Label(titleRect, selectedTrait.LabelCap);
                Text.Font = GameFont.Small;

                // 2. 分割线
                GUI.color = new Color(1f, 1f, 1f, 0.3f);
                Widgets.DrawLineHorizontal(innerRect.x, titleRect.yMax, innerRect.width);
                GUI.color = Color.white;

                // 3. 详细描述 (TipString)
                string desc = selectedTrait.TipString(targetPawn);
                Rect scrollOutRect = new(innerRect.x, titleRect.yMax + 10f, innerRect.width, innerRect.height - 50f);
                float contentHeight = Text.CalcHeight(desc, scrollOutRect.width - 16f);

                Rect scrollViewRect = new(0f, 0f, scrollOutRect.width - 16f, contentHeight);

                Widgets.BeginScrollView(scrollOutRect, ref scrollPositionDesc, scrollViewRect);
                Widgets.Label(scrollViewRect, desc);
                Widgets.EndScrollView();
            }
            else
            {
                // 如果没有选中 (防御性代码)
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = Color.gray;
                Widgets.Label(rect, "QING_TraitSelect_NoSelection".Translate());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
            }
        }

        private void DrawFooter(Rect rect)
        {
            // 底部背景条 (可选，增加分离感)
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

            // 确定按钮 (如果未选中则禁用)
            bool canConfirm = selectedTrait != null;
            if (!canConfirm) GUI.color = Color.gray;

            if (Widgets.ButtonText(confirmRect, "QING_Confirm".Translate()))
            {
                if (canConfirm)
                {
                    onConfirm(selectedTrait);
                    Close();
                }
            }
            GUI.color = Color.white;
        }
    }
}