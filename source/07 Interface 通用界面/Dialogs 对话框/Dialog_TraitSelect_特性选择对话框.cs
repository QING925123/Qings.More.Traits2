using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.Sound;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 特性选择对话框 - 左右分栏布局
    /// 左侧：特性列表（可滚动） | 右侧：选中特性的详细描述
    /// 继承自 Window_QingBase 轻量基类，标准窗口行为由基类统一处理
    /// </summary>
    public class Dialog_TraitSelect : Window_QingBase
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

            this.closeOnClickedOutside = true;
            this.absorbInputAroundWindow = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            // 1. 绘制顶部标题栏 (Header)
            Rect headerRect = new(0f, 0f, inRect.width, 50f);
            DrawHeader(headerRect);

            // 2. 布局计算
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
            Widgets.DrawBoxSolid(rect, HeaderBgColor);
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.yMax - 2f, rect.width, 2f), HeaderLineColor);

            Rect textRect = rect.ContractedBy(10f, 5f);
            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.MiddleLeft;

            string titleText = "QING_TraitSelect_Header".Translate(itemName, actionName, targetPawn.LabelShort);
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

            // 滚动视图外框与内容尺寸保持同一基准（outRect.width - 16 为滚动条预留宽度），
            // 避免内容宽度与可见区域不一致导致滚动条状态异常。
            Rect outRect = rect.ContractedBy(2f);
            float contentHeight = traits.Count * 40f;
            Rect viewRect = new(0f, 0f, outRect.width - 16f, contentHeight);

            // 关键加固：Begin/End 必须严格配对。
            // 若列表项绘制过程中因其它模组注入的非法颜色标签 / 富文本而抛异常，
            // 未配对的 BeginScrollView 会污染 Unity 的滚动视图状态栈，
            // 表现为“滚动条偶发消失、只剩滚轮可用”。用 try/finally 确保始终 End。
            Widgets.BeginScrollView(outRect, ref scrollPositionList, viewRect);
            try
            {
                float curY = 0f;
                for (int i = 0; i < traits.Count; i++)
                {
                    Trait trait = traits[i];
                    Rect rowRect = new(0f, curY, viewRect.width, 40f);
                    bool isSelected = (selectedTrait == trait);
                    if (Mouse.IsOver(rowRect))
                        TraitMechanismHover.Selection(rowRect, trait.def, trait.CurrentData, trait.TipString(targetPawn));

                    if (!isSelected && i % 2 == 1)
                    {
                        Widgets.DrawBoxSolid(rowRect, ItemAltColor);
                    }

                    if (isSelected)
                    {
                        Widgets.DrawBoxSolid(rowRect, SelectedBgColor);
                        Widgets.DrawBoxSolid(new Rect(rowRect.x, rowRect.y, 4f, rowRect.height), SelectedBorderColor);
                    }

                    Widgets.DrawHighlightIfMouseover(rowRect);

                    if (Widgets.ButtonInvisible(rowRect))
                    {
                        selectedTrait = trait;
                        SoundStarter.PlayOneShotOnCamera(SoundDefOf.Click, null);
                    }

                    Rect labelRect = rowRect.ContractedBy(10f, 0f);
                    Text.Anchor = TextAnchor.MiddleLeft;

                    if (isSelected) GUI.color = new Color(0.8f, 0.95f, 1f);
                    else GUI.color = new Color(0.8f, 0.8f, 0.8f);

                    Widgets.Label(labelRect, trait.LabelCap);

                    GUI.color = Color.white;
                    Text.Anchor = TextAnchor.UpperLeft;

                    curY += 40f;
                }
            }
            finally
            {
                Widgets.EndScrollView();
            }
        }

        private void DrawRightDescription(Rect rect)
        {
            Widgets.DrawBoxSolid(rect, DescriptionBgColor);
            GUI.color = new Color(1f, 1f, 1f, 0.2f);
            Widgets.DrawBox(rect, 1);
            GUI.color = Color.white;

            if (selectedTrait != null)
            {
                Rect innerRect = rect.ContractedBy(15f);

                Rect titleRect = new(innerRect.x, innerRect.y, innerRect.width, 40f);
                Text.Font = GameFont.Medium;
                Widgets.Label(titleRect, selectedTrait.LabelCap);
                Text.Font = GameFont.Small;

                GUI.color = new Color(1f, 1f, 1f, 0.3f);
                Widgets.DrawLineHorizontal(innerRect.x, titleRect.yMax, innerRect.width);
                GUI.color = Color.white;

                string desc = selectedTrait.TipString(targetPawn) + TraitMechanismExtension.Preview(selectedTrait.def, selectedTrait.CurrentData);
                Rect scrollOutRect = new(innerRect.x, titleRect.yMax + 10f, innerRect.width, innerRect.height - 50f);
                float contentHeight = Text.CalcHeight(desc, scrollOutRect.width - 16f);

                Rect scrollViewRect = new(0f, 0f, scrollOutRect.width - 16f, contentHeight);

                // 同样以 try/finally 保证 Begin/End 严格配对，避免描述文本解析异常时污染滚动视图状态
                Widgets.BeginScrollView(scrollOutRect, ref scrollPositionDesc, scrollViewRect);
                try
                {
                    Widgets.Label(scrollViewRect, desc);
                }
                finally
                {
                    Widgets.EndScrollView();
                }
            }
            else
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = Color.gray;
                Widgets.Label(rect, "QING_TraitSelect_NoSelection".Translate());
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

            Rect confirmRect = new(rect.xMax - btnWidth - spacing, rect.y + (rect.height - btnHeight) / 2, btnWidth, btnHeight);
            Rect cancelRect = new(confirmRect.x - btnWidth - spacing, confirmRect.y, btnWidth, btnHeight);

            if (Widgets.ButtonText(cancelRect, "QING_Cancel".Translate()))
            {
                Close();
            }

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
