using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits.Patches
{
    ///summary>
    /// 听天由命特性补丁：禁止越狱功能
    ///summary>
    [HarmonyPatch]
    [QingPatchOwner("Trait")]
    internal static class NoEscapePatch
    {
        ///summary>
        /// 检查角色是否拥有听天由命特性
        ///summary>
        private static bool HasTianMingTrait(Pawn pawn)
        {
            return pawn?.story?.traits?.HasTrait(TraitDef.Named("QING_TTYM")) == true;
        }

        ///summary>
        /// 补丁1：禁止参与监狱暴动
        ///summary>
        [HarmonyPatch(typeof(PrisonBreakUtility), nameof(PrisonBreakUtility.CanParticipateInPrisonBreak))]
        [HarmonyPostfix]
        public static void CanParticipateInPrisonBreak_Postfix(Pawn pawn, ref bool __result)
        {
            if (__result && HasTianMingTrait(pawn))
            {
                __result = false;
            }
        }

        ///summary>
        /// 补丁2：禁止参与奴隶叛乱
        ///summary>
        [HarmonyPatch(typeof(SlaveRebellionUtility), nameof(SlaveRebellionUtility.CanParticipateInSlaveRebellion))]
        [HarmonyPostfix]
        public static void CanParticipateInSlaveRebellion_Postfix(Pawn pawn, ref bool __result)
        {
            if (__result && HasTianMingTrait(pawn))
            {
                __result = false;
            }
        }

        ///summary>
        /// 补丁3：禁止开始越狱行为
        ///summary>
        [HarmonyPatch(typeof(JobGiver_PrisonerEscape), "ShouldStartEscaping")]
        [HarmonyPostfix]
        public static void ShouldStartEscaping_Postfix(Pawn pawn, ref bool __result)
        {
            if (__result && HasTianMingTrait(pawn))
            {
                __result = false;
            }
        }

        ///summary>
        /// 补丁4：保持镇压需求为满值（防止因镇压不足而反抗）
        ///summary>
        [HarmonyPatch(typeof(Need_Suppression), nameof(Need_Suppression.NeedInterval))]
        [HarmonyPostfix]
        public static void NeedInterval_Postfix(Need_Suppression __instance, Pawn ___pawn)
        {
            if (HasTianMingTrait(___pawn))
            {
                __instance.CurLevel = 1f; // 保持镇压需求为满值
            }
        }

        ///summary>
        /// 补丁5：提高接受逮捕的几率
        ///summary>
        [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetAcceptArrestChance))]
        [HarmonyPostfix]
        public static void GetAcceptArrestChance_Postfix(Pawn __instance, ref float __result)
        {
            if (HasTianMingTrait(__instance))
            {
                __result = 1f; // 100%接受逮捕
            }
        }
    }
}
