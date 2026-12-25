using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits.PatchSystem.Apparel
{
    /// <summary>
    /// 装备管理模块 - 处理装备穿上/脱下事件
    /// 使用 Notify_ApparelAdded 和 Notify_ApparelRemoved 方法
    /// </summary>
    public class PatchManager_Apparel_装备管理 : IPatchModule
    {
        public string ModuleName => "Apparel";

    /// <summary>
    /// 模块描述：返回类型名作为英文标识（原中文描述属于死数据，已清理）
    /// </summary>
    public string ModuleDescription => GetType().Name;

        public void Patch(Harmony harmony)
        {
            // 注册装备穿上补丁 - 使用 Notify_ApparelAdded 方法
            harmony.Patch(
                AccessTools.Method(typeof(Pawn_ApparelTracker), "Notify_ApparelAdded"),
                postfix: new HarmonyMethod(typeof(ApparelTracker_Notify_ApparelAdded_Patch), nameof(ApparelTracker_Notify_ApparelAdded_Patch.Postfix))
            );

            // 注册装备脱下补丁 - 使用 Notify_ApparelRemoved 方法
            harmony.Patch(
                AccessTools.Method(typeof(Pawn_ApparelTracker), "Notify_ApparelRemoved"),
                postfix: new HarmonyMethod(typeof(ApparelTracker_Notify_ApparelRemoved_Patch), nameof(ApparelTracker_Notify_ApparelRemoved_Patch.Postfix))
            );
        }

        public void Unpatch(Harmony harmony)
        {
            harmony.Unpatch(
                AccessTools.Method(typeof(Pawn_ApparelTracker), "Notify_ApparelAdded"),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(Pawn_ApparelTracker), "Notify_ApparelRemoved"),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
        }

        #region 装备穿上/脱下相关补丁

        /// <summary>
        /// 补丁：装备穿上后
        /// </summary>
        public static class ApparelTracker_Notify_ApparelAdded_Patch
        {
            /// <summary>
            /// 后置补丁：当装备被穿上时调用
            /// </summary>
            public static void Postfix(Pawn_ApparelTracker __instance, global::RimWorld.Apparel apparel)
            {
                if (__instance?.pawn == null || apparel == null) return;

                // 检查装备是否为神经接口插槽
                if (apparel is Apparel_NeuralInterfaceSlot neuralSlot)
                {
                    // 通知装备：被穿上
                    neuralSlot.OnWorn(__instance.pawn);
                }
            }
        }

        /// <summary>
        /// 补丁：装备脱下后
        /// </summary>
        public static class ApparelTracker_Notify_ApparelRemoved_Patch
        {
            /// <summary>
            /// 后置补丁：当装备被脱下时调用
            /// </summary>
            public static void Postfix(Pawn_ApparelTracker __instance, global::RimWorld.Apparel apparel)
            {
                if (__instance?.pawn == null || apparel == null) return;

                // 检查装备是否为神经接口插槽
                if (apparel is Apparel_NeuralInterfaceSlot neuralSlot)
                {
                    // 通知装备：被脱下
                    neuralSlot.OnDropped(__instance.pawn);
                }
            }
        }

        #endregion
    }
}
