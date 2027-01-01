using System.Collections.Generic;
using System.Linq;
using Verse;
using RimWorld;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{
    /// <summary>
    /// 周期性效果组件 - 统一整合三个旧组件（周期事件触发 / 周期赋予健康状态 / 通用生产）
    ///
    /// 功能：
    ///   1. 多模式计时：独立模式（每配置单独计时）+ 随机选择模式（同间隔共享计时器，按权重随机）
    ///   2. 效果全部走通用奖励系统（TraitRewardConfig + QING_TraitRewardExecutor），组件自身不处理任何效果逻辑
    ///   3. 触发条件：环境条件（天气/游戏条件/室内外/昼夜）+ 身份条件（殖民者/玩家派系/非囚犯）
    ///   4. 可选消息通知（原文或翻译key，支持 {PAWN} 占位符）
    ///   5. 状态面板显示 + 存档
    /// </summary>
    public class HediffComp_QING_PeriodicEffect : HediffComp
    {
        /// <summary>
        /// 组件属性
        /// </summary>
        public HediffCompProperties_QING_PeriodicEffect Props => (HediffCompProperties_QING_PeriodicEffect)this.props;

        /// <summary>
        /// 长间隔计时粒度（tick）：约3.3秒检查一次，大幅降低CPU占用（剩余时间充裕时使用）
        /// </summary>
        private const int TICK_LONG_INTERVAL = 200;

        /// <summary>
        /// 秒级计时粒度（tick）：1秒，读秒阶段使用，保证秒数显示平滑
        /// </summary>
        private const int TICK_SECOND_INTERVAL = 60;

        /// <summary>
        /// 秒级精度阈值（tick）：RimWorld 1游戏小时 = 2500 tick，剩余低于此值时进入读秒模式
        /// </summary>
        private const int TICK_SECOND_PRECISION_THRESHOLD = 2500;

        /// <summary>
        /// 独立模式计时器：Key=配置索引, Value=剩余Tick数
        /// </summary>
        private readonly Dictionary<int, int> remainingTicksDict = [];

        /// <summary>
        /// 随机选择组：Key=间隔时间, Value=该组配置索引列表
        /// </summary>
        private readonly Dictionary<int, List<int>> randomSelectionGroups = [];

        /// <summary>
        /// 随机选择组共享计时器：Key=间隔时间, Value=剩余Tick数
        /// </summary>
        private readonly Dictionary<int, int> groupRemainingTicksDict = [];

        /// <summary>
        /// 提前预警是否已发出的标记：Key=配置索引, Value=true 表示本轮已预警过
        /// 用途：剩余时间在阈值附近会持续满足条件，靠该标记保证每轮只提醒一次，避免刷屏
        /// </summary>
        private readonly Dictionary<int, bool> warningFiredDict = [];

        /// <summary>
        /// 是否已初始化标志
        /// </summary>
        private bool initialized = false;

        /// <summary>
        /// 是否需要秒级精度（缓存标志）：仅在计时器变化时重算，避免每个 tick 遍历字典
        /// </summary>
        private bool secondPrecisionActive = false;

        // ===== 条件检测器实例池（遵循规范：组件级复用，避免重复创建）=====

        private PawnWeatherChecker weatherChecker;
        private PawnGameConditionChecker gameConditionChecker;
        private PawnLocationChecker locationChecker;
        private PawnColonistChecker colonistChecker;
        private PawnColonistChecker notPrisonerChecker;
        private PawnFactionChecker factionChecker;

        #region 生命周期

        /// <summary>
        /// 组件创建时初始化计数器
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
        /// 每帧更新，采用动态检查间隔：
        /// - 剩余时间充裕（&gt;= 1游戏小时）：200 tick 长间隔，降低CPU占用
        /// - 进入读秒阶段（&lt; 1游戏小时）：60 tick 秒级间隔，保证秒数显示平滑
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            // 防御性空值检查：Pawn 无效时不处理
            if (base.Pawn == null || base.Pawn.Dead || !base.Pawn.Spawned)
                return;

            // 动态检查间隔：读秒阶段用秒级粒度，其余用长间隔（兼顾性能与显示友好）
            // 优化：使用缓存的 secondPrecisionActive 标志，避免每个 tick 遍历计时器字典
            int checkInterval = secondPrecisionActive
                ? TICK_SECOND_INTERVAL
                : TICK_LONG_INTERVAL;

            if (!base.Pawn.IsHashIntervalTick(checkInterval))
                return;

            UpdateCounters(checkInterval);
        }

        /// <summary>
        /// 数据序列化
        /// </summary>
        public override void CompExposeData()
        {
            base.CompExposeData();

            var configs = Props.effectConfigs ?? [];

            if (Scribe.mode == LoadSaveMode.Saving)
            {
                // 保存独立模式计时器
                for (int i = 0; i < configs.Count; i++)
                {
                    var config = configs[i];
                    if (!config.useRandomSelection && remainingTicksDict.TryGetValue(i, out int ticks))
                    {
                        Scribe_Values.Look(ref ticks, "timer_" + i, config.intervalTicks);
                    }
                }

                // 保存随机组计时器
                foreach (var group in randomSelectionGroups)
                {
                    int intervalTicks = group.Key;
                    if (groupRemainingTicksDict.TryGetValue(intervalTicks, out int groupTicks))
                    {
                        Scribe_Values.Look(ref groupTicks, "groupTimer_" + intervalTicks, intervalTicks);
                    }
                }

                // 保存提前预警标记：保证读档后不会重复弹出同一条预警
                for (int i = 0; i < configs.Count; i++)
                {
                    // 注意：目标框架为 .NET Framework 4.7.2，Dictionary 没有 GetValueOrDefault 扩展方法，只能用 TryGetValue
                    warningFiredDict.TryGetValue(i, out bool warned);
                    Scribe_Values.Look(ref warned, "warnFired_" + i, false);
                }
            }
            else if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                // 加载时清空并重建
                remainingTicksDict.Clear();
                randomSelectionGroups.Clear();
                groupRemainingTicksDict.Clear();

                // 重建随机选择组
                if (Props.effectConfigs != null)
                {
                    for (int i = 0; i < Props.effectConfigs.Count; i++)
                    {
                        var config = Props.effectConfigs[i];
                        if (config.useRandomSelection)
                        {
                            if (!randomSelectionGroups.ContainsKey(config.intervalTicks))
                            {
                                randomSelectionGroups[config.intervalTicks] = [];
                            }
                            randomSelectionGroups[config.intervalTicks].Add(i);
                        }
                    }
                }

                // 加载独立模式计时器
                for (int i = 0; i < configs.Count; i++)
                {
                    var config = configs[i];
                    if (!config.useRandomSelection)
                    {
                        int ticks = config.intervalTicks;
                        Scribe_Values.Look(ref ticks, "timer_" + i, config.intervalTicks);
                        remainingTicksDict[i] = ticks;
                    }
                }

                // 加载随机组计时器
                foreach (var group in randomSelectionGroups)
                {
                    int intervalTicks = group.Key;
                    int groupTicks = intervalTicks;
                    Scribe_Values.Look(ref groupTicks, "groupTimer_" + intervalTicks, intervalTicks);
                    groupRemainingTicksDict[intervalTicks] = groupTicks;
                }

                // 加载提前预警标记（旧存档无该字段时默认为「未预警」，行为与原版一致）
                for (int i = 0; i < configs.Count; i++)
                {
                    bool warned = false;
                    Scribe_Values.Look(ref warned, "warnFired_" + i, false);
                    warningFiredDict[i] = warned;
                }

                UpdateSecondPrecisionFlag();
            }
        }

        #endregion

        #region 计时器

        /// <summary>
        /// 初始化所有计数器
        /// 独立模式：每配置独立计时；随机模式：同间隔分组共享计时器
        /// </summary>
        private void InitializeCounters()
        {
            remainingTicksDict.Clear();
            randomSelectionGroups.Clear();
            groupRemainingTicksDict.Clear();
            warningFiredDict.Clear();

            if (Props.effectConfigs == null)
                return;

            // 先分类：独立 / 随机组
            Dictionary<int, List<int>> tempRandomGroups = [];

            for (int i = 0; i < Props.effectConfigs.Count; i++)
            {
                var config = Props.effectConfigs[i];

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

            // 随机组内：未配置权重（<=0）的项自动分配权重，避免无法随机
            foreach (var group in tempRandomGroups)
            {
                List<int> configIndices = group.Value;
                List<int> zeroWeightIndices = [];

                foreach (int index in configIndices)
                {
                    if (Props.effectConfigs[index].weight <= 0)
                    {
                        zeroWeightIndices.Add(index);
                    }
                }

                if (zeroWeightIndices.Count > 0)
                {
                    float assignedWeight = 1.0f;
                    foreach (int index in zeroWeightIndices)
                    {
                        Props.effectConfigs[index].weight = assignedWeight;
                    }
                }

                randomSelectionGroups[group.Key] = configIndices;
                groupRemainingTicksDict[group.Key] = group.Key;
            }

            UpdateSecondPrecisionFlag();
        }

        /// <summary>重算秒级精度缓存标志（计时器变化后调用）</summary>
        private void UpdateSecondPrecisionFlag()
        {
            secondPrecisionActive = NeedsSecondPrecision();
        }

        /// <summary>
        /// 更新所有计数器并触发到期的效果
        /// </summary>
        /// <param name="decrementTicks">本次递减量（=当前检查间隔：长间隔200 或 秒级60）</param>
        private void UpdateCounters(int decrementTicks)
        {
            if (Props.effectConfigs == null || Props.effectConfigs.Count == 0)
                return;

            // 独立模式
            for (int i = 0; i < Props.effectConfigs.Count; i++)
            {
                var config = Props.effectConfigs[i];

                if (config.useRandomSelection)
                    continue;

                // 无任何可触发内容则跳过（无奖励且不显示消息）
                if (!HasTriggerableContent(config))
                    continue;

                if (!remainingTicksDict.ContainsKey(i))
                    remainingTicksDict[i] = config.intervalTicks;

                remainingTicksDict[i] -= decrementTicks;

                // 提前预警：剩余时间首次跌破阈值时提醒一次
                // （warningFiredDict 保证每轮只提醒一次，否则剩余时间在阈值附近会每 200 tick 刷一次屏）
                // 注意：目标框架为 .NET Framework 4.7.2，Dictionary 没有 GetValueOrDefault 扩展方法，只能用 TryGetValue
                if (config.warningLeadTicks > 0
                    && !(warningFiredDict.TryGetValue(i, out bool alreadyWarned) && alreadyWarned)
                    && remainingTicksDict[i] > 0
                    && remainingTicksDict[i] <= config.warningLeadTicks)
                {
                    TrySendWarning(config, remainingTicksDict[i]);
                    warningFiredDict[i] = true;
                }

                if (remainingTicksDict[i] <= 0)
                {
                    TryTriggerEffect(config);
                    remainingTicksDict[i] = config.intervalTicks;
                    warningFiredDict[i] = false;
                }
            }

            // 随机选择组
            foreach (var group in randomSelectionGroups)
            {
                int intervalTicks = group.Key;
                List<int> configIndices = group.Value;

                if (!groupRemainingTicksDict.ContainsKey(intervalTicks))
                    groupRemainingTicksDict[intervalTicks] = intervalTicks;

                groupRemainingTicksDict[intervalTicks] -= decrementTicks;

                if (groupRemainingTicksDict[intervalTicks] <= 0)
                {
                    int selectedIndex = SelectConfigByWeight(configIndices);
                    if (selectedIndex >= 0)
                    {
                        TryTriggerEffect(Props.effectConfigs[selectedIndex]);
                    }
                    groupRemainingTicksDict[intervalTicks] = intervalTicks;
                }
            }

            UpdateSecondPrecisionFlag();
        }

        /// <summary>
        /// 判断是否需要秒级精度（进入读秒阶段）
        /// 当任一独立配置或随机组的剩余时间低于 1游戏小时 时，改用 60 tick 秒级刷新，
        /// 让面板秒数显示平滑；否则保持 200 tick 长间隔以降低CPU占用。
        /// 配置项数量少，每tick遍历开销可忽略。
        /// </summary>
        private bool NeedsSecondPrecision()
        {
            foreach (var kv in remainingTicksDict)
            {
                if (kv.Value < TICK_SECOND_PRECISION_THRESHOLD)
                    return true;
            }

            foreach (var kv in groupRemainingTicksDict)
            {
                if (kv.Value < TICK_SECOND_PRECISION_THRESHOLD)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 判断配置是否有可触发的内容（有奖励或有消息显示）
        /// </summary>
        private bool HasTriggerableContent(PeriodicEffectConfig config)
        {
            if (config.rewards != null && config.rewards.Count > 0)
                return true;
            return config.showMessage;
        }

        /// <summary>
        /// 根据权重随机选择一个配置索引
        /// 使用联机兼容的确定性随机数，确保联机同步
        /// </summary>
        private int SelectConfigByWeight(List<int> configIndices)
        {
            if (configIndices == null || configIndices.Count == 0)
                return -1;

            // 过滤出有可触发内容的配置
            var validIndices = configIndices
                .Where(index => HasTriggerableContent(Props.effectConfigs[index]))
                .ToList();

            if (validIndices.Count == 0)
                return -1;

            float totalWeight = 0f;
            foreach (int index in validIndices)
            {
                totalWeight += Props.effectConfigs[index].weight;
            }

            if (totalWeight <= 0)
                return validIndices[0];

            float randomValue = MPSafeRandom.Value(Pawn, "SelectConfigByWeight") * totalWeight;
            float currentWeight = 0f;

            foreach (int index in validIndices)
            {
                currentWeight += Props.effectConfigs[index].weight;
                if (randomValue <= currentWeight)
                    return index;
            }

            return validIndices[validIndices.Count - 1];
        }

        /// <summary>
        /// 计算指定配置在随机组中的概率（百分比）
        /// </summary>
        private float CalculateProbability(List<int> configIndices, int targetIndex)
        {
            if (configIndices == null || configIndices.Count == 0)
                return 0f;

            float totalWeight = 0f;
            foreach (int index in configIndices)
            {
                totalWeight += Props.effectConfigs[index].weight;
            }

            if (totalWeight <= 0)
                return 0f;

            float targetWeight = Props.effectConfigs[targetIndex].weight;
            return targetWeight / totalWeight * 100f;
        }

        #endregion

        #region 触发

        /// <summary>
        /// 尝试触发效果：检查条件 → 执行通用奖励 → 发送消息
        /// </summary>
        private void TryTriggerEffect(PeriodicEffectConfig config)
        {
            if (Pawn == null || Pawn.Map == null)
                return;

            // 检查触发条件
            if (!CheckConditions(config))
                return;

            // 执行通用奖励列表（效果全部交给通用奖励系统，组件不处理任何效果逻辑）
            if (config.rewards != null && config.rewards.Count > 0)
            {
                // 这里只抑制成功消息。调用者仍按原周期重置倒计时和预警。
                if (!QING_TraitRewardExecutor.ExecuteRewardList(config.rewards, Pawn, Pawn, Pawn.MapHeld))
                    return;
            }

            // 可选消息通知
            SendMessage(config);
        }

        /// <summary>
        /// 发送触发消息
        /// messageText 原文优先于 messageKey 翻译key；两者皆空则不发送
        /// </summary>
        private void SendMessage(PeriodicEffectConfig config)
        {
            if (!config.showMessage)
                return;

            string text;
            if (!config.messageText.NullOrEmpty())
            {
                // 直接原文，替换 {PAWN} 占位符
                text = config.messageText.Replace("{PAWN}", Pawn.Name?.ToStringFull ?? "Unknown");
            }
            else if (!config.messageKey.NullOrEmpty())
            {
                // 翻译key
                text = config.messageKey.Translate(Pawn.Named("PAWN"));
            }
            else
            {
                return;
            }

            MessageTypeDef type = config.messageType ?? MessageTypeDefOf.NeutralEvent;
            Messages.Message(text, Pawn, type);
        }

        /// <summary>
        /// 发送提前预警消息（效果触发前 warningLeadTicks 时调用）
        /// warningText 原文优先于 warningKey 翻译key；两者皆空则不发送。
        /// 默认消息类型为 ThreatBig，即原版红信样式（画面中央提示 + 警报音效），与袭击提示保持一致。
        /// </summary>
        private void TrySendWarning(PeriodicEffectConfig config, int remainingTicks)
        {
            if (Pawn == null)
                return;

            string remaining = FormatWarningRemaining(remainingTicks);
            string text;

            if (!config.warningText.NullOrEmpty())
            {
                // 直接原文：替换 {PAWN} 与 {0} 占位符
                text = config.warningText
                    .Replace("{PAWN}", Pawn.Name?.ToStringFull ?? "Unknown")
                    .Replace("{0}", remaining);
            }
            else if (!config.warningKey.NullOrEmpty())
            {
                // 翻译key：{0} 为剩余时间
                text = config.warningKey.Translate(remaining);
            }
            else
            {
                return;
            }

            MessageTypeDef type = config.warningType ?? MessageTypeDefOf.ThreatBig;
            Messages.Message(text, Pawn, type);
        }

        /// <summary>
        /// 格式化预警剩余时间（向上取整）
        /// 必须取整：长间隔配置下剩余时间几乎不会刚好落在整点上，用 FormatTicks_GiveHediffStyle
        /// 会显示成「23.9小时」这类读数；向上的整数天/小时/秒更符合「剩余 1 天」的表述习惯。
        /// </summary>
        private static string FormatWarningRemaining(int ticks)
        {
            const int TICKS_PER_DAY = 60000;    // 1 游戏天
            const int TICKS_PER_HOUR = 2500;    // 1 游戏小时
            const int TICKS_PER_SECOND = 60;    // 1 秒

            if (ticks >= TICKS_PER_DAY)
            {
                int days = (ticks + TICKS_PER_DAY - 1) / TICKS_PER_DAY;
                return "QING_TimeUnit_Days".Translate(days.ToString());
            }

            if (ticks >= TICKS_PER_HOUR)
            {
                int hours = (ticks + TICKS_PER_HOUR - 1) / TICKS_PER_HOUR;
                return "QING_TimeUnit_Hours".Translate(hours.ToString());
            }

            if (ticks >= TICKS_PER_SECOND)
            {
                int seconds = (ticks + TICKS_PER_SECOND - 1) / TICKS_PER_SECOND;
                return "QING_TimeUnit_Seconds".Translate(seconds.ToString());
            }

            return "QING_TimeUnit_Ticks".Translate(ticks.ToString());
        }

        #endregion

        #region 条件检查

        /// <summary>
        /// 检查所有触发条件：环境条件（天气/游戏条件/室内外/昼夜）+ 身份条件
        /// </summary>
        private bool CheckConditions(PeriodicEffectConfig config)
        {
            if (!CheckWeatherCondition(config)) return false;
            if (!CheckGameConditionCondition(config)) return false;
            if (!CheckLocationCondition(config)) return false;
            if (!CheckTerrainCondition(config)) return false;
            if (!CheckTimeOfDayCondition(config)) return false;
            if (!CheckPawnCondition(config)) return false;

            return true;
        }

        /// <summary>
        /// 天气条件检测
        /// </summary>
        private bool CheckWeatherCondition(PeriodicEffectConfig config)
        {
            if (config.requiredWeather == null)
                return true;
            if (Pawn.Map == null)
                return false;

            // 复用池化的天气检测器，避免重复创建对象
            weatherChecker ??= new PawnWeatherChecker
            {
                Mode = PawnWeatherChecker.WeatherCheckMode.SpecificWeather
            };
            weatherChecker.RequiredWeatherDef = config.requiredWeather;

            var context = new ConditionCheckContext(Pawn);
            return weatherChecker.Check(context);
        }

        /// <summary>
        /// 游戏条件检测
        /// </summary>
        private bool CheckGameConditionCondition(PeriodicEffectConfig config)
        {
            if (config.requiredGameConditions == null || config.requiredGameConditions.Count == 0)
                return true;
            if (Pawn.Map == null)
                return false;

            gameConditionChecker ??= new PawnGameConditionChecker
            {
                RequireAll = true
            };
            gameConditionChecker.RequiredGameConditionDefs = config.requiredGameConditions;

            var context = new ConditionCheckContext(Pawn);
            return gameConditionChecker.Check(context);
        }

        /// <summary>
        /// 室内外位置检测
        /// </summary>
        private bool CheckLocationCondition(PeriodicEffectConfig config)
        {
            if (!config.requireOutdoor && !config.requireIndoor)
                return true;
            if (Pawn.Map == null)
                return false;

            locationChecker ??= new PawnLocationChecker();
            var context = new ConditionCheckContext(Pawn);

            if (config.requireOutdoor)
            {
                locationChecker.Mode = PawnLocationChecker.LocationCheckMode.Outdoor;
                return locationChecker.Check(context);
            }

            if (config.requireIndoor)
            {
                locationChecker.Mode = PawnLocationChecker.LocationCheckMode.Indoor;
                return locationChecker.Check(context);
            }

            return true;
        }

        /// <summary>
        /// 地形条件检测（水域 / 干燥地形）
        ///
        /// 统一使用 QING_TerrainUtility 判定水域，与「水面行走」等机制共用同一套规则。
        /// 仅在配置了 requireWaterTerrain 或 requireDryTerrain 时生效，
        /// 未配置时零开销直接返回 true。
        /// </summary>
        private bool CheckTerrainCondition(PeriodicEffectConfig config)
        {
            if (!config.requireWaterTerrain && !config.requireDryTerrain)
                return true;

            // 未生成（如在空投舱/远行队中）时无法取地形，视为不满足
            if (Pawn.Map == null || !Pawn.Spawned || !Pawn.Position.InBounds(Pawn.Map))
                return false;

            TerrainDef terrain = Pawn.Position.GetTerrain(Pawn.Map);
            bool isWater = QING_TerrainUtility.IsWater(terrain);

            // 干燥地形要求：非水即通过
            if (config.requireDryTerrain && isWater)
                return false;

            // 水域要求：需同时满足水深过滤条件
            if (config.requireWaterTerrain
                && !QING_TerrainUtility.MatchesWaterFilter(terrain, config.waterDepthFilter))
                return false;

            return true;
        }

        /// <summary>
        /// 昼夜时段检测（6:00 ~ 18:00 为白天）
        /// </summary>
        private bool CheckTimeOfDayCondition(PeriodicEffectConfig config)
        {
            if (!config.requireDaytime && !config.requireNighttime)
                return true;

            int hour = GenLocalDate.HourInteger(Pawn.Map);
            bool isDaytime = hour >= 6 && hour < 18;

            if (config.requireDaytime && !isDaytime)
                return false;
            if (config.requireNighttime && isDaytime)
                return false;

            return true;
        }

        /// <summary>
        /// Pawn身份条件检测（整合自通用生产组件）
        /// </summary>
        private bool CheckPawnCondition(PeriodicEffectConfig config)
        {
            switch (config.pawnCondition)
            {
                case PawnConditionRequirement.Always:
                    return true;

                case PawnConditionRequirement.ColonistOnly:
                    colonistChecker ??= new PawnColonistChecker
                    {
                        Mode = PawnColonistChecker.ColonistCheckMode.IsColonist
                    };
                    return colonistChecker.Check(new ConditionCheckContext(Pawn));

                case PawnConditionRequirement.PlayerFactionOnly:
                    factionChecker ??= new PawnFactionChecker
                    {
                        Mode = PawnFactionChecker.FactionCheckMode.PlayerFaction
                    };
                    return factionChecker.Check(new ConditionCheckContext(Pawn));

                case PawnConditionRequirement.NotPrisoner:
                    notPrisonerChecker ??= new PawnColonistChecker
                    {
                        Mode = PawnColonistChecker.ColonistCheckMode.IsNotPrisoner
                    };
                    return notPrisonerChecker.Check(new ConditionCheckContext(Pawn));

                default:
                    return true;
            }
        }

        #endregion

        #region 面板显示

        /// <summary>
        /// 在健康状态面板上显示额外信息（统一显示格式）
        /// 结构：
        ///   周期性效果
        ///   ★ {效果摘要}
        ///     周期: {间隔} ｜ 剩余: {剩余}
        ///     条件: {条件}（可选）
        ///   ◆ 随机效果组 — 周期: {间隔} ｜ 剩余: {剩余}
        ///     · {效果摘要} — 概率 {p}%
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                if (Props.effectConfigs == null || Props.effectConfigs.Count == 0)
                    return "";

                string extraInfo = "QING_PeriodicEffect_Title".Translate() + "\n";

                // 独立模式配置
                for (int i = 0; i < Props.effectConfigs.Count; i++)
                {
                    var config = Props.effectConfigs[i];
                    if (config.useRandomSelection)
                        continue;

                    if (!HasTriggerableContent(config))
                        continue;

                    if (!remainingTicksDict.ContainsKey(i))
                        remainingTicksDict[i] = config.intervalTicks;

                    string summary = GetConfigSummary(config);
                    if (summary.NullOrEmpty())
                        summary = "QING_PeriodicEffect_Unknown".Translate();

                    extraInfo += "\n" + "QING_PeriodicEffect_Config".Translate(
                        summary,
                        FormatTime(config.intervalTicks),
                        FormatTime(remainingTicksDict[i]));

                    // 触发条件展示
                    string conditions = GetConditionDescription(config);
                    if (!conditions.NullOrEmpty())
                    {
                        extraInfo += "\n" + "QING_PeriodicEffect_ConditionLine".Translate(conditions);
                    }
                }

                // 随机选择组
                foreach (var group in randomSelectionGroups)
                {
                    int intervalTicks = group.Key;
                    List<int> configIndices = group.Value;

                    if (configIndices.Count == 0)
                        continue;

                    if (!groupRemainingTicksDict.ContainsKey(intervalTicks))
                        groupRemainingTicksDict[intervalTicks] = intervalTicks;

                    extraInfo += "\n" + "QING_PeriodicEffect_RandomGroup".Translate(
                        FormatTime(intervalTicks),
                        FormatTime(groupRemainingTicksDict[intervalTicks]));

                    foreach (int index in configIndices)
                    {
                        var config = Props.effectConfigs[index];
                        if (!HasTriggerableContent(config))
                            continue;

                        string summary = GetConfigSummary(config);
                        if (summary.NullOrEmpty())
                            continue;

                        float probability = CalculateProbability(configIndices, index);
                        extraInfo += "\n" + "QING_PeriodicEffect_RandomOption".Translate(
                            summary,
                            probability.ToString("F1"));
                    }
                }

                return extraInfo;
            }
        }

        /// <summary>
        /// 生成触发条件描述（如"需室外 · 需白天 · 仅殖民者"）
        /// 未配置任何条件时返回空字符串
        /// </summary>
        private string GetConditionDescription(PeriodicEffectConfig config)
        {
            var conditions = new List<string>();

            if (config.requiredWeather != null)
                conditions.Add("QING_PeriodicEffect_Condition_Weather".Translate(config.requiredWeather.LabelCap));

            if (config.requiredGameConditions != null)
            {
                foreach (var gameCondition in config.requiredGameConditions)
                {
                    if (gameCondition != null)
                        conditions.Add("QING_PeriodicEffect_Condition_GameCondition".Translate(gameCondition.LabelCap));
                }
            }

            if (config.requireOutdoor)
                conditions.Add("QING_PeriodicEffect_Condition_Outdoor".Translate());

            if (config.requireIndoor)
                conditions.Add("QING_PeriodicEffect_Condition_Indoor".Translate());

            if (config.requireDaytime)
                conditions.Add("QING_PeriodicEffect_Condition_Daytime".Translate());

            if (config.requireNighttime)
                conditions.Add("QING_PeriodicEffect_Condition_Nighttime".Translate());

            // 地形条件：水域按深度细分为「需水域 / 需浅水 / 需深水」
            if (config.requireWaterTerrain)
            {
                string waterKey = config.waterDepthFilter switch
                {
                    WaterDepthFilter.ShallowOnly => "QING_PeriodicEffect_Condition_ShallowWater",
                    WaterDepthFilter.DeepOnly => "QING_PeriodicEffect_Condition_DeepWater",
                    _ => "QING_PeriodicEffect_Condition_Water"
                };
                conditions.Add(waterKey.Translate());
            }

            if (config.requireDryTerrain)
                conditions.Add("QING_PeriodicEffect_Condition_Dry".Translate());

            switch (config.pawnCondition)
            {
                case PawnConditionRequirement.ColonistOnly:
                    conditions.Add("QING_PeriodicEffect_Condition_Colonist".Translate());
                    break;
                case PawnConditionRequirement.PlayerFactionOnly:
                    conditions.Add("QING_PeriodicEffect_Condition_PlayerFaction".Translate());
                    break;
                case PawnConditionRequirement.NotPrisoner:
                    conditions.Add("QING_PeriodicEffect_Condition_NotPrisoner".Translate());
                    break;
            }

            return conditions.Count > 0 ? string.Join(" · ", conditions) : "";
        }

        /// <summary>
        /// 生成配置摘要（displayText 或奖励摘要，displayText 优先）
        /// </summary>
        private string GetConfigSummary(PeriodicEffectConfig config)
        {
            if (!config.displayText.NullOrEmpty())
                return config.displayText;

            if (config.rewards == null || config.rewards.Count == 0)
                return "";

            var labels = new List<string>();
            foreach (var reward in config.rewards)
            {
                if (reward == null || !reward.IsValid)
                    continue;

                string label = GetRewardLabel(reward);
                if (!label.NullOrEmpty())
                {
                    labels.Add(label);
                }
            }

            return labels.Count > 0 ? string.Join(" + ", labels) : "";
        }

        /// <summary>
        /// 生成奖励统一标签（收敛至 QING_TraitRewardExecutor.GetRewardLabel，词条见 QING_RewardLabels.xml）
        /// </summary>
        private static string GetRewardLabel(TraitRewardConfig reward)
        {
            return QING_TraitRewardExecutor.GetRewardLabel(reward);
        }

        /// <summary>
        /// 格式化时间显示
        /// </summary>
        private string FormatTime(float ticks)
        {
            return TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(ticks);
        }

        #endregion

        // 只读面板接口，复用现有状态。
        // 面板不补建计时器，也不推进随机组。读档尚未恢复时不显示倒计时。
        internal int? PanelRemaining(int index)
        {
            if (Props.effectConfigs == null || index < 0 || index >= Props.effectConfigs.Count ||
                Props.effectConfigs[index] is not { } config) return null;
            var timers = config.useRandomSelection ? groupRemainingTicksDict : remainingTicksDict;
            return timers.TryGetValue(config.useRandomSelection ? config.intervalTicks : index, out int left) ? left : null;
        }
    }
}
