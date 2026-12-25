using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 索引型基因库「动态容量」补丁
    ///
    /// ═══════ 为什么需要补丁 ═══════
    /// 原版 <see cref="CompGenepackContainer"/>.Full 与 CanLoadMore 直接读
    /// Props.maxCapacity（一个静态的 Def 值），且这两个属性不是 virtual，
    /// 子类即使隐藏（new）也不会被搬运工、JobDriver、内容标签页等外部调用方多态识别。
    ///
    /// ═══════ 解决方案 ═══════
    /// 对这两个属性的 getter 做 Prefix：
    /// - 实例是原版组件 → 完全放行，不改变原版任何行为；
    /// - 实例是我们的索引型组件 → 用当前等级的真实容量计算结果并跳过原方法。
    /// XML 中 maxCapacity 仍需填写「满级容量」作为未覆盖路径（如 DEV 按钮）的兜底。
    /// </summary>
    [HarmonyPatch(typeof(CompGenepackContainer), "get_Full")]
    [QingPatchOwner("Content")]
    internal static class Patch_基因库动态容量_Full
    {
        public static bool Prefix(CompGenepackContainer __instance, ref bool __result)
        {
            if (__instance is not Comp_QING_IndexGeneBank q)
            {
                return true; // 非本 Mod 组件：执行原版逻辑
            }

            // 已存基因包数达到当前等级容量即满
            __result = q.ContainedGenepacks.Count >= q.CurrentCapacity;
            return false; // 跳过原版 getter
        }
    }

    [HarmonyPatch(typeof(CompGenepackContainer), "get_CanLoadMore")]
    [QingPatchOwner("Content")]
    internal static class Patch_基因库动态容量_CanLoadMore
    {
        public static bool Prefix(CompGenepackContainer __instance, ref bool __result)
        {
            if (__instance is not Comp_QING_IndexGeneBank q)
            {
                return true; // 非本 Mod 组件：执行原版逻辑
            }

            // 与原版 CanLoadMore 判定一致，只是把 maxCapacity 换成动态容量
            // 已入库数量 + 已在运送队列中的数量都要占容量
            if (q.ContainedGenepacks.Count >= q.CurrentCapacity)
            {
                __result = false;
                return false;
            }
            __result = q.ContainedGenepacks.Count + q.leftToLoad.Count < q.CurrentCapacity;
            return false;
        }
    }
}
