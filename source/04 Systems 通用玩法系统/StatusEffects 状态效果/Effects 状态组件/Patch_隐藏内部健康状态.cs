using HarmonyLib;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 内部状态隐藏补丁 —— 把「纯记账用」的 Hediff 从健康面板里过滤掉
    ///
    /// ═══════ 补丁点说明 ═══════
    /// 目标：Hediff.Visible（属性 getter）
    /// 这是原版健康面板 / 健康标签决定「这条状态要不要画出来」的统一入口，
    /// 因此只改它就能做到「只隐藏显示，不动任何实际逻辑」。
    ///
    /// ═══════ 触发条件 ═══════
    /// 仅当 HediffDef 挂载了 ModExtension_QING_HideInUI 且 hideInHealthCard = true 时隐藏。
    /// 项目当前没有任何 HediffDef 挂载该扩展，因此本补丁默认是「完全无副作用」的。
    ///
    /// ═══════ 性能说明 ═══════
    /// 第一层用 modExtensions == null 快速短路，
    /// 绝大多数 def 没有 modExtensions，直接 return，不进泛型查询，无 GC 分配。
    /// </summary>
    [HarmonyPatch(typeof(Hediff), nameof(Hediff.Visible), MethodType.Getter)]
    [QingPatchOwner("Hediff")]
    internal static class Patch_隐藏内部健康状态
    {
        /// <summary>
        /// 后置补丁：在游戏算出原版可见性之后，再按扩展配置决定是否强制隐藏。
        /// 只在原结果为 true 时才有必要改写（原版已隐藏的不用管）。
        /// </summary>
        [HarmonyPostfix]
        public static void Postfix(Hediff __instance, ref bool __result)
        {
            // 已经是隐藏状态 → 无需处理
            if (!__result) return;

            // 防御性空值检查 + 快速短路：没有 modExtensions 的 def 占绝大多数
            if (__instance?.def?.modExtensions == null) return;

            ModExtension_QING_HideInUI ext = __instance.def.GetModExtension<ModExtension_QING_HideInUI>();
            if (ext != null && ext.hideInHealthCard)
            {
                __result = false;
            }
        }
    }
}
