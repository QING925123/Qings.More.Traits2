using System;
using HarmonyLib;
using RimWorld;
using Verse;
using System.Reflection;

namespace QING_Traits
{
    /// <summary>
    /// 特性：热络
    /// 1. 增加社交互动频率（5倍）
    /// 2. 放大社交影响（上限+3，下限-3）
    /// 3. 社交互动时获得"温暖的殖民地"记忆（+5心情，可储存5次）
    /// 
    /// 优化说明：
    /// - 使用 FieldRef 替代 FieldInfo，消除装箱开销，提升性能
    /// - 使用 MethodDelegate 替代 MethodInfo.Invoke，类型安全且零反射开销
    /// - 移除不必要的异常捕获（委托调用不会抛出 TargetInvocationException）
    /// </summary>
    public static class Trait_ReLuo
    {
        // 使用 FieldRef 替代 Traverse/FieldInfo，只读字段，性能更好，类型安全
        private static readonly AccessTools.FieldRef<Pawn_InteractionsTracker, Pawn> pawnRef =
            AccessTools.FieldRefAccess<Pawn_InteractionsTracker, Pawn>("pawn");

        // 对于需要读写的字段，使用缓存的 FieldInfo（比 Traverse 快很多，避免每次反射查找）
        private static readonly FieldInfo wantsRandomInteractField =
            AccessTools.Field(typeof(Pawn_InteractionsTracker), "wantsRandomInteract");
        private static readonly FieldInfo lastInteractionTimeField =
            AccessTools.Field(typeof(Pawn_InteractionsTracker), "lastInteractionTime");

        // 使用 MethodDelegate 替代 MethodInfo.Invoke，类型安全，零反射开销
        private static readonly Func<Pawn_InteractionsTracker, bool> tryInteractRandomlyFunc =
            AccessTools.MethodDelegate<Func<Pawn_InteractionsTracker, bool>>(
                AccessTools.Method(typeof(Pawn_InteractionsTracker), "TryInteractRandomly"));

        // CurrentSocialMode 属性的 getter 委托
        private static readonly Func<Pawn_InteractionsTracker, RandomSocialMode> currentSocialModeGetter =
            AccessTools.MethodDelegate<Func<Pawn_InteractionsTracker, RandomSocialMode>>(
                AccessTools.PropertyGetter(typeof(Pawn_InteractionsTracker), "CurrentSocialMode"));

        // 缓存热络特性定义
        private static readonly TraitDef reluoTraitDef;

        // 静态构造函数初始化
        static Trait_ReLuo()
        {
            // 缓存热络特性定义
            reluoTraitDef = QING_TraitsDefOf.QING_RL;
        }

        /// <summary>
        /// 检查是否有任何殖民者拥有热络特性（使用缓存系统优化）
        /// </summary>
        public static bool HasReLuoTraitInColony()
        {
            return QING_TraitCache.HasTraitInColony("QING_RL");
        }

        /// <summary>
        /// 补丁1：增加热络特性的社交互动频率（5倍）
        /// </summary>
        [HarmonyPatch(typeof(Pawn_InteractionsTracker), "InteractionsTrackerTickInterval")]
        public static class Pawn_InteractionsTracker_InteractionsTrackerTickInterval_Patch
        {
            [HarmonyPriority(-2147483648)]
            public static bool Prefix(Pawn_InteractionsTracker __instance, int delta)
            {
                if (__instance == null)
                {
                    return true;
                }

                // 快速检查：如果没有热络特性，直接返回
                if (!HasReLuoTraitInColony() || reluoTraitDef == null)
                {
                    return true;
                }

                // 获取pawn对象（使用 FieldRef，性能更好）
                Pawn pawn = pawnRef(__instance);
                if (pawn != null && QING_TraitCache.HasTrait(pawn, "QING_RL"))
                {
                    InteractionsTrackerTick(__instance, delta);
                    return false;
                }
                return true;
            }

