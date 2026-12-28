using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 生体发电机 - 电力组件属性
    /// </summary>
    public class CompProperties_BioGenerator : CompProperties_Power
    {
        /// <summary>最大输出功率（W）：与建筑类常量 MaxPowerOutput 保持一致，统一为 25000W</summary>
        public float maxOutput = 25000f;
        
        public CompProperties_BioGenerator()
        {
            compClass = typeof(CompBioGenerator);
        }
    }

    /// <summary>
    /// 生体发电机 - 电力组件
    /// 每个发电机独立计算，不影响其他同类建筑
    /// </summary>
    public class CompBioGenerator : CompPowerTrader
    {
        public override void SetUpPowerVars()
        {
            base.SetUpPowerVars();
            // 接入电网时原版会再次初始化功率，须在这里恢复舱内角色的输出。
            if (parent is Building_BioGenerator generator)
            {
                generator.UpdatePowerOutput();
            }
        }

        /// <summary> 设置当前建筑的发电功率（W） </summary>
        public void SetPowerOutput(float watts)
        {
            PowerOutput = watts;
            PowerOn = watts > 0f;
        }

        // 移除 CompInspectStringExtra()，电力输出已在建筑类的 GetInspectString() 中显示
    }
}
