using System.Collections.Generic;
using System.Linq;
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
        public HediffCompProperties_QING_GiveHediff Props => (HediffCompProperties_QING_GiveHediff)this.props;

        /// <summary>
        /// 每个配置的剩余时间计数器（独立模式）
        /// Key: 配置索引, Value: 剩余Tick数
        /// </summary>
        private readonly Dictionary<int, int> remainingTicksDict = [];

        /// <summary>
        /// 随机选择组的数据结构
        /// Key: 间隔时间, Value: 该组的配置索引列表
        /// </summary>
        private readonly Dictionary<int, List<int>> randomSelectionGroups = [];

        /// <summary>
        /// 随机选择组的共享计时器
        /// Key: 间隔时间, Value: 剩余Tick数
        /// </summary>
        private readonly Dictionary<int, int> groupRemainingTicksDict = [];

        /// <summary>
        /// 是否已初始化标志
        /// </summary>
        private bool initialized = false;

        /// <summary>
        /// 组件初始化时调用
        /// </summary>
        public override void CompPostMake()
        {
            base.CompPostMake();

            if (!initialized)
            {
                InitializeCounters();
                initialized = true;
            }
        }

        /// <summary>
        /// 初始化所有计数器
        /// </summary>
        private void InitializeCounters()
        {
            remainingTicksDict.Clear();
            randomSelectionGroups.Clear();
            groupRemainingTicksDict.Clear();

            if (Props.hediffGiveConfigs != null)
            {
                // 先处理随机选择组，为未配置权重的项自动分配权重
                Dictionary<int, List<int>> tempRandomGroups = [];
                
                for (int i = 0; i < Props.hediffGiveConfigs.Count; i++)
                {
                    var config = Props.hediffGiveConfigs[i];

                    if (config.useRandomSelection)
                    {
                        // 随机选择模式：加入对应间隔时间的组
                        if (!tempRandomGroups.ContainsKey(config.intervalTicks))
                        {
                            tempRandomGroups[config.intervalTicks] = [];
                        }
                        tempRandomGroups[config.intervalTicks].Add(i);
                    }
                    else
                    {
                        // 独立模式：每个配置独立计时
                        remainingTicksDict[i] = config.intervalTicks;
                    }
                }

                // 为每个随机选择组中未配置权重的项自动分配权重
                foreach (var group in tempRandomGroups)
                {
                    List<int> configIndices = group.Value;
                    List<int> zeroWeightIndices = [];

                    // 找出权重为0或未设置的项
                    foreach (int index in configIndices)
                    {
                        if (Props.hediffGiveConfigs[index].weight <= 0)
                        {
                            zeroWeightIndices.Add(index);
                        }
                    }

                    // 如果有权重为0的项，将它们平均分配权重
                    if (zeroWeightIndices.Count > 0)
                    {
                        float assignedWeight = 1.0f;
                        foreach (int index in zeroWeightIndices)
                        {
                            Props.hediffGiveConfigs[index].weight = assignedWeight;
                        }
                    }

                    // 初始化该组的计时器
                    randomSelectionGroups[group.Key] = configIndices;
                    groupRemainingTicksDict[group.Key] = group.Key;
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

            // 处理独立模式的配置
            for (int i = 0; i < Props.hediffGiveConfigs.Count; i++)
            {
                var config = Props.hediffGiveConfigs[i];

                if (config.useRandomSelection)
                    continue;

                if (config.hediffDef == null && config.inspirationDef == null)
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

            // 处理随机选择组的配置
            foreach (var group in randomSelectionGroups)
            {
                int intervalTicks = group.Key;
                List<int> configIndices = group.Value;

                if (!groupRemainingTicksDict.ContainsKey(intervalTicks))
                    groupRemainingTicksDict[intervalTicks] = intervalTicks;

                groupRemainingTicksDict[intervalTicks]--;

                if (groupRemainingTicksDict[intervalTicks] <= 0)
                {
                    // 根据权重随机选择一个配置
                    int selectedIndex = SelectConfigByWeight(configIndices);
                    if (selectedIndex >= 0)
                    {
                        GiveHediff(Props.hediffGiveConfigs[selectedIndex]);
                    }
                    groupRemainingTicksDict[intervalTicks] = intervalTicks;
                }
            }
        }

        /// <summary>
        /// 根据权重随机选择一个配置
        /// </summary>
        private int SelectConfigByWeight(List<int> configIndices)
        {
            if (configIndices == null || configIndices.Count == 0)
                return -1;

            // 过滤出有效的配置（有 hediffDef 或 inspirationDef）
            var validConfigIndices = configIndices.Where(index => 
                Props.hediffGiveConfigs[index].hediffDef != null || 
                Props.hediffGiveConfigs[index].inspirationDef != null
            ).ToList();

            if (validConfigIndices.Count == 0)
                return -1;

            float totalWeight = 0f;
            foreach (int index in validConfigIndices)
            {
                totalWeight += Props.hediffGiveConfigs[index].weight;
            }

            if (totalWeight <= 0)
                return validConfigIndices[0];

            // 使用联机兼容的确定性随机数，确保联机同步
            float randomValue = MPSafeRandom.Value(Pawn, "SelectConfigByWeight") * totalWeight;
            float currentWeight = 0f;

            foreach (int index in validConfigIndices)
            {
                currentWeight += Props.hediffGiveConfigs[index].weight;
                if (randomValue <= currentWeight)
                    return index;
            }

            return validConfigIndices[validConfigIndices.Count - 1];
        }

        /// <summary>
        /// 计算指定配置在随机选择组中的概率（百分比）
        /// </summary>
        private float CalculateProbability(List<int> configIndices, int targetIndex)
        {
            if (configIndices == null || configIndices.Count == 0)
                return 0f;

            float totalWeight = 0f;
            foreach (int index in configIndices)
            {
                totalWeight += Props.hediffGiveConfigs[index].weight;
            }

            if (totalWeight <= 0)
                return 0f;

            float targetWeight = Props.hediffGiveConfigs[targetIndex].weight;
            return (targetWeight / totalWeight * 100f);
        }

        /// <summary>
        /// 赋予健康状态或触发灵感
        /// </summary>
        private void GiveHediff(HediffGiveConfig config)
        {
            // 优先处理灵感触发
            if (config.inspirationDef != null)
            {
                TriggerInspiration(config);
                return;
            }

            // 处理健康状态赋予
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

            if (config.showMessage)
            {
                string message;
                if (!config.messageText.NullOrEmpty())
                {
                    // 直接使用自然语言消息
                    message = config.messageText;
                }
                else if (!config.messageKey.NullOrEmpty())
                {
                    // 使用翻译key
                    message = config.messageKey.Translate(base.Pawn.Named("PAWN"));
                }
                else
                {
                    return;
                }
                
                Messages.Message(message, base.Pawn, MessageTypeDefOf.NeutralEvent);
            }
        }

        /// <summary>
        /// 触发灵感
        /// </summary>
        private void TriggerInspiration(HediffGiveConfig config)
        {
            if (config.inspirationDef == null)
                return;

            // 使用联机兼容的确定性概率判断，确保联机同步
            if (!MPSafeRandom.Chance(config.inspirationChance, Pawn, "TriggerInspiration"))
                return;

            // 尝试触发灵感
            bool success = base.Pawn.mindState.inspirationHandler.TryStartInspiration(config.inspirationDef, null, true);

            if (success && config.showMessage)
            {
                string message;
                if (!config.messageText.NullOrEmpty())
                {
                    // 直接使用自然语言消息
                    message = config.messageText;
                }
                else if (!config.messageKey.NullOrEmpty())
                {
                    // 使用翻译key
                    message = config.messageKey.Translate(base.Pawn.Named("PAWN"));
                }
                else
                {
                    return;
                }
                
                Messages.Message(message, base.Pawn, MessageTypeDefOf.NeutralEvent);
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

                // 先显示独立模式的配置
                for (int i = 0; i < Props.hediffGiveConfigs.Count; i++)
                {
                    var config = Props.hediffGiveConfigs[i];
                    if ((config.hediffDef == null && config.inspirationDef == null) || config.useRandomSelection)
                        continue;

                    if (!remainingTicksDict.ContainsKey(i))
                        remainingTicksDict[i] = config.intervalTicks;

                    float remainingTicks = remainingTicksDict[i];
                    float intervalTicks = config.intervalTicks;

                    extraInfo += "\n";
                    
                    if (config.inspirationDef != null)
                    {
                        extraInfo += "QING_GiveHediff_InspirationConfig".Translate(
                            config.inspirationDef.LabelCap,
                            FormatTime(intervalTicks),
                            FormatTime(remainingTicks),
                            (config.inspirationChance * 100f).ToString("F1")
                        );
                    }
                    else if (config.hediffDef != null)
                    {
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
                }

                // 再显示随机选择组的配置
                foreach (var group in randomSelectionGroups)
                {
                    int intervalTicks = group.Key;
                    List<int> configIndices = group.Value;

                    if (configIndices.Count == 0)
                        continue;

                    if (!groupRemainingTicksDict.ContainsKey(intervalTicks))
                        groupRemainingTicksDict[intervalTicks] = intervalTicks;

                    float remainingTicks = groupRemainingTicksDict[intervalTicks];

                    extraInfo += "\n";
                    extraInfo += "QING_GiveHediff_RandomGroup".Translate(
                        FormatTime(intervalTicks),
                        FormatTime(remainingTicks)
                    );

                    foreach (int index in configIndices)
                    {
                        var config = Props.hediffGiveConfigs[index];
                        if (config.hediffDef == null && config.inspirationDef == null)
                            continue;

                        float weight = config.weight;
                        float probability = CalculateProbability(configIndices, index);

                        if (config.inspirationDef != null)
                        {
                            extraInfo += "\n  " + "QING_GiveHediff_RandomInspirationOption".Translate(
                                config.inspirationDef.LabelCap,
                                FormatTime(remainingTicks),
                                probability.ToString("F1"),
                                (config.inspirationChance * 100f).ToString("F1")
                            );
                        }
                        else if (config.hediffDef != null)
                        {
                            extraInfo += "\n  " + "QING_GiveHediff_RandomOption".Translate(
                                config.hediffDef.LabelCap,
                                probability.ToString("F1")
                            );

                            if (config.durationTicks > 0)
                            {
                                extraInfo += "\n    " + "QING_GiveHediff_Duration".Translate(FormatTime(config.durationTicks));
                            }
                            else if (config.durationTicks == -1)
                            {
                                extraInfo += "\n    " + "QING_GiveHediff_Duration_Permanent".Translate();
                            }
                        }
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

            var configs = Props.hediffGiveConfigs ?? [];

            if (Scribe.mode == LoadSaveMode.Saving)
            {
                // 保存时：遍历所有配置，保存其计时器
                for (int i = 0; i < configs.Count; i++)
                {
                    var config = configs[i];
                    if (!config.useRandomSelection && remainingTicksDict.TryGetValue(i, out int ticks))
                    {
                        string key = "timer_" + i;
                        Scribe_Values.Look(ref ticks, key, config.intervalTicks);
                    }
                }

                // 保存随机选择组的计时器
                foreach (var group in randomSelectionGroups)
                {
                    int intervalTicks = group.Key;
                    if (groupRemainingTicksDict.TryGetValue(intervalTicks, out int groupTicks))
                    {
                        string groupKey = "groupTimer_" + intervalTicks;
                        Scribe_Values.Look(ref groupTicks, groupKey, intervalTicks);
                    }
                }
            }
            else if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                // 加载时：先清空计时器，然后加载保存的数据
                remainingTicksDict.Clear();
                randomSelectionGroups.Clear();
                groupRemainingTicksDict.Clear();

                // 重新初始化随机选择组
                if (Props.hediffGiveConfigs != null)
                {
                    for (int i = 0; i < Props.hediffGiveConfigs.Count; i++)
                    {
                        var config = Props.hediffGiveConfigs[i];
                        if (config.useRandomSelection)
                        {
                            // 随机选择模式：加入对应间隔时间的组
                            if (!randomSelectionGroups.ContainsKey(config.intervalTicks))
                            {
                                randomSelectionGroups[config.intervalTicks] = [];
                            }
                            randomSelectionGroups[config.intervalTicks].Add(i);
                        }
                    }
                }

                for (int i = 0; i < configs.Count; i++)
                {
                    var config = configs[i];
                    if (!config.useRandomSelection)
                    {
                        string key = "timer_" + i;
                        int ticks = config.intervalTicks;
                        Scribe_Values.Look(ref ticks, key, config.intervalTicks);
                        remainingTicksDict[i] = ticks;
                    }
                }

                // 加载随机选择组的计时器
                foreach (var group in randomSelectionGroups)
                {
                    int intervalTicks = group.Key;
                    string groupKey = "groupTimer_" + intervalTicks;
                    int groupTicks = intervalTicks;
                    Scribe_Values.Look(ref groupTicks, groupKey, intervalTicks);
                    groupRemainingTicksDict[intervalTicks] = groupTicks;
                }
            }
        }
    }
}
