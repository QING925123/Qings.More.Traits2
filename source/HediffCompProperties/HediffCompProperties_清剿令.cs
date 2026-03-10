using System;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 清剿令组件属性
    /// </summary>
    public class HediffCompProperties_ClearanceOrder : HediffCompProperties
    {
        /// <summary>
        /// 任务触发间隔（tick）
        /// 默认15天（900000 ticks）
        /// </summary>
        public int questIntervalTicks = 900000;

        /// <summary>
        /// 是否在触发任务时发送通知消息
        /// </summary>
        public bool sendNotification = true;

        public HediffCompProperties_ClearanceOrder()
        {
            compClass = typeof(HediffComp_ClearanceOrder);
        }

        /// <summary>
        /// 配置检查
        /// </summary>
        public override void PostLoad()
        {
            base.PostLoad();

            // 确保间隔至少为1天
            if (questIntervalTicks < 60000)
                questIntervalTicks = 60000;
        }
    }
}