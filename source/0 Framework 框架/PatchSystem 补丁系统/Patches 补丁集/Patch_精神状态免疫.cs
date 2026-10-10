using System;
using System.Collections.Generic;
using HarmonyLib;
using Verse;
using Verse.AI;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    // ====================================================================
    //  精神状态免疫Harmony补丁
    //  用途：在引擎层面拦截精神状态的触发，实现免疫效果
    //  Patch目标：MentalStateHandler.TryStartMentalState
    //  Patch类型：Prefix（前缀拦截，返回false阻止原方法执行）
    // ====================================================================

    /// <summary>
    /// 精神状态免疫拦截补丁
    /// 当任何代码尝试给Pawn施加精神状态时，此补丁会先检查：
    /// Pawn身上是否存在带"精神状态免疫"组件的Hediff
    /// 若存在且命中免疫规则 → 阻止精神状态触发并显示特效
    /// </summary>
    [HarmonyPatch(typeof(MentalStateHandler), "TryStartMentalState")]
    [QingPatchOwner("Trait")]
    public static class MentalStateImmunity_精神状态免疫补丁
    {
        // ----------------------------------------------------------------
        //  缓存与性能优化
        // ----------------------------------------------------------------

        /// <summary>上次执行缓存清理的游戏tick</summary>
        private static int 上次清理Tick = 0;

        /// <summary>
        /// Harmony准备阶段：初始化反射字段缓存
        /// 在Patch首次被应用时自动调用
        /// </summary>
        [HarmonyPrepare]
        public static void 准备()
        {
            ImmunityUtility_免疫工具类.初始化();
        }

        // ----------------------------------------------------------------
        //  核心拦截逻辑
        // ----------------------------------------------------------------

        /// <summary>
        /// Prefix拦截器：在TryStartMentalState执行前运行
        /// 返回false可完全阻止原方法执行（即阻止精神状态触发）
        /// </summary>
        /// <param name="__instance">被Patch的方法所属实例（MentalStateHandler）</param>
        /// <param name="stateDef">即将施加的精神状态定义</param>
        /// <param name="__result">原方法的输出参数，设为false表示"未能开始精神状态"</param>
        /// <returns>true=继续执行原方法，false=跳过原方法（已拦截）</returns>
        [HarmonyPrefix]
        public static bool Prefix(MentalStateHandler __instance, MentalStateDef stateDef, ref bool __result)
        {
            try
            {
                // === 第一层防御：空值检查 ===
                if (stateDef == null)
                    return true; // null状态放行，让原版自己报错

                // === 第二层防御：获取目标Pawn ===
                Pawn targetPawn = ImmunityUtility_免疫工具类.获取HandlerPawn(__instance);
                if (targetPawn == null)
                    return true; // 无法获取Pawn，放行

                // === 第三层防御：检查健康系统完整性 ===
                if (targetPawn.health?.hediffSet?.hediffs == null)
                    return true; // 健康系统异常，放行

                // === 定期清理缓存（性能优化） ===
                上次清理Tick = ImmunityUtility_免疫工具类.定期清理(上次清理Tick);

                // === 核心逻辑：遍历所有Hediff寻找免疫组件 ===
                List<Hediff> allHediffs = targetPawn.health.hediffSet.hediffs;
                for (int i = 0; i < allHediffs.Count; i++)
                {
                    Hediff currentHediff = allHediffs[i];

                    // 跳过无效Hediff
                    if (currentHediff == null || currentHediff.def == null)
                        continue;

                    // 尝试获取免疫组件
                    HediffComp_MentalImmunity immunityComp = currentHediff.TryGetComp<HediffComp_MentalImmunity>();
                    if (immunityComp == null)
                        continue; // 此Hediff没有免疫组件，跳过

                    // 执行免疫判断
                    bool shouldBlock = immunityComp.ShouldBlockMentalState(stateDef);

                    if (shouldBlock)
                    {
                        // === 命中免疫！执行拦截 ===

                        // 发送免疫消息（仅在配置允许时）
                        if (immunityComp.Props.showImmunityMote)
                        {
                            ImmunityUtility_免疫工具类.发送免疫消息(
                                targetPawn,
                                stateDef,
                                currentHediff.LabelCap
                            );
                        }

                        // 设置输出为false（表示"未能开始精神状态"）
                        __result = false;

                        // 返回false → 阻止原方法执行 → 精神状态不会触发
                        return false;
                    }
                }

                // 未命中任何免疫规则 → 放行，继续正常流程
                return true;
            }
            catch (Exception ex)
            {
                // 异常安全：打印错误日志但不崩溃，放行原方法
                LogUtil.ErrorOnce(
                    string.Format("[QING_Traits] 精神状态免疫补丁执行异常: {0}", ex),
                    83475233
                );
                return true;
            }
        }
    }
}
