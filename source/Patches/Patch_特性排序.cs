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
    /// 在角色界面添加特性排序功能，按稀有度等级排序
    /// 排序顺序：UR > SSR > SR > R > N > B > 未设置
    /// 稀有度读取逻辑与统计按钮保持一致
    /// </summary>
    public static class TraitSortingPatch
    {
        // 缓存设置状态，避免每帧读取
        private static bool cachedShowButton = false;
        private static int lastSettingsTick = 0;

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
                    var postfix = typeof(TraitSortingPatch).GetMethod("Postfix", BindingFlags.Static | BindingFlags.Public);
                    harmony.Patch(targetMethod, postfix: new HarmonyMethod(postfix));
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
        /// 优化：缓存设置状态，减少每帧读取
        /// </summary>
        public static void Postfix(Rect rect, Pawn pawn, Action randomizeCallback, Rect creationRect, bool showName)
        {
            // 每60tick（约1秒）更新一次设置缓存
            if (Find.TickManager.TicksGame - lastSettingsTick > 60)
            {
                cachedShowButton = Qing_Mod.Settings.showTraitSortButton;
                lastSettingsTick = Find.TickManager.TicksGame;
            }

            if (!cachedShowButton) return;

            if (pawn?.story?.traits?.allTraits == null || pawn.story.traits.allTraits.Count == 0) return;

            DrawSortButton(rect, pawn);
        }

        /// <summary>
        /// 绘制排序按钮
        /// </summary>
        private static void DrawSortButton(Rect cardRect, Pawn pawn)
        {
            float buttonWidth = 80f;
            float buttonHeight = 22f;
            
            float buttonX = cardRect.x + 420f;
            float buttonY = cardRect.y + 450f;

            Rect buttonRect = new Rect(buttonX, buttonY, buttonWidth, buttonHeight);

            Widgets.DrawHighlightIfMouseover(buttonRect);
            
            string buttonText = "QING_TraitSortButton".Translate();

            if (Widgets.ButtonText(buttonRect, buttonText))
            {
                SortTraitsByRarity(pawn);
            }

            if (Mouse.IsOver(buttonRect))
            {
                string tooltipText = "QING_TraitSortButton_Tooltip".Translate();
                TooltipHandler.TipRegion(buttonRect, tooltipText);
            }
        }

        /// <summary>
        /// 获取特性的稀有度（与统计按钮逻辑一致）
        /// 优先检查用户自定义稀有度，如果没有则获取原始稀有度
        /// </summary>
        private static RarityType GetRarityForSorting(TraitDef traitDef, int degree)
        {
            // 构建特性键，格式：TraitDefName_degree
            string key = $"{traitDef.defName}_{degree}";
            
            // 优先级1：检查用户自定义稀有度（与统计按钮逻辑一致）
            if (Qing_Mod.Settings.CustomTraitRarities.TryGetValue(key, out RarityType customRarity))
            {
                return customRarity;
            }
            
            // 优先级2：获取原始稀有度（来自XML定义或列表定义）
            return TraitColorLoader.GetOriginalRarityType(traitDef, degree);
        }

        /// <summary>
        /// 获取稀有度的排序权重
        /// UR=6, SSR=5, SR=4, R=3, N=2, B=1, Unset=-1（排在最后）
        /// </summary>
        private static int GetRaritySortWeight(RarityType rarity)
        {
            return rarity switch
            {
                RarityType.UR => 6,
                RarityType.SSR => 5,
                RarityType.SR => 4,
                RarityType.R => 3,
                RarityType.N => 2,
                RarityType.B => 1,
                RarityType.Unset => -1,
                _ => -1
            };
        }

        /// <summary>
        /// 按稀有度等级排序特性
        /// 排序顺序：UR > SSR > SR > R > N > B > 未设置
        /// 注意：由于原版UI限制，当特性数量超过16个时可能显示混乱
        /// </summary>
        private static void SortTraitsByRarity(Pawn pawn)
        {
            if (pawn?.story?.traits?.allTraits == null) return;

            List<Trait> traits = pawn.story.traits.allTraits;

            // 排序规则：
            // 1. 按稀有度权重降序排列（UR > SSR > SR > R > N > B > 未设置）
            // 2. 相同稀有度按特性等级降序排列
            List<Trait> sortedTraits = traits
                .OrderByDescending(t => GetRaritySortWeight(GetRarityForSorting(t.def, t.Degree)))
                .ThenByDescending(t => t.Degree)
                .ToList();

            // 清空原列表并按新顺序添加
            traits.Clear();
            foreach (var trait in sortedTraits)
            {
                traits.Add(trait);
            }
        }
    }
}