            public static void InteractionsTrackerTick(Pawn_InteractionsTracker __instance, int delta)
            {
                if (__instance == null)
                {
                    return;
                }

                // 获取pawn对象
                Pawn pawn = pawnRef(__instance);
                if (pawn == null)
                {
                    return;
                }

                // 快速检查：如果pawn的story为null，直接返回
                if (pawn.story == null || pawn.story.traits == null)
                {
                    return;
                }

                // 快速检查：如果没有热络特性，直接返回
                if (!QING_TraitCache.HasTrait(pawn, "QING_RL"))
                {
                    return;
                }

                // 获取当前社交模式（使用属性 getter 委托）
                RandomSocialMode currentSocialMode = currentSocialModeGetter(__instance);

                if (currentSocialMode != RandomSocialMode.Off)
                {
                    if (currentSocialMode == RandomSocialMode.Quiet)
                    {
                        wantsRandomInteractField.SetValue(__instance, false);
                    }

                    // 获取是否想要随机互动
                    bool wantsRandomInteract = (bool)wantsRandomInteractField.GetValue(__instance);

                    if (!wantsRandomInteract)
                    {
                        // 获取上次互动时间
                        int lastInteractionTime = (int)lastInteractionTimeField.GetValue(__instance);

                        if ((float)Find.TickManager.TicksGame > (float)lastInteractionTime + 64f && pawn.IsHashIntervalTick(60, delta))
                        {
                            int num = 0;
                            switch (currentSocialMode)
                            {
                                case RandomSocialMode.Quiet:
                                    num = 22000;
                                    break;
                                case RandomSocialMode.Normal:
                                    num = 6600;
                                    break;
                                case RandomSocialMode.SuperActive:
                                    num = 550;
                                    break;
                            }
                            num = (int)((float)num / 5f);

                            // 尝试随机互动（使用委托直接调用，类型安全且高性能）
                            bool tryInteractRandomly = tryInteractRandomlyFunc(__instance);

                            // 使用联机兼容的确定性MTB事件，确保联机同步
                            if (MPSafeRandom.MTBEventOccurs((float)num, 60f, pawn, "RL_RandomInteract") && !tryInteractRandomly)
                            {
                                wantsRandomInteractField.SetValue(__instance, true);
                                return;
                            }
                        }
                    }
                    else if (pawn.IsHashIntervalTick(91, delta))
                    {
                        // 尝试随机互动（使用委托直接调用，类型安全且高性能）
                        bool tryInteractRandomly = tryInteractRandomlyFunc(__instance);
                        if (tryInteractRandomly)
                        {
                            wantsRandomInteractField.SetValue(__instance, false);
                        }
                    }
                    return;
                }
                wantsRandomInteractField.SetValue(__instance, false);
            }

            private const float InteractionRate = 5f;
        }


        /// <summary>
        /// 补丁3：热络特性在社交互动时获得"温暖的殖民地"记忆
        /// 心情+5，可储存5次
        /// </summary>
        [HarmonyPatch(typeof(Pawn_InteractionsTracker), "TryInteractRandomly")]
        public static class Pawn_InteractionsTracker_TryInteractRandomly_Patch
        {
            public static void Postfix(Pawn_InteractionsTracker __instance, bool __result)
            {
                try
                {
                    // 快速检查：如果没有热络特性，直接返回
                    if (!HasReLuoTraitInColony() || reluoTraitDef == null)
                    {
                        return;
                    }

                    if (__result && __instance != null)
                    {
                        // 获取pawn对象（使用 FieldRef，性能更好）
                        Pawn pawn = pawnRef(__instance);
                        if (pawn != null && QING_TraitCache.HasTrait(pawn, "QING_RL"))
                        {
                            // 检查 pawn.needs 和 pawn.needs.mood 是否存在
                            if (pawn.needs?.mood?.thoughts?.memories != null)
                            {
                                Thought_Memory thought = (Thought_Memory)ThoughtMaker.MakeThought(QING_TraitsDefOf.QING_T_WarmColony);
                                pawn.needs.mood.thoughts.memories.TryGainMemory(thought);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    // 捕获并记录异常，防止错误传播
                    LogUtil.Error($"[QING_Traits] 热络特性补丁发生错误: {ex.Message}\n{ex.StackTrace}");
                }
            }
        }
    }
}
