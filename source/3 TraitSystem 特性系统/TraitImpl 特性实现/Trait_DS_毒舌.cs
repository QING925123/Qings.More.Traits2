using System;
using HarmonyLib;
using RimWorld;
using Verse;
using System.Reflection;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// 特性：毒舌
    /// 1. 对好感小于50的人触发负面社交
    /// 2. 对好感大于等于50的人触发正面社交
    /// 3. 每次挖苦别人获得+1心情，持续6小时，最多叠加5次
    /// </summary>
    public static class Trait_DS
    {
        // 缓存反射字段
        private static readonly FieldInfo pawnField;

        // 缓存毒舌特性定义
        private static readonly TraitDef dsTraitDef;

        // 静态构造函数初始化反射缓存
        static Trait_DS()
        {
            // 缓存反射字段
            pawnField = typeof(Pawn_InteractionsTracker).GetField("pawn", BindingFlags.NonPublic | BindingFlags.Instance);

            // 缓存毒舌特性定义
            dsTraitDef = DefDatabase<TraitDef>.GetNamed("QING_DS");
        }

        /// <summary>
        /// 补丁：毒舌特性在社交互动时获得心情提升
        /// 每次挖苦别人获得+1心情，持续6小时，最多叠加5次
        /// </summary>
        [HarmonyPatch(typeof(Pawn_InteractionsTracker), "TryInteractRandomly")]
        [QingPatchOwner("Trait")]
        public static class Pawn_InteractionsTracker_TryInteractRandomly_Patch
        {
            public static void Postfix(Pawn_InteractionsTracker __instance, bool __result)
            {
                try
                {
                    // 快速检查：如果反射字段不可用，直接返回
                    if (pawnField == null || dsTraitDef == null)
                    {
                        return;
                    }

                    if (__result && __instance != null)
                    {
                        // 获取pawn对象
                        if (pawnField.GetValue(__instance) is Pawn pawn && QING_TraitCache.HasTrait(pawn, "QING_DS"))
                        {
                            // 检查 pawn.needs 和 pawn.needs.mood 是否存在
                            if (pawn.needs?.mood?.thoughts?.memories != null)
                            {
                                // 给毒舌者添加心情提升
                                pawn.needs.mood.thoughts.memories.TryGainMemory(ThoughtDef.Named("QING_DS_TauntJoy"));
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    // 捕获并记录异常，防止错误传播
                    LogUtil.Error($"[QING_Traits] 毒舌特性补丁发生错误: {ex.Message}\n{ex.StackTrace}");
                }
            }
        }
    }
}
