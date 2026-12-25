using System;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 心情Worker：检测低温环境并产生相应的心情效果
    /// </summary>
    public class ThoughtWorker_LowTemperatureSensitive : ThoughtWorker
    {
        /// <summary>
        /// 检查当前状态，判断是否应该触发心情
        /// </summary>
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || !p.Spawned)
            {
                return ThoughtState.Inactive;
            }

            // 获取当前环境温度
            float currentTemperature = p.AmbientTemperature;

            // 判断温度是否低于-20度
            if (currentTemperature < -20f)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            // 温度不低于-20度，无特殊心情
            return ThoughtState.Inactive;
        }
    }
}
