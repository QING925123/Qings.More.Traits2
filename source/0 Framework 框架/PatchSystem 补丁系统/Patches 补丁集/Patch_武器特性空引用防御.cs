using System.Collections.Generic;
using HarmonyLib;
using QING_Traits.PatchSystem;
using RimWorld;
using Verse;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 武器特性空引用防御补丁（双保险）
    /// 修复原版 StatPart_WeaponTraitsMarketValueOffset 在 Persona 武器特性数据缺失
    /// （traits 列表含 null WeaponTraitDef，通常因存档中武器特性 Def 引用失效导致）时，
    /// 计算市场价值抛出的 NullReferenceException，避免 UI 红字刷屏。
    ///
    /// 归属说明：本类修的是原版代码路径（CompBladelinkWeapon、StatPart_WeaponTraitsMarketValueOffset），
    /// 属于框架级的原版兼容兜底，与任何玩法模块无关，因此标记为 Core。
    ///
    /// 注意：本类的三个 [HarmonyPatch] 全部标在方法上（类本身没有类级标注），
    /// 归属审计器通过方法级标注识别补丁类（见 PatchOwnershipAuditor 的 hasClassPatch 与
    /// CollectPatchedMethodNames 双条件），所以在类上加标签同样能被审计到。
    /// </summary>
    [StaticConstructorOnStartup]
    [QingPatchOwner("Core")]
    public static class Patch_WeaponTraitNullSafety
    {
        /// <summary>
        /// 静态构造函数：在程序集加载时输出一条注册日志
        /// 实际的补丁应用由 PatchRegistry 的 PatchAll() 自动完成（扫描 [HarmonyPatch] 特性）
        /// </summary>
        static Patch_WeaponTraitNullSafety()
        {
            LogUtil.Message("[QING_Traits] 武器特性空引用防御补丁已注册");
        }

        // ============ A. 根治：存档加载后清理 null 条目 ============

        /// <summary>
        /// CompBladelinkWeapon.PostExposeData 后置补丁
        /// 在存档加载完成（PostLoadInit）后，自动移除 traits 列表中的 null 元素，
        /// 从根源上消除空引用，所有读取武器特性的原版代码路径都安全。
        /// </summary>
        [HarmonyPatch(typeof(CompBladelinkWeapon), nameof(CompBladelinkWeapon.PostExposeData))]
        [HarmonyPostfix]
        static void BladelinkPostExposeData_Postfix(CompBladelinkWeapon __instance)
        {
            // 仅在存档加载完成后清理（Saving / 其他模式不处理）
            if (Scribe.mode != LoadSaveMode.PostLoadInit) return;

            // 通过 Harmony Traverse 访问私有字段 traits
            List<WeaponTraitDef> traits = Traverse.Create(__instance)
                .Field("traits").GetValue<List<WeaponTraitDef>>();
            if (traits == null) return;

            // 移除所有 null 的武器特性引用（无效数据，保留只会持续引发空引用）
            int removed = traits.RemoveAll(t => t == null);
            if (removed > 0)
            {
                LogUtil.Warning($"[QING_Traits] 已清理 {removed} 个无效的武器特性引用（Persona 武器特性数据缺失），问题已修复。");
            }
        }

        // ============ B. 防御：TransformValue 跳过 null ============

        /// <summary>
        /// StatPart_WeaponTraitsMarketValueOffset.TransformValue 前缀补丁
        /// 原方法遍历 traits 时若遇到 null 元素会抛空引用，这里手动累加非 null 部分，
        /// 发现 null 时跳过原方法（返回 false），从防御层面避免红字。
        /// </summary>
        [HarmonyPatch(typeof(StatPart_WeaponTraitsMarketValueOffset), nameof(StatPart_WeaponTraitsMarketValueOffset.TransformValue))]
        [HarmonyPrefix]
        static bool TransformValue_Prefix(StatRequest req, ref float val)
        {
            if (!req.HasThing) return true;
            CompBladelinkWeapon comp = req.Thing.TryGetComp<CompBladelinkWeapon>();
            if (comp == null) return true;

            List<WeaponTraitDef> traits = comp.TraitsListForReading;
            if (traits.NullOrEmpty()) return true;

            // 手动累加，跳过 null 元素
            bool hasNull = false;
            for (int i = 0; i < traits.Count; i++)
            {
                if (traits[i] == null) { hasNull = true; continue; }
                val += traits[i].marketValueOffset;
            }

            if (hasNull)
            {
                // 一次性警告，防止刷屏
                Log.WarningOnce("[QING_Traits] 检测到 Persona 武器存在无效特性数据，已自动跳过（价格偏移不受影响）。", 830231);
                return false; // 跳过原方法，避免空引用
            }
            return true;
        }

        // ============ B2. 防御：ExplanationPart 跳过 null ============

        /// <summary>
        /// StatPart_WeaponTraitsMarketValueOffset.ExplanationPart 前缀补丁
        /// 价格解释（UI 详情面板）同样会遍历 traits，若存在 null 元素则直接返回空说明，
        /// 防止打开装备详情时二次崩溃。
        /// </summary>
        [HarmonyPatch(typeof(StatPart_WeaponTraitsMarketValueOffset), nameof(StatPart_WeaponTraitsMarketValueOffset.ExplanationPart))]
        [HarmonyPrefix]
        static bool ExplanationPart_Prefix(StatRequest req, ref string __result)
        {
            if (!req.HasThing) return true;
            CompBladelinkWeapon comp = req.Thing.TryGetComp<CompBladelinkWeapon>();
            if (comp == null) return true;

            List<WeaponTraitDef> traits = comp.TraitsListForReading;
            if (traits.NullOrEmpty()) return true;

            // 存在 null 元素，直接返回空说明并跳过原方法
            for (int i = 0; i < traits.Count; i++)
            {
                if (traits[i] == null)
                {
                    __result = null;
                    return false;
                }
            }
            return true;
        }
    }
}
