using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// 特性：性瘾（QING_XY）
    /// 1. 求爱概率 ×3
    /// 2. 分手概率 ×3
    /// 3. 做爱冷却时间 ÷3
    /// </summary>
    public static class Trait_SexAddict
    {
        private const string TraitDefName = "QING_XY";
        internal const float RomanceWeightMultiplier = 3f;
        internal const float BreakupWeightMultiplier = 3f;
        internal const float LovinCooldownDivisor = 3f;

        /// <summary>
        /// 补丁1：性瘾 - 求爱概率 ×3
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
                        __result *= RomanceWeightMultiplier;
                    }
                }
                catch (System.Exception ex) { LogUtil.ErrorOnce(ex); }
            }
        }

        /// <summary>
        /// 补丁2：性瘾 - 分手概率 ×3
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
                        __result *= BreakupWeightMultiplier;
                    }
                }
                catch (System.Exception ex) { LogUtil.ErrorOnce(ex); }
            }
        }

        /// <summary>
        /// 补丁3：性瘾 - 做爱冷却时间 ÷3
        /// </summary>
        [HarmonyPatch(typeof(JobDriver_Lovin), "GenerateRandomMinTicksToNextLovin")]
        [QingPatchOwner("Trait")]
        public static class GenerateRandomMinTicksToNextLovin_Patch
        {
            [HarmonyPostfix]
            public static void Postfix(ref int __result, JobDriver_Lovin __instance)
            {
                try
                {
                    if (__instance?.pawn?.story?.traits == null) return;
                    if (QING_TraitCache.HasTrait(__instance.pawn, TraitDefName))
                    {
                        __result = (int)(__result / LovinCooldownDivisor);
                    }
                }
                catch (System.Exception ex) { LogUtil.ErrorOnce(ex); }
            }
        }

        /// <summary>
        /// 补丁4：性瘾 - 与同床任意人做爱（不限于恋爱关系）
        /// 绕过 GetPartnerInMyBed 的关系检查，同床的任何人都可作为配偶
        /// </summary>
        [HarmonyPatch(typeof(LovePartnerRelationUtility), "GetPartnerInMyBed")]
        [QingPatchOwner("Trait")]
        public static class GetPartnerInMyBed_Patch
        {
            [HarmonyPostfix]
            public static void Postfix(Pawn pawn, ref Pawn __result)
            {
                try
                {
                    // 原方法已找到恋爱伴侣，无需干预
                    if (__result != null) return;
                    if (pawn?.story?.traits == null) return;
                    if (!QING_TraitCache.HasTrait(pawn, TraitDefName)) return;

                    Building_Bed bed = pawn.CurrentBed();
                    if (bed == null) return;
                    if (bed.SleepingSlotsCount <= 1) return; // 不是双人床
                    if (bed.Medical) return; // 医疗床不做爱

                    foreach (Pawn curOccupant in bed.CurOccupants)
                    {
                        if (curOccupant != pawn)
                        {
                            // 找到同床的另一人，返回作为伴侣
                            __result = curOccupant;
                            return;
                        }
                    }
                }
                catch (System.Exception ex) { LogUtil.ErrorOnce(ex); }
            }
        }
    }
}
