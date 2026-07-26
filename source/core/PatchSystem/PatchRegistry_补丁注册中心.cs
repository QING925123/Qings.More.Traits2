using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Verse;

namespace QING_Traits.PatchSystem
{
    /// <summary>
    /// 补丁注册中心 - 统一管理和注册所有补丁模块
    /// 负责发现和初始化所有实现 IPatchModule 接口的模块
    /// </summary>
    [StaticConstructorOnStartup]
    public static class PatchRegistry
    {
        /// <summary>
        /// 已注册的模块列表
        /// </summary>
        private static readonly List<IPatchModule> registeredModules = [];

        /// <summary>
        /// Harmony实例
        /// </summary>
        private static readonly Harmony harmony;

        /// <summary>
        /// 静态构造函数 - 在程序集加载时自动执行
        /// </summary>
        static PatchRegistry()
        {
            LogUtil.Message("[QING PatchRegistry] 开始初始化...");
            harmony = new Harmony("Q.M.Patch");

            // 自动发现并注册所有补丁模块
            DiscoverAndRegisterModules();

            // 自动查找本项目中所有带有 [HarmonyPatch] 特性的类并应用补丁
            harmony.PatchAll();
            
            // 输出补丁注册信息
            LogUtil.Message("[QING PatchRegistry] 已自动注册所有 Harmony 补丁");
        }

        /// <summary>
        /// 发现并注册所有补丁模块
        /// </summary>
        private static void DiscoverAndRegisterModules()
        {
            try
            {
                // 获取当前程序集
                Assembly assembly = Assembly.GetExecutingAssembly();

                // 查找所有实现 IPatchModule 接口的非抽象类
                var moduleTypes = assembly.GetTypes()
                    .Where(t => typeof(IPatchModule).IsAssignableFrom(t)
                                && !t.IsInterface
                                && !t.IsAbstract
                                && !t.IsGenericType);

                foreach (Type type in moduleTypes)
                {
                    try
                    {
                        // 创建实例
                        IPatchModule module = (IPatchModule)Activator.CreateInstance(type);

                        // 注册模块
                        RegisterModule(module);
                    }
                    catch (Exception ex)
                    {
                        LogUtil.Error($"[PatchRegistry] 创建模块实例失败 {type.Name}: {ex.Message}");
                    }
                }

                LogUtil.Message($"[PatchRegistry] 成功注册 {registeredModules.Count} 个补丁模块");
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[PatchRegistry] 发现模块时出错: {ex.Message}");
            }
        }

        /// <summary>
        /// 注册单个模块
        /// </summary>
        /// <param name="module">要注册的模块</param>
        public static void RegisterModule(IPatchModule module)
        {
            if (module == null) return;

            if (!registeredModules.Contains(module))
            {
                registeredModules.Add(module);
                module.Patch(harmony);

                if (Qing_Mod.Settings?.ShowDebugLog == true)
                {
                    LogUtil.Message($"[PatchRegistry] 已注册模块: {module.ModuleName}");
                }
            }
        }

        /// <summary>
        /// 反注册单个模块
        /// </summary>
        /// <param name="module">要反注册的模块</param>
        public static void UnregisterModule(IPatchModule module)
        {
            if (module == null) return;

            if (registeredModules.Contains(module))
            {
                module.Unpatch(harmony);
                registeredModules.Remove(module);

                if (Qing_Mod.Settings?.ShowDebugLog == true)
                {
                    LogUtil.Message($"[PatchRegistry] 已反注册模块: {module.ModuleName}");
                }
            }
        }

        /// <summary>
        /// 获取所有已注册的模块
        /// </summary>
        /// <returns>模块列表的副本</returns>
        public static IReadOnlyList<IPatchModule> GetRegisteredModules()
        {
            return registeredModules.AsReadOnly();
        }

        /// <summary>
        /// 获取指定名称的模块
        /// </summary>
        /// <param name="moduleName">模块名称</param>
        /// <returns>找到的模块，未找到则返回null</returns>
        public static IPatchModule GetModule(string moduleName)
        {
            return registeredModules.FirstOrDefault(m => m.ModuleName == moduleName);
        }

        /// <summary>
        /// 反注册所有模块
        /// </summary>
        public static void UnregisterAllModules()
        {
            foreach (var module in registeredModules.ToList())
            {
                UnregisterModule(module);
            }
        }
    }
}
