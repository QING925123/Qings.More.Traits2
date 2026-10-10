using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// 仪式效果钩子：Harmony 补丁集合
    ///
    /// 功能：
    /// 拦截 Ideology DLC 的 LordJob_Ritual.Cleanup() 方法，
    /// 在仪式完成清理时触发 QING_Traits 的仪式效果系统。
    ///
    /// 设计说明：
    /// - 使用 Postfix 确保在原版逻辑执行完毕后再触发自定义效果
    /// - 仅当 Ideology DLC 加载时才激活（运行时检查）
    /// - 无冷却机制（简化设计）
    ///
    /// Hook 点选择理由：
    /// LordJob_Ritual.Cleanup() 是所有仪式类型（演讲、葬礼、连接等）
    /// 统一的结束清理入口，在此处拦截可覆盖全部仪式场景。
    /// </summary>
    public static class Patch_仪式效果钩子
    {
        #region ==================== 仪式完成拦截 ====================

        /// <summary>
        /// [HarmonyPatch] LordJob_Ritual.Cleanup() 后置钩子
        ///
        /// 触发时机：任何 Ideology 仪式完成并开始清理时
        /// 调用链：LordJob_Ritual.Cleanup() → 原版逻辑 → 本Postfix → QING_TraitRewardExecutor
        /// </summary>
        [HarmonyPatch(typeof(LordJob_Ritual), "Cleanup")]
        [QingPatchOwner("Event")]
        public static class Patch_LordJobRitual_Cleanup_Postfix
        {
            private static void Postfix(LordJob_Ritual __instance)
            {
                // === 前置守卫 ===

                // 1. Ideology 未加载则跳过
                if (!ModsConfig.IdeologyActive)
                    return;

                // 2. ritual 实例为空则跳过
                if (__instance == null)
                    return;

                // 3. 地图为空则跳过
                if (__instance.Map == null)
                    return;

                try
                {
                    // 委托给执行器处理核心逻辑（简化版，无冷却参数）
                    QING_TraitRewardExecutor.OnRitualFinished(__instance);
                }
                catch (System.Exception ex)
                {
                    // 补丁层异常不应影响原版功能，仅记录错误日志
                    LogUtil.Error($"[QING_Traits] 仪式效果钩子异常: {ex.Message}\n{ex.StackTrace}");
                }
            }
        }

        #endregion
    }
}
