using HarmonyLib;
using RimWorld;
using System;
using System.Reflection;
using Verse;

namespace QING_Traits.PatchSystem.Settings;

/// <summary>
/// 设置管理模块 - 处理与模组设置相关的补丁
/// </summary>
public class PatchManager_Settings_设置管理 : IPatchModule
{
    /// <summary>
    /// 模块名称
    /// </summary>
    public string ModuleName => "Settings";
    
    /// <summary>
    /// 模块描述
    /// </summary>
    public string ModuleDescription => "处理与模组设置相关的补丁，包括设置应用和特性生成控制";

    /// <summary>
    /// 应用补丁
    /// </summary>
    /// <param name="harmony">Harmony实例</param>
    public void Patch(Harmony harmony)
    {
        // 注册ModSettings相关补丁
        RegisterModSettingsPatches(harmony);

        // 注册匠师同盟制作品质提升补丁
        RegisterCraftsmanAlliancePatches(harmony);
    }

    /// <summary>
    /// 注册ModSettings相关补丁
    /// </summary>
    /// <param name="harmony">Harmony实例</param>
    private void RegisterModSettingsPatches(Harmony harmony)
    {
        // 注册价格设置应用补丁 - 在 ModSettings 读取完成后应用
        harmony.Patch(
            AccessTools.Method(typeof(ModSettings), nameof(ModSettings.ExposeData)),
            postfix: new HarmonyMethod(typeof(ModSettings_ExposeData_Patch), nameof(ModSettings_ExposeData_Patch.Postfix))
        );

        // 注册特性添加拦截补丁（根据模组设置）
        harmony.Patch(
            AccessTools.Method(typeof(TraitSet), nameof(TraitSet.GainTrait)),
            prefix: new HarmonyMethod(typeof(TraitSet_GainTrait_Setting_Patch), nameof(TraitSet_GainTrait_Setting_Patch.Prefix))
        );
    }

    /// <summary>
    /// 注册匠师同盟制作品质提升补丁
    /// </summary>
    /// <param name="harmony">Harmony实例</param>
    private void RegisterCraftsmanAlliancePatches(Harmony harmony)
    {
        try
        {
            // 尝试获取匠师同盟补丁的注册方法
            Type craftsmanAllianceType = Type.GetType("QING_Traits.CraftsmanAlliance_CraftingQualityPatch");
            if (craftsmanAllianceType != null)
            {
                MethodInfo registerMethod = craftsmanAllianceType.GetMethod("RegisterPatch", BindingFlags.Public | BindingFlags.Static);
                if (registerMethod != null)
                {
                    registerMethod.Invoke(null, new object[] { harmony });
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error($"[QING_Traits] 注册匠师同盟补丁失败: {ex.Message}");
        }
    }

    /// <summary>
    /// 补丁：在 ModSettings 读取完成后应用设置
    /// 注意：主要的设置应用逻辑已移至 Qing_Mod 构造函数中的 LongEventHandler.ExecuteWhenFinished()
    /// 此补丁作为备用，确保在存档加载时也能正确应用设置
    /// </summary>
    public static class ModSettings_ExposeData_Patch
    {
        /// <summary>
        /// 后置补丁：在ModSettings读取完成后应用设置
        /// </summary>
        /// <param name="__instance">ModSettings实例</param>
        public static void Postfix(ModSettings __instance)
        {
            // 确保是 Qing_ModSettings 类型
            if (__instance is not Qing_ModSettings qingSettings) return;

            // 在读取数据后应用设置
            // Scribe.mode 可能为 PostLoadInit 或 LoadingVars
            if (Scribe.mode == LoadSaveMode.PostLoadInit || Scribe.mode == LoadSaveMode.LoadingVars)
            {
                // 存档加载时重新应用设置
                qingSettings.ApplySettings();
                qingSettings.ApplyPriceSettings();

                if (qingSettings.ShowDebugLog)
                    Log.Message("[QING_Traits] 存档加载完成，已重新应用控制面板设置");
            }
        }
    }

    /// <summary>
    /// 补丁：特性添加拦截（根据模组设置）
    /// </summary>
    public static class TraitSet_GainTrait_Setting_Patch
    {
        /// <summary>
        /// 前置补丁：拦截特性添加
        /// </summary>
        /// <param name="trait">要添加的特性</param>
            /// <param name="suppressConflicts">是否抑制冲突</param>
            /// <param name="___pawn">拥有特性的角色</param>
            /// <returns>是否继续执行原方法</returns>
            public static bool Prefix(global::RimWorld.Trait trait, bool suppressConflicts, Pawn ___pawn)
        {
            // 仅在 Pawn 生成过程中拦截
            if (PawnGenerator.IsBeingGenerated(___pawn))
            {
                // 基因赋予通常 suppressConflicts 为 true，直接放行
                // 其他强制添加方式也会设置 suppressConflicts 为 true
                if (suppressConflicts) return true;

                if (Qing_Mod.Settings != null)
                {
                    global::RimWorld.TraitDegreeData data = trait.def.DataAtDegree(trait.Degree);

                    // 关键修复：检查特性的原始 commonality
                    // 如果原始值就是 0，说明该特性本来就是设计为强制添加的（如黑龙公主的特性）
                    // 这类特性不应该被拦截，因为它们通过 forcedTraitsChance 等机制强制添加
                    if (Qing_ModSettings.originalCommonalities.TryGetValue(data, out float originalVal))
                    {
                        if (originalVal <= 0f)
                        {
                            // 原始概率为 0，说明是强制添加特性，放行
                            return true;
                        }
                    }

                    // 获取当前设置的绝对值
                    float currentVal = Qing_Mod.Settings.GetCommonality(trait.def, data);

                    // 如果用户将几率设为 0 (禁用)，则拦截
                    if (currentVal <= 0f)
                    {
                        return false; // 拦截添加
                    }
                }
            }
            return true; // 继续执行原方法
        }
    }

    public void Unpatch(Harmony harmony)
    {
        // 移除ModSettings相关补丁
        harmony.Unpatch(
            AccessTools.Method(typeof(ModSettings), nameof(ModSettings.ExposeData)),
            HarmonyPatchType.Postfix,
            harmony.Id
        );

        // 移除特性添加拦截补丁
        harmony.Unpatch(
            AccessTools.Method(typeof(TraitSet), nameof(TraitSet.GainTrait)),
            HarmonyPatchType.Prefix,
            harmony.Id
        );
    }
}