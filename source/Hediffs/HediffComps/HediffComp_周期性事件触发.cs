using System.Collections.Generic;
using System.Linq;
using Verse;
using RimWorld;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{
    /// <summary>
    /// 周期性事件触发组件
    /// 支持多种事件类型的周期性触发，包括赋予健康状态、生成任务、发送消息等
    /// 支持配置触发条件，如天气、游戏条件、室内/室外等
    /// </summary>
    public class HediffComp_QING_PeriodicEvent : HediffComp, ISelfManagedHediffComp
    {
        /// <summary>
        /// 获取组件属性
        /// </summary>
        public HediffCompProperties_QING_PeriodicEvent Props => (HediffCompProperties_QING_PeriodicEvent)this.props;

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

            if (Props.eventConfigs != null)
            {
                // 先处理随机选择组，为未配置权重的项自动分配权重
                Dictionary<int, List<int>> tempRandomGroups = [];
                
                for (int i = 0; i < Props.eventConfigs.Count; i++)
                {
                    var config = Props.eventConfigs[i];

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
                        if (Props.eventConfigs[index].weight <= 0)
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
                            Props.eventConfigs[index].weight = assignedWeight;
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
        /// 更新计数器并触发事件逻辑
        /// </summary>
        private void UpdateCounters()
        {
            if (Props.eventConfigs == null || Props.eventConfigs.Count == 0)
                return;

            // 处理独立模式的配置
            for (int i = 0; i < Props.eventConfigs.Count; i++)
            {
                var config = Props.eventConfigs[i];

                if (config.useRandomSelection)
                    continue;

                if (!remainingTicksDict.ContainsKey(i))
                    remainingTicksDict[i] = config.intervalTicks;

                remainingTicksDict[i]--;

                if (remainingTicksDict[i] <= 0)
                {
                    TryTriggerEvent(config);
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
                        TryTriggerEvent(Props.eventConfigs[selectedIndex]);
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

            float totalWeight = 0f;
            foreach (int index in configIndices)
            {
                totalWeight += Props.eventConfigs[index].weight;
            }

            if (totalWeight <= 0)
                return configIndices[0];

            // 使用联机兼容的确定性随机数，确保联机同步
            float randomValue = MPSafeRandom.Value(Pawn, "SelectConfigByWeight") * totalWeight;
            float currentWeight = 0f;

            foreach (int index in configIndices)
            {
                currentWeight += Props.eventConfigs[index].weight;
                if (randomValue <= currentWeight)
                    return index;
            }

            return configIndices[configIndices.Count - 1];
        }

        /// <summary>
        /// 检查事件触发条件是否满足
        /// 使用 ConditionCheckers 框架进行桥接
        /// </summary>
        private bool CheckEventConditions(PeriodicEventConfig config)
        {
            // ========== 桥接：天气条件检测 ==========
            if (!CheckWeatherCondition(config)) return false;

            // ========== 桥接：游戏事件检测 ==========
            if (!CheckGameConditionCondition(config)) return false;

            // ========== 桥接：室内/室外检测 ==========
            if (!CheckLocationCondition(config)) return false;

            // ========== 桥接：白天/夜晚检测 ==========
            if (!CheckTimeOfDayCondition(config)) return false;

            return true;
        }

        #region 桥接检测器方法

        /// <summary>
        /// 桥接：天气条件检测
        /// 使用 ConditionCheckers 框架的 PawnWeatherChecker
        /// </summary>
        private bool CheckWeatherCondition(PeriodicEventConfig config)
        {
            if (config.requiredWeather == null) return true;
            if (Pawn.Map == null) return false;

            var checker = new PawnWeatherChecker
            {
                Mode = PawnWeatherChecker.WeatherCheckMode.SpecificWeather,
                RequiredWeatherDef = config.requiredWeather
            };
            var context = new ConditionCheckContext(Pawn);
            return checker.Check(context);
        }

        /// <summary>
        /// 桥接：游戏事件检测
        /// 使用 ConditionCheckers 框架的 PawnGameConditionChecker
        /// </summary>
        private bool CheckGameConditionCondition(PeriodicEventConfig config)
        {
            if (config.requiredGameConditions == null || config.requiredGameConditions.Count == 0)
                return true;
            if (Pawn.Map == null) return false;

            var checker = new PawnGameConditionChecker
            {
                RequiredGameConditionDefs = config.requiredGameConditions,
                RequireAll = true
            };
            var context = new ConditionCheckContext(Pawn);
            return checker.Check(context);
        }

        /// <summary>
        /// 桥接：室内/室外检测
        /// 使用 ConditionCheckers 框架的 PawnLocationChecker
        /// </summary>
        private bool CheckLocationCondition(PeriodicEventConfig config)
        {
            if (!config.requireOutdoor && !config.requireIndoor) return true;
            if (Pawn.Map == null) return false;

            var checker = new PawnLocationChecker();
            var context = new ConditionCheckContext(Pawn);

            if (config.requireOutdoor)
            {
                checker.Mode = PawnLocationChecker.LocationCheckMode.Outdoor;
                return checker.Check(context);
            }

            if (config.requireIndoor)
            {
                checker.Mode = PawnLocationChecker.LocationCheckMode.Indoor;
                return checker.Check(context);
            }

            return true;
        }

        /// <summary>
        /// 桥接：白天/夜晚检测
        /// 使用 ConditionCheckers 框架的 PawnTimeOfDayChecker
        /// </summary>
        private bool CheckTimeOfDayCondition(PeriodicEventConfig config)
        {
            if (!config.requireDaytime && !config.requireNighttime) return true;
            if (Pawn.Map == null) return false;

            var checker = new PawnTimeOfDayChecker();
            var context = new ConditionCheckContext(Pawn);

            if (config.requireDaytime)
            {
                checker.Mode = PawnTimeOfDayChecker.TimeOfDayMode.Daytime;
                return checker.Check(context);
            }

            if (config.requireNighttime)
            {
                checker.Mode = PawnTimeOfDayChecker.TimeOfDayMode.Nighttime;
                return checker.Check(context);
            }

            return true;
        }

        #endregion

        /// <summary>
        /// 尝试触发事件
        /// </summary>
        private void TryTriggerEvent(PeriodicEventConfig config)
        {
            try
            {
                // 检查触发条件
                if (!CheckEventConditions(config))
                    return;

                // 根据事件类型执行不同的逻辑
                switch (config.eventType)
                {
                    case PeriodicEventType.GenerateQuest:
                        GenerateQuest(config);
                        break;
                    case PeriodicEventType.TriggerIncident:
                        TriggerIncident(config);
                        break;
                    case PeriodicEventType.SendMessage:
                        SendMessage(config);
                        break;
                }
            }
            catch (System.Exception ex)
            {
                Log.Error($"周期性事件触发时出错: {ex}");
            }
        }

        /// <summary>
        /// 生成任务
        /// </summary>
        private void GenerateQuest(PeriodicEventConfig config)
        {
            if (Pawn.Map == null)
                return;

            // 生成随机任务
            if (config.generateRandomQuest)
            {
                // 如果点数为-1，使用联机兼容的确定性随机数（500-6000之间）
                float points = config.questPoints >= 0 ? config.questPoints : MPSafeRandom.Range(500f, 6000f, Pawn, "GenerateQuest");
                
                QuestScriptDef questScriptDef = NaturalRandomQuestChooser.ChooseNaturalRandomQuest(points, Pawn.Map);

                if (questScriptDef != null)
                {
                    Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(questScriptDef, points);

                    // 发送任务可用信件（如果任务不隐藏且配置为发送信件）
                    if (!quest.hidden && questScriptDef.sendAvailableLetter)
                    {
                        QuestUtility.SendLetterQuestAvailable(quest, null);
                    }
                }
            }

            // 发送配置的消息
            SendConfigMessage(config);
        }

        /// <summary>
        /// 触发特定事件（Incident）
        /// </summary>
        private void TriggerIncident(PeriodicEventConfig config)
        {
            if (Pawn.Map == null)
                return;

            if (config.incidentDef == null)
            {
                Log.Warning($"周期性事件触发：配置的事件类型为TriggerIncident但未设置incidentDef");
                return;
            }

            // 创建事件参数
            IncidentParms parms = new()
            {
                target = Pawn.Map,
                points = config.incidentPoints >= 0 ? config.incidentPoints : MPSafeRandom.Range(500f, 2000f, Pawn, "TriggerIncident"), // -1表示使用随机点数
                forced = true // 强制触发，忽略正常的事件选择逻辑
            };

            // 尝试执行事件
            bool success = config.incidentDef.Worker.TryExecute(parms);

            if (success)
            {
                // 发送配置的消息
                SendConfigMessage(config);
            }
        }

        /// <summary>
        /// 发送消息
        /// </summary>
        private void SendMessage(PeriodicEventConfig config)
        {
            SendConfigMessage(config);
        }

        /// <summary>
        /// 根据配置发送消息
        /// </summary>
        private void SendConfigMessage(PeriodicEventConfig config)
        {
            if (!config.showMessage || config.messageText.NullOrEmpty())
                return;

            // 获取消息类型
            MessageTypeDef messageType = config.messageType ?? MessageTypeDefOf.NeutralEvent;

            // 发送消息（直接使用文本，不进行翻译）
            string message = config.messageText.Replace("{PAWN}", base.Pawn.LabelShort);
            Messages.Message(message, base.Pawn, messageType);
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
                totalWeight += Props.eventConfigs[index].weight;
            }

            if (totalWeight <= 0)
                return 0f;

            float targetWeight = Props.eventConfigs[targetIndex].weight;
            return (targetWeight / totalWeight * 100f);
        }

        /// <summary>
        /// 在健康状态面板上显示额外信息
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                if (Props.eventConfigs == null || Props.eventConfigs.Count == 0)
                    return "";

                string extraInfo = "QING_PeriodicEvent_Title".Translate() + "\n";

                // 先显示独立模式的配置
                for (int i = 0; i < Props.eventConfigs.Count; i++)
                {
                    var config = Props.eventConfigs[i];
                    if (config.useRandomSelection)
                        continue;

                    if (!remainingTicksDict.ContainsKey(i))
                        remainingTicksDict[i] = config.intervalTicks;

                    float remainingTicks = remainingTicksDict[i];
                    float intervalTicks = config.intervalTicks;

                    extraInfo += "\n";
                    
                    // 如果配置了displayText，使用自定义文本
                    if (!config.displayText.NullOrEmpty())
                    {
                        extraInfo += config.displayText + FormatTime(remainingTicks) + "后触发";
                    }
                    else
                    {
                        extraInfo += "QING_PeriodicEvent_Config".Translate(
                            GetEventTypeLabel(config.eventType),
                            FormatTime(intervalTicks),
                            FormatTime(remainingTicks)
                        );
                    }

                    // 添加事件特定信息
                    AddEventSpecificInfo(ref extraInfo, config);

                    // 添加条件信息
                    AddConditionInfo(ref extraInfo, config);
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
                    
                    // 检查是否所有配置都使用相同的displayText
                    string commonDisplayText = null;
                    bool hasCommonDisplayText = true;
                    foreach (int index in configIndices)
                    {
                        var config = Props.eventConfigs[index];
                        if (config.displayText.NullOrEmpty())
                        {
                            hasCommonDisplayText = false;
                            break;
                        }
                        if (commonDisplayText == null)
                        {
                            commonDisplayText = config.displayText;
                        }
                        else if (commonDisplayText != config.displayText)
                        {
                            hasCommonDisplayText = false;
                            break;
                        }
                    }
                    
                    // 如果有共同的displayText，使用它
                    if (hasCommonDisplayText && !commonDisplayText.NullOrEmpty())
                    {
                        extraInfo += commonDisplayText + FormatTime(remainingTicks) + "后触发";
                    }
                    else
                    {
                        extraInfo += "QING_PeriodicEvent_RandomGroup".Translate(
                            FormatTime(intervalTicks),
                            FormatTime(remainingTicks)
                        );
                    }

                    foreach (int index in configIndices)
                    {
                        var config = Props.eventConfigs[index];
                        _ = config.weight;
                        float probability = CalculateProbability(configIndices, index);

                        extraInfo += "\n  " + "QING_PeriodicEvent_RandomOption".Translate(
                            GetEventTypeLabel(config.eventType),
                            probability.ToString("F1")
                        );

                        // 添加事件特定信息
                        AddEventSpecificInfo(ref extraInfo, config, 2);

                        // 添加条件信息
                        AddConditionInfo(ref extraInfo, config, 3);
                    }
                }

                return extraInfo;
            }
        }

        /// <summary>
        /// 获取事件类型的本地化标签
        /// </summary>
        private string GetEventTypeLabel(PeriodicEventType eventType)
        {
            return eventType switch
            {
                PeriodicEventType.GenerateQuest => (string)"QING_PeriodicEvent_Type_GenerateQuest".Translate(),
                PeriodicEventType.TriggerIncident => (string)"QING_PeriodicEvent_Type_TriggerIncident".Translate(),
                PeriodicEventType.SendMessage => (string)"QING_PeriodicEvent_Type_SendMessage".Translate(),
                _ => (string)"QING_PeriodicEvent_Type_Unknown".Translate(),
            };
        }

        /// <summary>
        /// 添加事件特定信息到显示文本
        /// </summary>
        private void AddEventSpecificInfo(ref string extraInfo, PeriodicEventConfig config, int indentLevel = 1)
        {
            string indent = new(' ', indentLevel * 2);

            switch (config.eventType)
            {
                case PeriodicEventType.GenerateQuest:
                    if (config.generateRandomQuest)
                    {
                        if (config.questPoints >= 0)
                        {
                            extraInfo += $"\n{indent}{"QING_PeriodicEvent_QuestPoints".Translate()}: {config.questPoints}";
                        }
                        else
                        {
                            extraInfo += $"\n{indent}{"QING_PeriodicEvent_QuestPoints".Translate()}: {"QING_PeriodicEvent_Random".Translate()}";
                        }
                    }
                    break;
                case PeriodicEventType.TriggerIncident:
                    if (config.incidentDef != null)
                    {
                        extraInfo += $"\n{indent}{"QING_PeriodicEvent_Incident".Translate()}: {config.incidentDef.label}";
                        if (config.incidentPoints >= 0)
                        {
                            extraInfo += $"\n{indent}{"QING_PeriodicEvent_IncidentPoints".Translate()}: {config.incidentPoints}";
                        }
                        else
                        {
                            extraInfo += $"\n{indent}{"QING_PeriodicEvent_IncidentPoints".Translate()}: {"QING_PeriodicEvent_Random".Translate()}";
                        }
                    }
                    break;
                case PeriodicEventType.SendMessage:
                    // 不显示消息内容
                    break;
            }
        }

        /// <summary>
        /// 添加条件信息到显示文本
        /// </summary>
        private void AddConditionInfo(ref string extraInfo, PeriodicEventConfig config, int indentLevel = 1)
        {
            string indent = new(' ', indentLevel * 2);
            bool hasConditions = false;

            if (config.requiredWeather != null)
            {
                extraInfo += $"\n{indent}{"QING_PeriodicEvent_Weather".Translate()}: {config.requiredWeather.label}";
                hasConditions = true;
            }

            if (config.requiredGameConditions != null && config.requiredGameConditions.Count > 0)
            {
                extraInfo += $"\n{indent}{"QING_PeriodicEvent_GameConditions".Translate()}: {string.Join(", ", config.requiredGameConditions.Select(c => c.label))}";
                hasConditions = true;
            }

            if (config.requireOutdoor)
            {
                extraInfo += $"\n{indent}{"QING_PeriodicEvent_RequireOutdoor".Translate()}";
                hasConditions = true;
            }

            if (config.requireIndoor)
            {
                extraInfo += $"\n{indent}{"QING_PeriodicEvent_RequireIndoor".Translate()}";
                hasConditions = true;
            }

            if (config.requireDaytime)
            {
                extraInfo += $"\n{indent}{"QING_PeriodicEvent_RequireDaytime".Translate()}";
                hasConditions = true;
            }

            if (config.requireNighttime)
            {
                extraInfo += $"\n{indent}{"QING_PeriodicEvent_RequireNighttime".Translate()}";
                hasConditions = true;
            }

            if (!hasConditions)
            {
                extraInfo += $"\n{indent}{"QING_PeriodicEvent_NoConditions".Translate()}";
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

            var configs = Props.eventConfigs ?? [];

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
                if (Props.eventConfigs != null)
                {
                    for (int i = 0; i < Props.eventConfigs.Count; i++)
                    {
                        var config = Props.eventConfigs[i];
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
