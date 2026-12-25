using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// 自然之灵羁绊 - 万物生长效果
    /// 当羁绊达到三级（severity >= 1.0）时，地图上所有植物生长速度 +20%
    ///
    /// 实现方式：Harmony Postfix 挂接 Plant.GrowthRate
    /// 状态查询：通过 BondStageState 追踪器，无需自行扫描殖民者
    /// </summary>
    [HarmonyPatch(typeof(Plant), "GrowthRate", MethodType.Getter)]
    [QingPatchOwner("Hediff")]
    internal static class NatureSpiritResonance_GrowthRate_Patch
    {
        /// <summary>
        /// 生长速度倍率（1.2 = +20%）
        /// </summary>
        private const float GrowthMultiplier = 1.2f;

        /// <summary>
        /// 缓存的羁绊 HediffDef 名称
        /// </summary>
        private const string BondDefName = "QING_NatureSpiritResonance";

        /// <summary>
        /// 后缀补丁：当羁绊激活时，植物生长速度 ×1.2
        /// </summary>
        public static void Postfix(Plant __instance, ref float __result)
        {
            // 快速失败：如果植物无效或生长速度为0，直接返回
            if (__instance == null || __result <= 0f)
                return;

            // 查询全局状态：有任何殖民者达到三级（severity >= 1.0）时激活
            if (BondStageState.IsSeverityAtLeast(BondDefName, 1.0f))
            {
                __result *= GrowthMultiplier;
            }
        }
    }
}
