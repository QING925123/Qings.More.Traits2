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
    /// </summary>
    public static class Trait_ReLuo
    {
        // 缓存反射字段和属性，避免重复反射操作
        private static readonly FieldInfo pawnField;
        private static readonly FieldInfo wantsRandomInteractField;
        private static readonly FieldInfo lastInteractionTimeField;
        private static readonly PropertyInfo currentSocialModeProperty;
        private static readonly MethodInfo tryInteractRandomlyMethod;

        // 缓存热络特性定义
        private static readonly TraitDef reluoTraitDef;

        // 静态构造函数初始化反射缓存
        static Trait_ReLuo()
        {
            // 缓存反射字段和属性
            pawnField = typeof(Pawn_InteractionsTracker).GetField("pawn", BindingFlags.NonPublic | BindingFlags.Instance);
            wantsRandomInteractField = typeof(Pawn_InteractionsTracker).GetField("wantsRandomInteract", BindingFlags.NonPublic | BindingFlags.Instance);
            lastInteractionTimeField = typeof(Pawn_InteractionsTracker).GetField("lastInteractionTime", BindingFlags.NonPublic | BindingFlags.Instance);
            currentSocialModeProperty = typeof(Pawn_InteractionsTracker).GetProperty("CurrentSocialMode", BindingFlags.NonPublic | BindingFlags.Instance);
            tryInteractRandomlyMethod = typeof(Pawn_InteractionsTracker).GetMethod("TryInteractRandomly", BindingFlags.NonPublic | BindingFlags.Instance);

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

                // 快速检查：如果反射字段不可用，直接返回
                if (pawnField == null)
                {
                    return true;
                }

                // 获取pawn对象（使用缓存的反射字段）
                if (pawnField.GetValue(__instance) is Pawn pawn && QING_TraitCache.HasTrait(pawn, "QING_RL"))
                {
                    InteractionsTrackerTick(__instance, delta);
                    return false;
                }
                return true;
            }

            public static void InteractionsTrackerTick(Pawn_InteractionsTracker __instance, int delta)
            {
                if (__instance == null || pawnField == null)
                {
                    return;
                }

                // 获取pawn对象
                if (pawnField.GetValue(__instance) is not Pawn pawn)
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

                // 获取当前社交模式
                RandomSocialMode currentSocialMode = RandomSocialMode.Off;
                if (currentSocialModeProperty != null)
                {
                    currentSocialMode = (RandomSocialMode)currentSocialModeProperty.GetValue(__instance);
                }

                if (currentSocialMode != RandomSocialMode.Off)
                {
                    if (currentSocialMode == RandomSocialMode.Quiet && wantsRandomInteractField != null)
                    {
                        wantsRandomInteractField.SetValue(__instance, false);
                    }

                    // 获取是否想要随机互动
                    bool wantsRandomInteract = false;
                    if (wantsRandomInteractField != null)
                    {
                        wantsRandomInteract = (bool)wantsRandomInteractField.GetValue(__instance);
                    }

                    if (!wantsRandomInteract)
                    {
                        // 获取上次互动时间
                        int lastInteractionTime = 0;
                        if (lastInteractionTimeField != null)
                        {
                            lastInteractionTime = (int)lastInteractionTimeField.GetValue(__instance);
                        }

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

                            // 尝试随机互动
                            bool tryInteractRandomly = false;
                            if (tryInteractRandomlyMethod != null)
                            {
                                try
                                {
                                    tryInteractRandomly = (bool)tryInteractRandomlyMethod.Invoke(__instance, null);
                                }
                                catch (Exception)
                                {
                                    // 捕获异常，防止错误传播
                                }
                            }

                            // 使用联机兼容的确定性MTB事件，确保联机同步
                            if (MPSafeRandom.MTBEventOccurs((float)num, 60f, pawn, "RL_RandomInteract") && !tryInteractRandomly && wantsRandomInteractField != null)
                            {
                                wantsRandomInteractField.SetValue(__instance, true);
                                return;
                            }
                        }
                    }
                    else if (pawn.IsHashIntervalTick(91, delta))
                    {
                        // 尝试随机互动
                        bool tryInteractRandomly = false;
                        if (tryInteractRandomlyMethod != null)
                        {
                            try
                            {
                                tryInteractRandomly = (bool)tryInteractRandomlyMethod.Invoke(__instance, null);
                            }
                            catch (Exception)
                            {
                                // 捕获异常，防止错误传播
                            }
                        }
                        if (tryInteractRandomly && wantsRandomInteractField != null)
                        {
                            wantsRandomInteractField.SetValue(__instance, false);
                        }
                    }
                    return;
                }
                wantsRandomInteractField?.SetValue(__instance, false);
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
                    if (!HasReLuoTraitInColony() || reluoTraitDef == null || pawnField == null)
                    {
                        return;
                    }

                    if (__result && __instance != null)
                    {
                        // 获取pawn对象
                        if (pawnField.GetValue(__instance) is Pawn pawn && QING_TraitCache.HasTrait(pawn, "QING_RL"))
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
                    Log.Error($"[QING_Traits] 热络特性补丁发生错误: {ex.Message}\n{ex.StackTrace}");
                }
            }
        }
    }
}


