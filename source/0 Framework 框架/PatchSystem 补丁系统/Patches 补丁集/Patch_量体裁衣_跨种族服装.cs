using HarmonyLib;
using QING_Traits.PatchSystem;
using RimWorld;
using Verse;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 特性「量体裁衣」：持有者可以穿戴任何种族的服装。
    ///
    /// 拦截点选 <c>Apparel.PawnCanWear(Pawn, bool)</c>，它是原版「这个人能不能穿这件衣服」的
    /// 唯一公共入口，内部只做两件事：
    ///   ① <c>def.IsApparel</c>（是不是服装）
    ///   ② <c>def.apparel.PawnCanWear(pawn, ignoreGender)</c>（性别 + 体型 + 发育阶段）
    /// 本补丁只绕过 ②，① 原样保留（非服装仍然返回 false，不会把武器/物品混进来）。
    ///
    /// 刻意**不**碰 <c>ApparelUtility.HasPartsToWear</c>：
    /// 缺少对应身体部位的服装（例如没有尾巴的人类穿尾巴装）依然不能穿，
    /// 否则会穿上但没有任何图形的渲染结果，属于已知的坏体验。
    ///
    /// 覆盖的调用链（1.7 需以 qing17 复核）：
    ///   Pawn_ApparelTracker.Wear（真正穿上）、JobGiver_OptimizeApparel（自动换衣）、
    ///   PawnApparelGenerator（生成时着装）、ApparelRequirement / PreceptComp_Apparel（理念装束）、
    ///   JobDriver_UseOutfitStand、JobGiver_PrisonerGetDressed。
    /// 也就是说：持有者连自动换装与生成时着装都会挑异族服装，这正是「天生适配」的语义。
    ///
    /// 特性被移除后本补丁立即失效（判定的是「此刻是否持有」），
    /// 已经穿在身上的不合法服装由 TraitWorker_LCTY.OnRemoveTrait 负责脱掉。
    /// </summary>
    [HarmonyPatch(typeof(Apparel))]
    [HarmonyPatch(nameof(Apparel.PawnCanWear), new[] { typeof(Pawn), typeof(bool) })]
    [QingPatchOwner("Trait")]
    internal static class Patch_量体裁衣_跨种族可穿戴
    {
        [HarmonyPrefix]
        public static bool Prefix(Apparel __instance, Pawn pawn, ref bool __result)
        {
            // 非服装：交给原版（保留 def.IsApparel 的判定语义）
            if (__instance?.def?.apparel == null)
                return true;

            if (pawn?.story?.traits == null)
                return true;

            // 用 DefOf 引用直查，避免每次心跳走一次字符串解析
            Trait trait = pawn.story.traits.GetTrait(QING_TraitsDefOf.QING_LCTY);
            if (trait == null || trait.Suppressed)
                return true;

            __result = true;
            return false;
        }
    }
}
