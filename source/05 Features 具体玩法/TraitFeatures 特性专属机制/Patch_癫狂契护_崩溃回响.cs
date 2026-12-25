using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    // ====================================================================
    //  癫狂契护：从精神崩溃中清醒后留下「癫狂回响」
    //  Patch目标：
    //    · MentalStateHandler.TryStartMentalState —— 过渡守卫（Prefix + Finalizer）
    //    · MentalState.RecoverFromState            —— 清醒结算（Postfix）
    //  说明：原版在"从一种精神状态直接切到另一种"时，会先调用旧状态的
    //        RecoverFromState()。过渡守卫让这次回调不计入回响。
    // ====================================================================

    /// <summary>
    /// 过渡守卫：TryStartMentalState 执行期间 transitionDepth > 0，
    /// 此时 RecoverFromState 的回调属于状态切换而不是真正的"清醒"。
    /// </summary>
    [HarmonyPatch(typeof(MentalStateHandler), nameof(MentalStateHandler.TryStartMentalState))]
    [QingPatchOwner("Trait")]
    internal static class MentalBreakTransitionGuard_癫狂契护过渡守卫
    {
        private static int transitionDepth;

        internal static bool InTransition => transitionDepth > 0;

        /// <summary>
        /// __state 记录本 Prefix 是否真的执行过：其他 Prefix 先返回 false 时
        /// Harmony 会跳过本 Prefix，但 Finalizer 仍会运行，必须据此避免负计数。
        /// </summary>
        [HarmonyPriority(Priority.Last)]
        [HarmonyPrefix]
        private static void Prefix(ref bool __state)
        {
            __state = true;
            transitionDepth++;
        }

        [HarmonyFinalizer]
        private static void Finalizer(bool __state)
        {
            if (__state)
            {
                transitionDepth--;
            }
        }
    }

    /// <summary>
    /// 真正的清醒（非切换过渡）：给拥有 QING_DKQH 特性、且结束的是
    /// MentalBreakDef 对应崩溃的角色添加一次「癫狂回响」记忆。
    /// </summary>
    [HarmonyPatch(typeof(MentalState), nameof(MentalState.RecoverFromState))]
    [QingPatchOwner("Trait")]
    internal static class MentalBreakRecoveryEcho_癫狂契护回响
    {
        private static readonly HashSet<MentalStateDef> breakStateDefs = new HashSet<MentalStateDef>();
        private static bool breakStateDefsLoaded;

        [HarmonyPostfix]
        private static void Postfix(MentalState __instance, Exception __exception)
        {
            if (__exception != null || __instance == null) return;
            if (MentalBreakTransitionGuard_癫狂契护过渡守卫.InTransition) return;

            Pawn pawn = __instance.pawn;
            if (pawn == null || pawn.Dead || pawn.Downed || pawn.InMentalState) return;

            TraitDef traitDef = QING_TraitsDefOf.QING_DKQH;
            if (traitDef == null || pawn.story?.traits == null || !pawn.story.traits.HasTrait(traitDef)) return;

            if (__instance.def == null || !IsMentalBreakState(__instance.def)) return;

            ThoughtDef thoughtDef = QING_TraitsDefOf.QING_Thought_DKQH_HuiXiang;
            MemoryThoughtHandler memories = pawn.needs?.mood?.thoughts?.memories;
            if (thoughtDef == null || memories == null) return;

            memories.TryGainMemory(thoughtDef);
        }

        private static bool IsMentalBreakState(MentalStateDef def)
        {
            if (!breakStateDefsLoaded)
            {
                breakStateDefsLoaded = true;
                try
                {
                    foreach (MentalBreakDef breakDef in DefDatabase<MentalBreakDef>.AllDefs)
                    {
                        if (breakDef?.mentalState != null)
                        {
                            breakStateDefs.Add(breakDef.mentalState);
                        }
                    }
                }
                catch (Exception ex)
                {
                    LogUtil.ErrorOnce(ex);
                }
            }

            return breakStateDefs.Contains(def);
        }
    }
}
