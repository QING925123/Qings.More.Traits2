using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 基础生体电池 - 电力组件属性
    /// 简化版：固定输出300W，无需特性判断
    /// 使用 CompPowerTrader，通过 Harmony 补丁实现独立输出
    /// </summary>
    public class CompProperties_BasicBioBattery : CompProperties_Power
    {
        /// <summary>固定电力输出（W），默认300W</summary>
        public float fixedOutput = 300f;

        public CompProperties_BasicBioBattery()
        {
            compClass = typeof(CompBasicBioBattery);
        }
    }

    /// <summary>
    /// 基础生体电池 - 电力组件
    /// 使用 CompPowerTrader，通过 Harmony 补丁实现独立输出
    /// 空置时 PowerOn = false，连接线消失；有殖民者时 PowerOn = true
    /// </summary>
    public class CompBasicBioBattery : CompPowerTrader
    {
        public CompProperties_BasicBioBattery PropsBasic => (CompProperties_BasicBioBattery)props;

        /// <summary>当前实际输出功率</summary>
        private float currentOutput = 0f;

        /// <summary>
        /// 设置发电功率输出（W）
        /// 通过控制 PowerOn 和 Harmony 补丁存储独立值
        /// </summary>
        public void SetPowerOutput(float watts)
        {
            currentOutput = watts;
            
            if (watts > 0)
            {
                // 发电：PowerOn=true（连接线显示）
                PowerOn = true;
                // 通过补丁设置独立输出值
                Patches.Patch_CompPowerTrader_PowerOutput.SetBioGeneratorOutput(this, watts);
            }
            else
            {
                // 不发电：PowerOn=false（连接线消失）
                PowerOn = false;
                // 清除输出记录
                Patches.Patch_CompPowerTrader_PowerOutput.SetBioGeneratorOutput(this, 0f);
            }
        }

        // 移除 CompInspectStringExtra()，电力输出已在建筑类的 GetInspectString() 中显示
    }
}
