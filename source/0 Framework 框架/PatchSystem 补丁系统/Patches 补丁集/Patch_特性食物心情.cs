using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.ConditionCheckers;
using QING_Traits.PatchSystem;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 特性食物心情补丁
    /// 检测素食主义(QING_SSZY)/肉食主义(QING_RSZY)的进食行为，添加对应心情
    ///
    /// 食物类型检测逻辑：
    /// - 统一委托给 PawnDietChecker.GetFoodCategory() 处理
    /// - 荤食：FoodTypeFlags.Meat / Corpse（含成分检测）
    /// - 素食：FoodTypeFlags.VegetableOrFruit / Plant / Fungus（含成分检测）
    /// - 混合/无法判断：不触发任何效果
    ///
    /// 参考：原版 Ideology 使用相同的 FoodTypeFlags 做肉食/素食检测
    /// </summary>
    [HarmonyPatch(typeof(Thing), "Ingested")]
    [QingPatchOwner("Trait")]
    public static class Patch_特性食物心情
    {
        [HarmonyPostfix]
        public static void IngestedPostfix(Thing __instance, Pawn ingester)
        {
            // 安全检查
            if (__instance?.def?.ingestible == null || ingester?.story?.traits == null)
                return;

            // 检查是否有素食/肉食特性（用 QING_TraitsDefOf 常量引用）
            bool isVegetarian = ingester.story.traits.HasTrait(QING_TraitsDefOf.QING_SSZY);
            bool isMeatLover = ingester.story.traits.HasTrait(QING_TraitsDefOf.QING_RSZY);

            if (!isVegetarian && !isMeatLover)
                return;

            // 统一使用 PawnDietChecker 判断食物类型
            FoodCategory foodCat = PawnDietChecker.GetFoodCategory(__instance);

            // 根据特性 × 食物类型决定心情效果
            if (isVegetarian)
            {
                switch (foodCat)
                {
                    case FoodCategory.Vegetarian:
                        TryAddMemory(ingester, QING_TraitsDefOf.QING_SSZY_AteGood);
                        break;
                    case FoodCategory.Meat:
                        TryAddMemory(ingester, QING_TraitsDefOf.QING_SSZY_AteBad);
                        break;
                }
            }
            else if (isMeatLover)
            {
                switch (foodCat)
                {
                    case FoodCategory.Meat:
                        TryAddMemory(ingester, QING_TraitsDefOf.QING_RSZY_AteGood);
                        break;
                    case FoodCategory.Vegetarian:
                        TryAddMemory(ingester, QING_TraitsDefOf.QING_RSZY_AteBad);
                        break;
                }
            }
        }

        /// <summary>
        /// 尝试添加心情记忆（自动处理已有心情的刷新）
        /// </summary>
        private static void TryAddMemory(Pawn pawn, ThoughtDef thoughtDef)
        {
            if (thoughtDef == null)
                return;

            // 移除已有的同类心情（如果有，则刷新持续时间）
            var existing = pawn.needs.mood.thoughts.memories.GetFirstMemoryOfDef(thoughtDef);
            if (existing != null)
            {
                pawn.needs.mood.thoughts.memories.RemoveMemory(existing);
            }

            // 添加新心情
            var thought = (Thought_Memory)ThoughtMaker.MakeThought(thoughtDef);
            pawn.needs.mood.thoughts.memories.TryGainMemory(thought);
        }
    }
}
