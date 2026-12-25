using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI.Group;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// 特性：不通情理（QING_BTQL）
    /// 效果：不会参加聚会、婚礼等集体社交活动
    /// 
    /// 实现方式：
    /// - 补丁 Lord.AddPawn：阻止加入聚会/婚礼的 LordJob（受封仪式除外）
    /// </summary>
    public static class Trait_BuTongQingLi
    {
        /// <summary>
        /// 补丁：Lord.AddPawn — 阻止不通情理小人加入聚会/婚礼
        /// 但允许参加受封仪式（BestowingCeremony）以及作为新人参加自己的婚礼
        /// </summary>
        [HarmonyPatch(typeof(Lord))]
        [HarmonyPatch("AddPawn")]
        [QingPatchOwner("Trait")]
        public static class Lord_AddPawn_Patch
        {
            /// <summary>
            /// Prefix 补丁：在 AddPawn 执行前拦截
            /// </summary>
            private static bool Prefix(Lord __instance, Pawn p)
            {
                // 防御性检查
                if (p == null || __instance?.LordJob == null)
                {
                    return true;
                }

                // 只有不通情理小人才需要拦截
                if (!QING_TraitCache.HasTrait(p, "QING_BTQL"))
                {
                    return true;
                }

                // 受封仪式不拦截（人生大事还是要参加的）
                if (__instance.LordJob is LordJob_BestowingCeremony)
                {
                    return true;
                }

                // 检查是否是聚会或婚礼
                if (__instance.LordJob is LordJob_Joinable_Gathering)
                {
                    // 普通聚会 — 不通情理小人不会参加
                    return false;
                }

                if (__instance.LordJob is LordJob_Joinable_MarriageCeremony marriageCeremony)
                {
                    // 婚礼 — 只有作为新郎/新娘时才参加
                    if (marriageCeremony.firstPawn == p || marriageCeremony.secondPawn == p)
                    {
                        return true;
                    }
                    return false;
                }

                return true;
            }
        }
    }
}
