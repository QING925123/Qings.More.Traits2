using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>读取全局植物效果，保留原版停止生长的判定。</summary>
    [HarmonyPatch(typeof(Plant), "GrowthRate", MethodType.Getter)]
    [QingPatchOwner("Hediff")]
    internal static class NatureSpiritResonance_GrowthRate_Patch
    {
        public static void Postfix(Plant __instance, ref float __result)
        {
            // 快速失败：如果植物无效或生长速度为0，直接返回
            if (__instance == null || __result <= 0f)
                return;

            float factor = BondStageState.Global<BondEffect_PlantGrowth>();
            if (factor > 0f) __result *= factor;
        }
    }
}
