using System.Collections.Generic;
using System.Linq;
using Verse;
using RimWorld;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{
    public class HediffComp_QING_PeriodicEvent : HediffComp, ISelfManagedHediffComp
    {
        public HediffCompProperties_QING_PeriodicEvent Props => (HediffCompProperties_QING_PeriodicEvent)this.props;

        private const int TICK_LONG_INTERVAL = 200;

        private readonly Dictionary<int, int> remainingTicksDict = [];
        private readonly Dictionary<int, List<int>> randomSelectionGroups = [];
        private readonly Dictionary<int, int> groupRemainingTicksDict = [];
        private bool initialized = false;

        public override void CompPostMake()
        {
            base.CompPostMake();

            if (!initialized)
            {
                InitializeCounters();
                initialized = true;
            }
        }

        private void InitializeCounters()
        {
            remainingTicksDict.Clear();
            randomSelectionGroups.Clear();
            groupRemainingTicksDict.Clear();

            if (Props.eventConfigs != null)
            {
                Dictionary<int, List<int>> tempRandomGroups = [];
                
                for (int i = 0; i < Props.eventConfigs.Count; i++)
                {
                    var config = Props.eventConfigs[i];

                    if (config.useRandomSelection)
                    {
                        if (!tempRandomGroups.ContainsKey(config.intervalTicks))
                        {
                            tempRandomGroups[config.intervalTicks] = [];
                        }
                        tempRandomGroups[config.intervalTicks].Add(i);
                    }
                    else
                    {
                        remainingTicksDict[i] = config.intervalTicks;
                    }
                }

                foreach (var group in tempRandomGroups)
                {
                    List<int> configIndices = group.Value;
                    List<int> zeroWeightIndices = [];

                    foreach (int index in configIndices)
                    {
                        if (Props.eventConfigs[index].weight <= 0)
                        {
                            zeroWeightIndices.Add(index);
                        }
                    }

                    if (zeroWeightIndices.Count > 0)
                    {
                        float assignedWeight = 1.0f;
                        foreach (int index in zeroWeightIndices)
                        {
                            Props.eventConfigs[index].weight = assignedWeight;
                        }
                    }

                    randomSelectionGroups[group.Key] = configIndices;
                    groupRemainingTicksDict[group.Key] = group.Key;
                }
            }
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            if (base.Pawn == null || base.Pawn.Dead || !base.Pawn.Spawned)
                return;

            // 每 TICK_LONG_INTERVAL tick 执行一次计数器更新
            if (!base.Pawn.IsHashIntervalTick(TICK_LONG_INTERVAL))
                return;

            UpdateCounters();
        }

        private void UpdateCounters()
        {
            if (Props.eventConfigs == null || Props.eventConfigs.Count == 0)
                return;

            for (int i = 0; i < Props.eventConfigs.Count; i++)
            {
                var config = Props.eventConfigs[i];

                if (config.useRandomSelection)
                    continue;

                if (!remainingTicksDict.ContainsKey(i))
                    remainingTicksDict[i] = config.intervalTicks;

                remainingTicksDict[i] -= TICK_LONG_INTERVAL;

                if (remainingTicksDict[i] <= 0)
                {
                    TryTriggerEvent(config);
                    remainingTicksDict[i] = config.intervalTicks;
                }
            }

            foreach (var group in randomSelectionGroups)
            {
                int intervalTicks = group.Key;
                List<int> configIndices = group.Value;

                if (!groupRemainingTicksDict.ContainsKey(intervalTicks))
                    groupRemainingTicksDict[intervalTicks] = intervalTicks;

                groupRemainingTicksDict[intervalTicks] -= TICK_LONG_INTERVAL;

                if (groupRemainingTicksDict[intervalTicks] <= 0)
                {
                    int selectedIndex = SelectConfigByWeight(configIndices);
                    if (selectedIndex >= 0)
                    {
                        TryTriggerEvent(Props.eventConfigs[selectedIndex]);
                    }
                    groupRemainingTicksDict[intervalTicks] = intervalTicks;
                }
            }
        }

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

        private bool CheckEventConditions(PeriodicEventConfig config)
        {
            if (!CheckWeatherCondition(config)) return false;
            if (!CheckGameConditionCondition(config)) return false;
            if (!CheckLocationCondition(config)) return false;
            if (!CheckTimeOfDayCondition(config)) return false;

            return true;
        }

        /// <summary>
        /// 检测时段条件
        /// </summary>
        private bool CheckTimeOfDayCondition(PeriodicEventConfig config)
        {
            if (!config.requireDaytime && !config.requireNighttime) return true;

            int hour = GenLocalDate.HourInteger(Pawn.Map);
            bool isDaytime = hour >= 6 && hour < 18; // 6:00 ~ 18:00为白天

            if (config.requireDaytime && !isDaytime) return false;
            if (config.requireNighttime && isDaytime) return false;

            return true;
        }

        /// <summary>
        /// 尝试触发事件
        /// </summary>
        private void TryTriggerEvent(PeriodicEventConfig config)
        {
            if (Pawn == null || Pawn.Map == null) return;

            // 检查触发条件
            if (!CheckEventConditions(config)) return;

            switch (config.eventType)
            {
                case PeriodicEventType.TriggerIncident:
                    TriggerIncident(config);
                    break;

                case PeriodicEventType.SendMessage:
                    SendMessage(config);
                    break;

                case PeriodicEventType.GenerateQuest:
                default:
                    // 基础行为：发送消息
                    SendMessage(config);
                    break;
            }
        }

        /// <summary>
        /// 触发特定事件
        /// </summary>
        private void TriggerIncident(PeriodicEventConfig config)
        {
            if (config.incidentDef == null) return;

            IncidentParms parms = new IncidentParms
            {
                target = Pawn.Map,
                points = config.incidentPoints,
                forced = true
            };

            if (config.incidentDef.Worker.TryExecute(parms))
            {
                SendMessage(config);
            }
        }

        /// <summary>
        /// 发送消息
        /// </summary>
        private void SendMessage(PeriodicEventConfig config)
        {
            if (!config.showMessage || string.IsNullOrEmpty(config.messageText)) return;

            string text = config.messageText;
            if (text.Contains("{PAWN}"))
            {
                text = text.Replace("{PAWN}", Pawn.Name?.ToStringFull ?? "Unknown");
            }

            if (config.messageType != null)
            {
                Messages.Message(text, Pawn, config.messageType);
            }
            else
            {
                Messages.Message(text, Pawn, MessageTypeDefOf.NeutralEvent);
            }
        }

        #region 桥接检测器方法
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

        #endregion
    }
}
