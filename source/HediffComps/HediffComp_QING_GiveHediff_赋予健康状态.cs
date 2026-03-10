using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 赋予健康状态组件的核心实现
    /// 实现周期性赋予健康状态的功能
    /// </summary>
    public class HediffComp_QING_GiveHediff : HediffComp, ISelfManagedHediffComp
    {
        /// <summary>
        /// 获取组件属性
        /// </summary>
        public HediffCompProperties_QING_GiveHediff Props
        {
            get
            {
                return (HediffCompProperties_QING_GiveHediff)this.props;
            }
        }

        /// <summary>
        /// 每个配置的剩余时间计数器
        /// Key: 配置索引, Value: 剩余Tick数
        /// </summary>
        private Dictionary<int, int> remainingTicksDict = new Dictionary<int, int>();

        /// <summary>
        /// 组件初始化时调用
        /// </summary>
        public override void CompPostMake()
        {
            base.CompPostMake();
            InitializeCounters();
        }

        /// <summary>
        /// 初始化所有计数器
        /// </summary>
        private void InitializeCounters()
        {
            remainingTicksDict.Clear();
            if (Props.hediffGiveConfigs != null)
            {
                for (int i = 0; i < Props.hediffGiveConfigs.Count; i++)
                {
                    var config = Props.hediffGiveConfigs[i];
                    remainingTicksDict[i] = config.intervalTicks;
                }
            }
        }

        /// <summary>
        /// 每帧更新方法
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            if (base.Pawn == null || base.Pawn.Dead || !base.Pawn.Spawned)
                return;

            UpdateCounters();
        }

        /// <summary>
        /// 更新计数器并触发赋予逻辑
        /// </summary>
        private void UpdateCounters()
        {
            if (Props.hediffGiveConfigs == null || Props.hediffGiveConfigs.Count == 0)
                return;

            for (int i = 0; i < Props.hediffGiveConfigs.Count; i++)
            {
                var config = Props.hediffGiveConfigs[i];

                if (config.hediffDef == null)
                    continue;

                if (!remainingTicksDict.ContainsKey(i))
                    remainingTicksDict[i] = config.intervalTicks;

                remainingTicksDict[i]--;

                if (remainingTicksDict[i] <= 0)
                {
                    GiveHediff(config);
                    remainingTicksDict[i] = config.intervalTicks;
                }
            }
        }

        /// <summary>
        /// 赋予健康状态
        /// </summary>
        private void GiveHediff(HediffGiveConfig config)
        {
            if (config.hediffDef == null)
                return;

            BodyPartRecord part = null;
            if (config.targetBodyPart != null)
            {
                part = base.Pawn.RaceProps.body.AllParts.FirstOrDefault(x => x.def == config.targetBodyPart);
            }

            if (config.removeOldHediff)
            {
                RemoveOldHediff(config.hediffDef, part);
            }

            var hediff = HediffMaker.MakeHediff(config.hediffDef, base.Pawn, part);
            hediff.Severity = config.severity;

            if (config.durationTicks > 0)
            {
                hediff.TryGetComp<HediffComp_Disappears>()?.SetDuration(config.durationTicks);
            }
            // 永久状态：确保没有消失组件（如果存在则设置为一个非常长的时间）
            else if (config.durationTicks == -1)
            {
                var disappearsComp = hediff.TryGetComp<HediffComp_Disappears>();
                if (disappearsComp != null)
                {
                    // 设置一个非常长的时间，近似永久
                    disappearsComp.ticksToDisappear = int.MaxValue;
                }
            }

            base.Pawn.health.AddHediff(hediff);

            if (config.showMessage && !config.messageKey.NullOrEmpty())
            {
                Messages.Message(config.messageKey.Translate(base.Pawn.Named("PAWN")), base.Pawn, MessageTypeDefOf.NeutralEvent);
            }
        }

        /// <summary>
        /// 移除旧的同名健康状态
        /// </summary>
        private void RemoveOldHediff(HediffDef hediffDef, BodyPartRecord part)
        {
            var oldHediffs = base.Pawn.health.hediffSet.hediffs
                .Where(h => h.def == hediffDef && (part == null || h.Part == part))
                .ToList();

            foreach (var oldHediff in oldHediffs)
            {
                base.Pawn.health.RemoveHediff(oldHediff);
            }
        }

        /// <summary>
        /// 在健康状态面板上显示额外信息
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                if (Props.hediffGiveConfigs == null || Props.hediffGiveConfigs.Count == 0)
                    return "";

                string extraInfo = "QING_GiveHediff_Title".Translate() + "\n";

                for (int i = 0; i < Props.hediffGiveConfigs.Count; i++)
                {
                    var config = Props.hediffGiveConfigs[i];
                    if (config.hediffDef == null)
                        continue;

                    if (!remainingTicksDict.ContainsKey(i))
                        remainingTicksDict[i] = config.intervalTicks;

                    // 计算剩余时间和间隔时间
                    float remainingTicks = remainingTicksDict[i];
                    float intervalTicks = config.intervalTicks;

                    extraInfo += "\n";
                    extraInfo += "QING_GiveHediff_Config".Translate(
                        config.hediffDef.LabelCap,
                        FormatTime(intervalTicks),
                        FormatTime(remainingTicks)
                    );

                    if (config.durationTicks > 0)
                    {
                        extraInfo += "\n  " + "QING_GiveHediff_Duration".Translate(FormatTime(config.durationTicks));
                    }
                    else if (config.durationTicks == -1)
                    {
                        extraInfo += "\n  " + "QING_GiveHediff_Duration_Permanent".Translate();
                    }
                }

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

            Scribe_Collections.Look(ref remainingTicksDict, "remainingTicksDict", LookMode.Value, LookMode.Value);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (remainingTicksDict == null)
                    remainingTicksDict = new Dictionary<int, int>();

                if (Props.hediffGiveConfigs != null)
                {
                    for (int i = 0; i < Props.hediffGiveConfigs.Count; i++)
                    {
                        if (!remainingTicksDict.ContainsKey(i))
                            remainingTicksDict[i] = Props.hediffGiveConfigs[i].intervalTicks;
                    }
                }
            }
        }
    }
}
