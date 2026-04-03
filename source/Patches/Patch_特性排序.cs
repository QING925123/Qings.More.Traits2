using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Verse;
using QING_Traits.TraitRaritySystem;

namespace QING_Traits
{
    /// <summary>
    /// 特性排序补丁
    /// 在角色界面添加特性排序功能，按稀有度等级排序，未设置稀有度的特性排在后面
    /// </summary>
    public static class TraitSortingPatch
    {
        /// <summary>
        /// 初始化补丁
        /// </summary>
        public static void Initialize(Harmony harmony)
        {
            try
            {
                Type characterCardUtilityType = AccessTools.TypeByName("CharacterCardUtility");
                if (characterCardUtilityType == null)
                {
                    Log.Warning("[QING_Traits] 找不到 CharacterCardUtility 类型，跳过特性排序补丁");
                    return;
                }

                MethodInfo targetMethod = AccessTools.Method(characterCardUtilityType, "DrawCharacterCard");

                if (targetMethod != null)
                {
                    Log.Message("[QING_Traits] 找到 CharacterCardUtility.DrawCharacterCard 方法");
                    Log.Message("[QING_Traits] 方法签名: " + targetMethod.ToString());

                    var postfix = typeof(TraitSortingPatch).GetMethod("Postfix", BindingFlags.Static | BindingFlags.Public);

                    harmony.Patch(targetMethod, postfix: new HarmonyMethod(postfix));
                    Log.Message("[QING_Traits] 特性排序补丁已成功应用");
                }
                else
                {
                    Log.Warning("[QING_Traits] 找不到 CharacterCardUtility.DrawCharacterCard 方法，特性排序功能已禁用");
                }
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_Traits] 初始化特性排序补丁时出错: {ex.Message}");
            }
        }

        /// <summary>
        /// 后缀补丁：在角色卡片绘制后绘制排序按钮
        /// </summary>
        public static void Postfix(Rect rect, Pawn pawn, Action randomizeCallback, Rect creationRect, bool showName)
        {
            if (!Qing_Mod.Settings.showTraitSortButton)
            {
                return;
            }

            if (pawn?.story?.traits?.allTraits == null || pawn.story.traits.allTraits.Count == 0)
            {
                return;
            }

            DrawSortButton(rect, pawn);
        }

        /// <summary>
        /// 绘制排序按钮
        /// </summary>
        private static void DrawSortButton(Rect cardRect, Pawn pawn)
        {
            float buttonWidth = 80f;
            float buttonHeight = 22f;
            
            float buttonX = cardRect.x + 270f;
            float buttonY = cardRect.y + 0f;

            Rect buttonRect = new Rect(buttonX, buttonY, buttonWidth, buttonHeight);

            Widgets.DrawHighlightIfMouseover(buttonRect);
            
            string buttonText = "QING_TraitSortButton".Translate();

            if (Widgets.ButtonText(buttonRect, buttonText))
            {
                SortTraitsByRarity(pawn);
                Log.Message($"[QING_Traits] 按钮被点击，执行排序");
            }

            if (Mouse.IsOver(buttonRect))
            {
                string tooltipText = "QING_TraitSortButton_Tooltip".Translate();
                TooltipHandler.TipRegion(buttonRect, tooltipText);
            }
        }

        /// <summary>
        /// 按稀有度等级排序特性
        /// </summary>
        private static void SortTraitsByRarity(Pawn pawn)
        {
            if (pawn?.story?.traits?.allTraits == null) return;

            List<Trait> traits = pawn.story.traits.allTraits;

            Log.Message($"[QING_Traits] 开始排序，当前特性数量: {traits.Count}");
            foreach (var t in traits)
            {
                RarityType rarity = TraitColorLoader.GetTraitRarityType(t.def, t.Degree);
                Log.Message($"[QING_Traits] 特性: {t.def.label}, 稀有度: {rarity}");
            }

            List<Trait> sortedTraits = traits
                .OrderByDescending(t => TraitColorLoader.GetTraitRarityType(t.def, t.Degree))
                .ThenBy(t => t.def.label)
                .ToList();

            traits.Clear();
            foreach (var trait in sortedTraits)
            {
                traits.Add(trait);
            }

            Log.Message($"[QING_Traits] 排序完成，排序后特性顺序:");
            foreach (var t in traits)
            {
                RarityType rarity = TraitColorLoader.GetTraitRarityType(t.def, t.Degree);
                Log.Message($"[QING_Traits] 特性: {t.def.label}, 稀有度: {rarity}");
            }
        }
    }
}
