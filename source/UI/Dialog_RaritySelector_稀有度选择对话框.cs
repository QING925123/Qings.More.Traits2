using System;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.Sound;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 稀有度选择对话框
    /// 用于为特性选择稀有度等级
    /// </summary>
    public class Dialog_RaritySelector : Window
    {
        private readonly RimWorld.TraitDef traitDef;
        private readonly int degree;
        private readonly Action<TraitRaritySystem.RarityType> onRaritySelected;
        private TraitRaritySystem.RarityType selectedRarity;

        public Dialog_RaritySelector(RimWorld.TraitDef traitDef, int degree, Action<TraitRaritySystem.RarityType> onRaritySelected)
        {
            this.traitDef = traitDef;
            this.degree = degree;
            this.onRaritySelected = onRaritySelected;
            
            // 获取当前稀有度
            this.selectedRarity = TraitRaritySystem.TraitColorLoader.GetTraitRarityType(traitDef, degree);

            this.forcePause = true;
            this.absorbInputAroundWindow = true;
            this.closeOnClickedOutside = true;
            this.doCloseX = true;
        }

        public override Vector2 InitialSize => new Vector2(400f, 450f);

        public override void DoWindowContents(Rect inRect)
        {
            // 初始化稀有度定义缓存
            TraitRaritySystem.TraitRarityDefCache.Initialize();

            // 获取所有稀有度定义，按稀有度排序（B -> N -> R -> SR -> SSR -> UR）
            var allRarities = TraitRaritySystem.TraitRarityDefCache.GetAllRarityDefs()
                .OrderBy(r => (int)r.rarityType)
                .ToList();

            // 标题
            Text.Font = GameFont.Medium;
            GUI.color = new Color(0.4f, 0.8f, 1f);
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, 30f), "QING_RaritySelector_Title".Translate());
            GUI.color = Color.white;
            Text.Font = GameFont.Small;

            float curY = 40f;

            // 特性信息
            string traitLabel = traitDef.LabelCap;
            var degreeData = traitDef.degreeDatas.FirstOrDefault(d => d.degree == degree);
            if (degreeData != null)
            {
                traitLabel = degreeData.LabelCap;
            }

            Rect infoRect = new(inRect.x, curY, inRect.width, 30f);
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(infoRect, "QING_RaritySelector_TraitInfo".Translate(traitLabel));
            Text.Anchor = TextAnchor.UpperLeft;
            curY += 40f;

            // 稀有度选项列表
            float itemHeight = 50f;
            float listHeight = allRarities.Count * itemHeight;
            Rect listRect = new(inRect.x, curY, inRect.width, listHeight);

            foreach (var rarityDef in allRarities)
            {
                Rect itemRect = new(listRect.x, curY, listRect.width, itemHeight - 5f);
                
                // 绘制背景
                if (selectedRarity == rarityDef.rarityType)
                {
                    Widgets.DrawHighlightSelected(itemRect);
                }
                else
                {
                    Widgets.DrawLightHighlight(itemRect);
                }

                // 颜色预览
                Rect colorRect = new(itemRect.x + 10f, itemRect.y + 10f, 30f, 30f);
                Widgets.DrawBoxSolid(colorRect, rarityDef.GetColor());

                // 稀有度标签
                Rect labelRect = new(colorRect.xMax + 10f, itemRect.y + 15f, 200f, 20f);
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(labelRect, rarityDef.label);
                Text.Anchor = TextAnchor.UpperLeft;

                // 确认按钮
                Rect confirmRect = new(itemRect.xMax - 80f, itemRect.y + 10f, 70f, 30f);
                if (selectedRarity == rarityDef.rarityType)
                {
                    if (Widgets.ButtonText(confirmRect, "QING_RaritySelector_Confirm".Translate()))
                    {
                        onRaritySelected?.Invoke(selectedRarity);
                        this.Close();
                    }
                }
                else
                {
                    if (Widgets.ButtonText(confirmRect, "QING_RaritySelector_Select".Translate()))
                    {
                        selectedRarity = rarityDef.rarityType;
                        SoundDefOf.Click.PlayOneShotOnCamera();
                    }
                }

                curY += itemHeight;
            }

            // 取消按钮
            Rect cancelRect = new(inRect.x, inRect.yMax - 40f, inRect.width, 30f);
            if (Widgets.ButtonText(cancelRect, "QING_RaritySelector_Cancel".Translate()))
            {
                this.Close();
            }
        }
    }
}
