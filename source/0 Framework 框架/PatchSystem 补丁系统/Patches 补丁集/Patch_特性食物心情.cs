using System;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.ConditionCheckers;
using QING_Traits.PatchSystem;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 特性进食心情补丁（Thing.Ingested 的 postfix）
    ///
    /// 本类由两个补丁合并而来（2026-11 修「谐振心智 + 肉食主义」进食报红字）：
    ///   1. 素食主义(QING_SSZY) / 肉食主义(QING_RSZY) —— 按食物分类给予对应心情
    ///   2. 老饕(QING_LT) —— 喝到含酒精饮料时给予「品味美酒」心情
    /// 原第 2 项位于 Trait_老饕.cs 的 Patch_Thing_Ingested，
    /// 与本源是同一目标方法 + 同一补丁类型，按项目规范合并到一处，
    /// 好处是 Thing.Ingested 只挂一个 postfix，兜底 try/catch 也只有一份。
    ///
    /// ★ 为什么必须在首行判 needs.mood：
    ///   谐振心智(QING_XZXZ)、超逸绝尘(QING_CYJC) 等特性的 disablesNeeds 会让
    ///   Pawn_NeedsTracker.AddOrRemoveNeedsAsAppropriate() 把对应的 Need 整个从 pawn.needs 中摘掉，
    ///   此时 pawn.needs.mood == null。而 Thing.Ingested 的调用方 Toils_Ingest.FinalizeIngest 是：
    ///       float num2 = thing.Ingested(ingester, num);
    ///       if (!ingester.Dead && ingester.needs?.food != null) ingester.needs.food.CurLevel += num2;
    ///   一旦本 postfix 抛异常，Ingested 的返回值(营养量)会丢失，而食物早已在 Ingested 内部 Destroy，
    ///   玩家看到的现象就是：食物被吃掉、饱食度不涨。
    ///   因此：没有心情系统 → 本次心情效果静默跳过；同时整段再包 try/catch 兜底，异常绝不冒泡。
    ///
    /// 食物类型检测逻辑（沿用原实现）：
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
        /// <summary>
        /// 老饕判定用的酒精关键词
        /// 用 IndexOf(OrdinalIgnoreCase) 匹配，避免 ToLower() 每次进食都分配临时字符串
        /// </summary>
        private static readonly string[] AlcoholKeywords =
        {
            "beer", "wine", "alcohol", "whiskey", "rum", "vodka"
        };

        [HarmonyPostfix]
        public static void IngestedPostfix(Thing __instance, Pawn ingester)
        {
            // 基础安全检查
            if (__instance?.def?.ingestible == null || ingester?.story?.traits == null)
                return;

            // ★ 关键防护：禁心情特性（如谐振心智）会把 Need_Mood 整个摘掉，
            //   此时任何心情操作都会 NRE，并且异常会掐断 Thing.Ingested 的返回值
            //   （食物已消耗但营养不加）。这类小人本来就没有心情系统，心情效果静默跳过即可。
            if (ingester.needs?.mood?.thoughts?.memories == null)
                return;

            // 兜底：即使后续逻辑出意外，也绝不允许异常冒泡回 Thing.Ingested
            try
            {
                ApplyDietTraitMood(ingester, __instance);
                ApplyLaoTaoWineMood(ingester, __instance);
            }
            catch (Exception ex)
            {
                // 只记 Warning，不刷红色报错：本补丁只是附加的心情效果，
                // 失败了不该影响进食主流程（营养结算、食物中毒、基因通知等）
                LogUtil.Warning(
                    $"[QING_Traits] 特性进食心情后置失败" +
                    $"（{ingester?.LabelShort ?? "null"} / {__instance?.def?.defName ?? "null"}）: {ex.Message}");
            }
        }

        /// <summary>
        /// 素食主义 / 肉食主义：按食物分类给予对应心情
        /// </summary>
        private static void ApplyDietTraitMood(Pawn ingester, Thing food)
        {
            // 检查是否有素食/肉食特性（用 QING_TraitsDefOf 常量引用）
            bool isVegetarian = ingester.story.traits.HasTrait(QING_TraitsDefOf.QING_SSZY);
            bool isMeatLover = ingester.story.traits.HasTrait(QING_TraitsDefOf.QING_RSZY);

            if (!isVegetarian && !isMeatLover)
                return;

            // 统一使用 PawnDietChecker 判断食物类型
            FoodCategory foodCat = PawnDietChecker.GetFoodCategory(food);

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
        /// 老饕(QING_LT)：喝到含酒精饮料时给予「品味美酒」心情
        /// （原 Trait_老饕.cs 的 Patch_Thing_Ingested.Postfix，判定逻辑保持不变）
        /// </summary>
        private static void ApplyLaoTaoWineMood(Pawn ingester, Thing thing)
        {
            // 快速跳过：没有老饕特性的人占绝大多数，先判特性（走 QING_TraitCache，O(1)）
            // 再判饮料类型，避免绝大多数进食都白跑关键词匹配
            if (!QING_TraitCache.HasTrait(ingester, "QING_LT"))
                return;

            if (!IsAlcoholDrink(thing.def.defName))
                return;

            ThoughtDef thoughtDef = DefDatabase<ThoughtDef>.GetNamed("QING_LT_TastingWine", false);
            if (thoughtDef == null)
                return;

            // 三联重载：TryGainMemory(ThoughtDef, Pawn otherPawn, Precept sourcePrecept)
            ingester.needs.mood.thoughts.memories.TryGainMemory(thoughtDef, null, null);
        }

        /// <summary>
        /// 判断物品 defName 是否属于酒精饮料（忽略大小写的子串匹配）
        /// </summary>
        private static bool IsAlcoholDrink(string defName)
        {
            if (defName == null)
                return false;

            for (int i = 0; i < AlcoholKeywords.Length; i++)
            {
                if (defName.IndexOf(AlcoholKeywords[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 尝试添加心情记忆（自动处理已有心情的刷新）
        /// 前置条件：调用前已保证 pawn.needs.mood.thoughts.memories 非 null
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
