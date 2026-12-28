using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 基础生体电池 - 电力组件属性
    /// 简化版：固定输出300W，无需特性判断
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
        public override void SetUpPowerVars()
        {
            base.SetUpPowerVars();
            if (parent is Building_BasicBioBattery battery)
            {
                battery.UpdatePowerOutput();
            }
        }

        public CompProperties_BasicBioBattery PropsBasic => (CompProperties_BasicBioBattery)props;

        /// <summary> 设置当前建筑的发电功率（W） </summary>
        public void SetPowerOutput(float watts)
        {
            PowerOutput = watts;
            PowerOn = watts > 0f;
        }

        // 移除 CompInspectStringExtra()，电力输出已在建筑类的 GetInspectString() 中显示
    }
}
