using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 心智堡垒特性补丁
    /// 让拥有心智堡垒特性的角色免疫PsychicDrone游戏事件的心灵影响
    /// </summary>
    [HarmonyPatch(typeof(ThoughtWorker_PsychicDrone), "CurrentStateInternal")]
    public static class Patch_心智堡垒
    {
        /// <summary>
        /// 前置补丁，用于检查角色是否拥有心智堡垒特性，如果有则免疫PsychicDrone效果
        /// </summary>
        /// <param name="__result">原始方法的返回结果</param>
        /// <param name="p">受影响的Pawn</param>
        /// <returns>是否继续执行原始逻辑</returns>
        public static bool Prefix(ref ThoughtState __result, Pawn p)
        {
            // 检查pawn是否有效
            if (p == null)
                return true; // 继续执行原始逻辑

            // 检查pawn是否拥有心智堡垒特性
            if (p.story != null && p.story.traits != null &&
                p.story.traits.HasTrait(TraitDef.Named("QING_XZBL")))
            {
                // 如果拥有心智堡垒特性，返回Inactive状态（即免疫效果）
                __result = ThoughtState.Inactive;
                return false; // 跳过原始方法执行
            }

            // 如果没有心智堡垒特性，继续执行原始逻辑
            return true;
        }
    }
}
