using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits.HarmonyPatches
{
    /// <summary>
    /// 为“红颜薄命”特性打补丁，使其表白总是成功。
    /// </summary>
    [HarmonyPatch(typeof(InteractionWorker_RomanceAttempt))]
    [HarmonyPatch("SuccessChance")]
    [QingPatchOwner("Trait")]
    internal static class Patch_InteractionWorkerRomanceAttempt_SuccessChance
    {
        /// <summary>
        /// 后置补丁。在计算求爱成功率后执行。
        /// 如果发起者拥有“红颜薄命”特性，则将最终成功率设置为100%。
        /// </summary>
        /// <param name="__result">原方法计算出的成功率。</param>
        /// <param name="initiator">求爱发起者。</param>
        [HarmonyPostfix]
        public static void Postfix(ref float __result, Pawn initiator)
        {
            // 检查发起者是否拥有“红颜薄命”特性
            if (initiator?.story?.traits != null && initiator.story.traits.HasTrait(QING_TraitsDefOf.QING_HYBM))
            {
                // 将成功率强制设置为1.0（100%）
                __result = 1.0f;
                // 可选：记录日志以便调试
                // LogUtil.Message($"[红颜薄命] {initiator.NameShortColored} 的表白被强制设为成功。");
            }
        }
    }
}