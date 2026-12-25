using System;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// 生体技师特性补丁 - 允许使用生物编码武器
    /// </summary>
    [HarmonyPatch(typeof(CompBiocodable), "IsBiocodedFor")]
    [QingPatchOwner("Trait")]
    internal static class CompBiocodable_IsBiocodedFor_Patch
    {
        /// <summary>
        /// 后置补丁方法，修改生物编码检查结果
        /// </summary>
        /// <param name="__result">原始方法返回的结果</param>
        /// <param name="thing">要检查的物品</param>
        /// <param name="pawn">要检查的殖民者</param>
        public static void Postfix(ref bool __result, Thing thing, Pawn pawn)
        {
            try
            {
                // 防御性检查：确保参数有效
                if (thing == null || pawn == null || pawn.story?.traits == null)
                {
                    return;
                }

                // 如果原始结果为false（即不能使用），且殖民者拥有生体技师特性，则允许使用
                if (!__result && pawn.story.traits.HasTrait(QING_TraitsDefOf.QING_STJS))
                {
                    __result = true;

                    // 调试日志（开发时使用，发布时可移除）
                    // LogUtil.Message($"[青的更多特性] {pawn.LabelShort} 拥有生体技师特性，可以使用生物编码武器: {thing.Label}");
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[青的更多特性] 生体技师特性补丁出错: {ex}");
            }
        }
    }
}