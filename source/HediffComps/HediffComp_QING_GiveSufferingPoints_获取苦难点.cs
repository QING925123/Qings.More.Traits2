using System;
using Verse;
using RimWorld;
using QING_Traits.Storytellers;

namespace QING_Traits
{
    /// <summary>
    /// 苦难点获取组件的核心实现
    /// 实现周期性获取苦难点的功能
    /// </summary>
    public class HediffComp_QING_GiveSufferingPoints : HediffComp, ISelfManagedHediffComp
    {
        /// <summary>
        /// 获取组件属性
        /// </summary>
        public HediffCompProperties_QING_GiveSufferingPoints Props
        {
            get
            {
                return (HediffCompProperties_QING_GiveSufferingPoints)this.props;
            }
        }

        /// <summary>
        /// 剩余时间计数器（Tick）
        /// </summary>
        private int remainingTicks;

        /// <summary>
        /// 组件初始化时调用
        /// </summary>
        public override void CompPostMake()
        {
            base.CompPostMake();
            remainingTicks = Props.intervalTicks;
        }

        /// <summary>
        /// 每帧更新方法
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            if (base.Pawn == null || base.Pawn.Dead || !base.Pawn.Spawned)
                return;

            UpdateCounter();
        }

        /// <summary>
        /// 更新计数器并触发获取逻辑
        /// </summary>
        private void UpdateCounter()
        {
            remainingTicks--;

            if (remainingTicks <= 0)
            {
                GiveSufferingPoints();
                remainingTicks = Props.intervalTicks;
            }
        }

        /// <summary>
        /// 获取苦难点
        /// </summary>
        private void GiveSufferingPoints()
        {
            var gameComponent = Current.Game?.GetComponent<GameComponent_QingMing>();
            if (gameComponent == null)
            {
                Log.Warning($"[青茗] 无法获取GameComponent_QingMing，苦难点获取失败");
                return;
            }

            string hediffLabel = base.Pawn.health.hediffSet.GetFirstHediffOfDef(this.parent.def)?.def?.label ?? "未知";

            gameComponent.AddSufferingPoints(
                Props.sufferingPoints,
                hediffLabel,
                base.Pawn,
                Storytellers.SufferingRecordType.DailyTrait,
                hediffLabel
            );

            if (Props.showMessage)
            {
                string messageKey = string.IsNullOrEmpty(Props.messageKey) 
                    ? "QING_GiveSufferingPoints_Message" 
                    : Props.messageKey;

                Messages.Message(
                    messageKey.Translate(base.Pawn.Named("PAWN"), hediffLabel, Props.sufferingPoints),
                    base.Pawn,
                    Props.messageType
                );
            }
        }

        /// <summary>
        /// 在健康状态面板上显示额外信息
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                string extraInfo = "QING_GiveSufferingPoints_Title".Translate() + "\n";
                extraInfo += "QING_GiveSufferingPoints_Config".Translate(
                    FormatTime(Props.intervalTicks),
                    Props.sufferingPoints,
                    FormatTime(remainingTicks)
                );
                return extraInfo;
            }
        }

        /// <summary>
        /// 格式化时间显示
        /// </summary>
        private string FormatTime(float ticks)
        {
            const float TICKS_PER_DAY = 60000f;
            const float TICKS_PER_HOUR = 3600f;
            const float TICKS_PER_SECOND = 60f;

            if (ticks >= TICKS_PER_DAY)
            {
                float days = ticks / TICKS_PER_DAY;
                return days.ToString("F1") + "天";
            }
            else if (ticks >= TICKS_PER_HOUR)
            {
                float hours = ticks / TICKS_PER_HOUR;
                return hours.ToString("F1") + "小时";
            }
            else if (ticks >= TICKS_PER_SECOND)
            {
                float seconds = ticks / TICKS_PER_SECOND;
                return seconds.ToString("F1") + "秒";
            }
            else
            {
                return ticks.ToString("F0") + "Tick";
            }
        }

        /// <summary>
        /// 数据序列化
        /// </summary>
        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref remainingTicks, "remainingTicks", Props.intervalTicks);
        }
    }
}
