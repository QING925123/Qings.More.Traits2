using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 强制染色覆盖补丁
    /// 用于在Trait Rarity Colors等染色模组执行后，重新应用本模组的特性颜色
    /// 确保当用户开启"强制染色"选项时，本模组的颜色设置优先级最高
    /// </summary>
    [StaticConstructorOnStartup]
    public static class Patch_ForceColorOverride
    {
        /// <summary>
        /// 静态构造函数 - 在程序集加载时自动执行
        /// </summary>
        static Patch_ForceColorOverride()
        {
            // 走总线申请分线通道：目标类型来自 Trait Rarity Colors 模组，
            // 运行时才能确定其是否在场，属于外部 Mod 兼容场景。
            // 通道 ID 已由 "Q.M.Patch.ForceColorOverride" 对齐为
            // "QING_Traits.ForceColorOverride"，分线通道统一使用 QING_Traits.* 前缀
            //（Q.M.Patch.* 保留给主干本体）。
            Harmony harmony = QING_Traits.PatchSystem.PatchRegistry.GetFallbackChannel(
                "QING_Traits.ForceColorOverride",
                QING_Traits.PatchSystem.PatchFallbackReason.ExternalModCompat,
                "Patch_强制染色覆盖.cs",
                "TraitRarityColors");

            // 尝试补丁 Trait Rarity Colors 模组的静态构造函数
            // 如果该模组存在，在其执行后重新应用我们的颜色
            TryPatchTraitRarityColors(harmony);
        }

        /// <summary>
        /// 尝试补丁 Trait Rarity Colors 模组
        /// </summary>
        private static void TryPatchTraitRarityColors(Harmony harmony)
        {
            try
            {
                // 查找 Trait Rarity Colors 模组的主类
                // 类名: TraitRarityColors.TraitRarityColors
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                
                foreach (Assembly assembly in assemblies)
                {
                    // 查找 TraitRarityColors 命名空间下的 TraitRarityColors 类
                    Type traitRarityColorsType = assembly.GetType("TraitRarityColors.TraitRarityColors");
                    
                    if (traitRarityColorsType != null)
                    {
                        // 找到了 Trait Rarity Colors 模组
                        LogUtil.Message("[QING_Traits] 检测到 Trait Rarity Colors 模组，注册染色覆盖补丁");

                        // 获取静态构造函数（.cctor）
                        ConstructorInfo staticConstructor = traitRarityColorsType.TypeInitializer;
                        
                        if (staticConstructor != null)
                        {
                            // 注册后置补丁，在其静态构造函数执行后重新应用我们的颜色
                            harmony.Patch(
                                staticConstructor,
                                postfix: new HarmonyMethod(typeof(Patch_ForceColorOverride), nameof(Postfix_TraitRarityColors))
                            );

                            LogUtil.Message("[QING_Traits] Trait Rarity Colors 染色覆盖补丁注册成功");
                        }
                        
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                // 补丁失败不影响模组正常运行
                LogUtil.Warning($"[QING_Traits] Trait Rarity Colors 染色覆盖补丁注册失败: {ex.Message}");
            }
        }

        /// <summary>
        /// Trait Rarity Colors 静态构造函数的后置补丁
        /// 在其执行完成后，检查是否需要重新应用我们的颜色
        /// </summary>
        public static void Postfix_TraitRarityColors()
        {
            try
            {
                // 检查是否启用了强制染色
                if (Qing_Mod.Settings != null && Qing_Mod.Settings.ForceColorOverride)
                {
                    LogUtil.Message("[QING_Traits] 强制染色已启用，重新应用特性颜色...");

                    // 延迟执行，确保 Trait Rarity Colors 完全执行完毕
                    LongEventHandler.ExecuteWhenFinished(() =>
                    {
                        // 重新应用我们的颜色设置
                        TraitRaritySystem.TraitColorLoader.ReloadColors();
                        
                        // 重新应用用户的自定义设置
                        Qing_Mod.Settings.ApplySettings();
                        Qing_Mod.Settings.ApplyPriceSettings();

                        LogUtil.Message("[QING_Traits] 特性颜色重新应用完成");
                    });
                }
                else
                {
                    LogUtil.Message("[QING_Traits] 强制染色未启用，保留 Trait Rarity Colors 的颜色设置");
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] 强制染色覆盖执行失败: {ex.Message}");
            }
        }
    }
}
