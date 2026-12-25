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
    /// 使用 CompPowerTrader，通过 Harmony 补丁实现独立输出
    /// 每个发电机独立计算，不影响其他同类建筑
    /// </summary>
    public class CompBioGenerator : CompPowerTrader
    {
        /// <summary>当前实际输出功率</summary>
        private float currentOutput = 0f;

        /// <summary>
        /// 设置发电功率输出（W）
        /// 通过 Harmony 补丁存储独立值，避免共享属性问题
        /// </summary>
        public void SetPowerOutput(float watts)
        {
            currentOutput = watts;
            
            if (watts > 0)
            {
                // 发电：设置 PowerOn=true（连接线显示）
                PowerOn = true;
                // 通过补丁设置独立输出值
                Patches.Patch_CompPowerTrader_PowerOutput.SetBioGeneratorOutput(this, watts);
            }
            else
            {
                // 不发电：设置 PowerOn=false（连接线消失）
                PowerOn = false;
                // 清除输出记录
                Patches.Patch_CompPowerTrader_PowerOutput.SetBioGeneratorOutput(this, 0f);
            }
        }

        // 移除 CompInspectStringExtra()，电力输出已在建筑类的 GetInspectString() 中显示
    }
}
