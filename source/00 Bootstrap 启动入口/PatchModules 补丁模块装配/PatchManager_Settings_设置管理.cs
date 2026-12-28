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
    /// 模块描述：返回类型名作为英文标识（原中文描述属于死数据，已清理）
    /// </summary>
    public string ModuleDescription => GetType().Name;
    
    /// <summary>
    /// 模块描述
    /// </summary>

    /// <summary>
    /// 应用补丁
    /// </summary>
    /// <param name="harmony">Harmony实例</param>
    public void Patch(Harmony harmony)
    {
        // 注册ModSettings相关补丁
        RegisterModSettingsPatches(harmony);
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

        // GainTrait 的设置判断统一由 Trait 模块在记录变更前执行。
    }

    /// <summary>
    /// 补丁：在 ModSettings 读取完成后应用设置
    /// 注意：主要的设置应用逻辑已移至 Qing_Mod 构造函数中的 LongEventHandler.ExecuteWhenFinished()
    /// 此补丁作为备用，确保在存档加载时也能正确应用设置
    /// </summary>
    internal static class ModSettings_ExposeData_Patch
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
                    LogUtil.Message("存档加载完成，已重新应用控制面板设置");
            }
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
    }
}
