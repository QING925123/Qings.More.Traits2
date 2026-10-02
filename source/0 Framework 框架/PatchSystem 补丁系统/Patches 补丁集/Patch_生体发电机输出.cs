using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 生体发电机电力输出补丁
    /// 劫持 CompPowerTrader 的 PowerOutput 属性，让每个建筑独立计算输出
    /// 解决多个发电机互相影响的问题
    /// </summary>
    [HarmonyPatch(typeof(CompPowerTrader), nameof(CompPowerTrader.PowerOutput), MethodType.Getter)]
    public static class Patch_CompPowerTrader_PowerOutput
    {
        /// <summary>
        /// 存储每个生体发电机的独立输出值
        /// Key: CompPowerTrader 的实例哈希码（确保每个组件独立）
        /// Value: 当前输出功率（W）
        /// </summary>
        private static readonly Dictionary<int, float> bioGeneratorOutputs = [];

        /// <summary>
        /// 设置生体发电机的输出功率
        /// </summary>
        /// <param name="comp">电力组件实例</param>
        /// <param name="watts">输出功率（W）</param>
        public static void SetBioGeneratorOutput(CompPowerTrader comp, float watts)
        {
            if (comp == null) return;
            int key = comp.GetHashCode();
            if (watts > 0)
            {
                bioGeneratorOutputs[key] = watts;
            }
            else if (bioGeneratorOutputs.ContainsKey(key))
            {
                bioGeneratorOutputs.Remove(key);
            }
        }

        /// <summary>
        /// 获取生体发电机的输出功率
        /// </summary>
        public static float GetBioGeneratorOutput(CompPowerTrader comp)
        {
            if (comp == null) return 0f;
            int key = comp.GetHashCode();
            return bioGeneratorOutputs.TryGetValue(key, out float output) ? output : 0f;
        }

        /// <summary>
        /// 清理生体发电机的输出记录（建筑销毁时调用）
        /// </summary>
        public static void ClearBioGeneratorOutput(CompPowerTrader comp)
        {
            if (comp == null) return;
            int key = comp.GetHashCode();
            bioGeneratorOutputs.Remove(key);
        }

        /// <summary>
        /// 劫持 PowerOutput 属性获取
        /// 如果是生体发电机组件，返回独立计算的输出值
        /// </summary>
        public static bool Prefix(CompPowerTrader __instance, ref float __result)
        {
            // 检查是否为生体发电机或基础生体电池
            if (__instance.parent is Building building)
            {
                // 生体发电机
                if (building is Building_BioGenerator)
                {
                    float output = GetBioGeneratorOutput(__instance);
                    __result = output;
                    return false; // 跳过原版逻辑
                }
                // 基础生体电池
                if (building is Building_BasicBioBattery)
                {
                    float output = GetBioGeneratorOutput(__instance);
                    __result = output;
                    return false; // 跳过原版逻辑
                }
            }
            return true; // 继续原版逻辑
        }
    }

    /// <summary>
    /// 生体发电机建筑销毁时清理输出记录
    /// </summary>
    [HarmonyPatch(typeof(Building), nameof(Building.Destroy))]
    public static class Patch_Building_Destroy
    {
        public static void Prefix(Building __instance)
        {
            if (__instance is Building_BioGenerator or Building_BasicBioBattery)
            {
                CompPowerTrader comp = __instance.GetComp<CompPowerTrader>();
                Patch_CompPowerTrader_PowerOutput.ClearBioGeneratorOutput(comp);
            }
        }
    }
}
