using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// 特性：性冷淡（QING_XLD）
    /// 1. 不会主动求爱（权重 = 0）
    /// 2. 不会主动分手（权重 = 0）
    /// 3. 只与配偶做爱（无配偶时禁做爱行为）
    /// </summary>
    public static class Trait_Frigid
    {
        private const string TraitDefName = "QING_XLD";

        /// <summary>
        /// 补丁1：性冷淡 - 永远不主动求爱
        /// </summary>
        [HarmonyPatch(typeof(InteractionWorker_RomanceAttempt), "RandomSelectionWeight")]
        [QingPatchOwner("Trait")]
        public static class RomanceAttempt_RandomSelectionWeight_Patch
        {
            [HarmonyPostfix]
            public static void Postfix(ref float __result, Pawn initiator)
            {
                try
                {
                    if (initiator?.story?.traits == null) return;
                    if (QING_TraitCache.HasTrait(initiator, TraitDefName))
                    {
                        __result = 0f;
                    }
                }
                catch (System.Exception ex) { LogUtil.ErrorOnce(ex); }
            }
        }

        /// <summary>
        /// 补丁2：性冷淡 - 绝不主动分手
        /// </summary>
        [HarmonyPatch(typeof(InteractionWorker_Breakup), "RandomSelectionWeight")]
        [QingPatchOwner("Trait")]
        public static class Breakup_RandomSelectionWeight_Patch
        {
            [HarmonyPostfix]
            public static void Postfix(ref float __result, Pawn initiator)
            {
                try
                {
                    if (initiator?.story?.traits == null) return;
                    if (QING_TraitCache.HasTrait(initiator, TraitDefName))
                    {
                        __result = 0f;
                    }
                }
                catch (System.Exception ex) { LogUtil.ErrorOnce(ex); }
            }
        }

        /// <summary>
        /// 补丁3：性冷淡 - 只与配偶做爱
        /// 无配偶时完全拒绝做爱行为
        /// </summary>
        [HarmonyPatch(typeof(JobGiver_DoLovin), "TryGiveJob")]
        [QingPatchOwner("Trait")]
        public static class JobGiver_DoLovin_TryGiveJob_Patch
        {
            [HarmonyPrefix]
            public static bool Prefix(Pawn pawn)
            {
                try
                {
                    if (pawn?.story?.traits == null) return true;
                    if (QING_TraitCache.HasTrait(pawn, TraitDefName))
                    {
                        // 只有有配偶时才能做爱
                        return pawn.GetSpouses(false).Any<Pawn>();
                    }
                }
                catch (System.Exception ex) { LogUtil.ErrorOnce(ex); }
                return true;
            }
        }
    }
}
