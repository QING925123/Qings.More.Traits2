using RimWorld;
using Verse;
using RimWorld.Planet;
using UnityEngine;
using System;
using System.Collections.Generic;
using System.Linq;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{
    /// <summary>
    /// 生产配置类 - 表示单个生产配置
    /// </summary>
    public class ProductionConfig
    {
        // 生产类型（默认：物品）
        public ProductionType productionType = ProductionType.Item;

        // 产物Def（生产物品时必填）
        public ThingDef productDef;

        // 产物数量（默认5）
        public int productCount = 5;

        // 荣誉点数（生产荣誉时必填）
        public int honorPoints = 3;

        // 生产间隔天数（默认1天）
        public float productionIntervalDays = 1f;

        // 生产条件（默认：玩家派系）
        public ProductionCondition productionCondition = ProductionCondition.PlayerFactionOnly;

        // 是否显示生产消息（默认true）
        public bool showProductionMessage = true;

        // 是否在工具提示中显示（默认true）
        public bool showInTooltip = true;

        // 随机权重（默认1）
        public int weight = 1;
    }

    /// <summary>
    /// 通用生产组件 - 支持XML配置产物、数量、时间、显示和消息
    /// </summary>
    public class HediffComp_Production : HediffComp
    {
        // 翻译键
        private static readonly string ProductionMessageKey = "QING.Production.ProductionMessage";
        private static readonly string HonorRewardMessageKey = "QING.Production.HonorRewardMessage";
        private static readonly string TooltipKey = "QING.Production.Tooltip";
        private static readonly string TooltipHonorKey = "QING.Production.TooltipHonor";
        private static readonly string TooltipRandomModeKey = "QING.Production.TooltipRandomMode";
        private static readonly string TooltipRemainingTimeKey = "QING.Production.TooltipRemainingTime";
        private static readonly string TooltipPossibleProductsKey = "QING.Production.TooltipPossibleProducts";
        private static readonly string TooltipWeightKey = "QING.Production.TooltipWeight";
        private static readonly string HonorPointsLabelKey = "QING.Production.HonorPointsLabel";
        private static readonly string ErrorLogKey = "QING.Production.ErrorLog";

        public HediffCompProperties_Production Props => (HediffCompProperties_Production)props;

        // 剩余生产时间（ticks）- 每个配置独立计时器
        private readonly Dictionary<ProductionConfig, int> configTimers = [];

        // 全局计时器（用于随机生产模式）
        private int globalTicksUntilProduction;

        // 初始化生产时间
        public override void CompPostMake()
        {
            base.CompPostMake();
            InitializeTimers();
        }

        /// <summary>
        /// 初始化所有配置的计时器
        /// </summary>
        private void InitializeTimers()
        {
            configTimers.Clear();
            var configs = Props.configs ?? Props.GetLegacyConfigList();

            if (Props.productionMode == ProductionMode.Fixed)
            {
                // 固定模式：为每个配置单独计时
                foreach (var config in configs)
                {
                    configTimers[config] = Mathf.Max(1, Mathf.RoundToInt(config.productionIntervalDays * 60000f));
                }
            }
            else
            {
                // 随机模式：使用全局计时器
                // 取所有配置中最小的生产间隔作为默认值
                float minInterval = configs.Min(c => c.productionIntervalDays);
                globalTicksUntilProduction = Mathf.Max(1, Mathf.RoundToInt(minInterval * 60000f));
            }
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            // 每 250 刻（约 4 秒）检查一次，大幅降低 CPU 占用
            if (parent.pawn.IsHashIntervalTick(250) && !parent.pawn.Dead && parent.pawn.Map != null)
            {
                var configs = Props.configs ?? Props.GetLegacyConfigList();

                if (Props.productionMode == ProductionMode.Fixed)
                {
                    // 固定模式：为每个配置单独处理
                    foreach (var config in configs)
                    {
                        // 检查是否需要特定条件（如必须是殖民者、特定派系等）
                        if (!CheckProductionCondition(config))
                            continue;

                        // 更新计时器
                        if (configTimers.TryGetValue(config, out int currentTicks))
                        {
                            currentTicks -= 250;
                            configTimers[config] = currentTicks;

                            if (currentTicks <= 0)
                            {
                                // 根据生产类型执行不同的生产逻辑
                                if (config.productionType == ProductionType.Honor)
                                {
                                    GrantHonor(config);
                                }
                                else
                                {
                                    ProduceItem(config);
                                }

                                // 重置计时器
                                configTimers[config] = Mathf.Max(1, Mathf.RoundToInt(config.productionIntervalDays * 60000f));
                            }
                        }
                    }
                }
                else
                {
                    // 随机模式：使用全局计时器
                    // 检查是否有满足条件的配置
                    var validConfigs = configs.Where(config => CheckProductionCondition(config)).ToList();
                    if (validConfigs.Count == 0)
                        return;

                    globalTicksUntilProduction -= 250;

                    if (globalTicksUntilProduction <= 0)
                    {
                        // 根据权重随机选择一个配置
                        var selectedConfig = SelectRandomConfig(validConfigs);
                        if (selectedConfig != null)
                        {
                            // 根据生产类型执行不同的生产逻辑
                            if (selectedConfig.productionType == ProductionType.Honor)
                            {
                                GrantHonor(selectedConfig);
                            }
                            else
                            {
                                ProduceItem(selectedConfig);
                            }
                        }

                        // 重置计时器
                        float minInterval = configs.Min(c => c.productionIntervalDays);
                        globalTicksUntilProduction = Mathf.Max(1, Mathf.RoundToInt(minInterval * 60000f));
                    }
                }
            }
        }

        /// <summary>
        /// 根据权重随机选择一个配置
        /// </summary>
        private ProductionConfig SelectRandomConfig(List<ProductionConfig> configs)
        {
            if (configs.Count == 0)
                return null;
            if (configs.Count == 1)
                return configs[0];

            // 计算总权重
            int totalWeight = configs.Sum(c => c.weight);
            if (totalWeight <= 0)
                return configs.RandomElement();

            // 使用联机兼容的确定性随机数，确保联机同步
            int randomWeight = MPSafeRandom.RangeInclusive(1, totalWeight, Pawn, "ProductionSelect");
            int currentWeight = 0;

            foreach (var config in configs)
            {
                currentWeight += config.weight;
                if (randomWeight <= currentWeight)
                {
                    return config;
                }
            }

            return configs.RandomElement();
        }

        /// <summary>
        /// 检查生产条件
        /// 使用 ConditionCheckers 框架进行桥接
        /// </summary>
        private bool CheckProductionCondition(ProductionConfig config)
        {
            var context = new ConditionCheckContext(parent.pawn);

            switch (config.productionCondition)
            {
                case ProductionCondition.Always:
                    return true;

                case ProductionCondition.ColonistOnly:
                    var colonistChecker = new PawnColonistChecker
                    {
                        Mode = PawnColonistChecker.ColonistCheckMode.IsColonist
                    };
                    return colonistChecker.Check(context);

                case ProductionCondition.PlayerFactionOnly:
                    var factionChecker = new PawnFactionChecker
                    {
                        Mode = PawnFactionChecker.FactionCheckMode.PlayerFaction
                    };
                    return factionChecker.Check(context);

                case ProductionCondition.NotPrisoner:
                    var prisonerChecker = new PawnColonistChecker
                    {
                        Mode = PawnColonistChecker.ColonistCheckMode.IsNotPrisoner
                    };
                    return prisonerChecker.Check(context);

                default:
                    return true;
            }
        }

        /// <summary>
        /// 生产物品
        /// </summary>
        private void ProduceItem(ProductionConfig config)
        {
            try
            {
                // 创建物品
                Thing item = ThingMaker.MakeThing(config.productDef);
                item.stackCount = config.productCount;

                // 放置物品
                GenPlace.TryPlaceThing(
                    item,
                    parent.pawn.Position,
                    parent.pawn.Map,
                    ThingPlaceMode.Near
                );

                // 发送消息
                if (config.showProductionMessage && PawnUtility.ShouldSendNotificationAbout(parent.pawn))
                {
                    Messages.Message(
                        ProductionMessageKey.Translate(
                            parent.pawn.LabelShort,
                            config.productDef.label,
                            config.productCount
                        ),
                        new LookTargets(parent.pawn),
                        MessageTypeDefOf.NeutralEvent
                    );
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error(ErrorLogKey.Translate(ex.ToString()));
            }
        }

        /// <summary>
        /// 授予荣誉
        /// </summary>
        private void GrantHonor(ProductionConfig config)
        {
            try
            {
                Faction empire = Find.FactionManager.OfEmpire;
                if (empire != null && parent.pawn.royalty != null)
                {
                    parent.pawn.royalty.GainFavor(empire, config.honorPoints);

                    // 发送消息
                    if (config.showProductionMessage && PawnUtility.ShouldSendNotificationAbout(parent.pawn))
                    {
                        Messages.Message(
                            HonorRewardMessageKey.Translate(
                                parent.pawn.LabelShort,
                                config.honorPoints
                            ),
                            parent.pawn,
                            MessageTypeDefOf.PositiveEvent
                        );
                    }
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error(ErrorLogKey.Translate(ex.ToString()));
            }
        }

        public override void CompExposeData()
        {
            base.CompExposeData();

            if (Props.productionMode == ProductionMode.Fixed)
            {
                // 固定模式：保存和加载每个配置的计时器数据
                var configs = Props.configs ?? Props.GetLegacyConfigList();

                if (Scribe.mode == LoadSaveMode.Saving)
                {
                    // 保存时：遍历所有配置，保存其计时器
                    for (int i = 0; i < configs.Count; i++)
                    {
                        var config = configs[i];
                        if (configTimers.TryGetValue(config, out int ticks))
                        {
                            // 使用索引作为键，确保稳定性
                            string key = "configTimer_" + i;
                            Scribe_Values.Look(ref ticks, key, Mathf.Max(1, Mathf.RoundToInt(config.productionIntervalDays * 60000f)));
                        }
                    }
                }
                else if (Scribe.mode == LoadSaveMode.LoadingVars)
                {
                    // 加载时：先清空计时器，然后加载保存的数据
                    configTimers.Clear();

                    for (int i = 0; i < configs.Count; i++)
                    {
                        var config = configs[i];
                        string key = "configTimer_" + i;
                        int ticks = Mathf.Max(1, Mathf.RoundToInt(config.productionIntervalDays * 60000f));
                        Scribe_Values.Look(ref ticks, key, ticks);
                        configTimers[config] = ticks;
                    }
                }
            }
            else
            {
                // 随机模式：保存和加载全局计时器
                var configs = Props.configs ?? Props.GetLegacyConfigList();
                float minInterval = configs.Min(c => c.productionIntervalDays);
                Scribe_Values.Look(ref globalTicksUntilProduction, "globalTicksUntilProduction", Mathf.Max(1, Mathf.RoundToInt(minInterval * 60000f)));
            }
        }

        /// <summary>
        /// 工具提示字符串
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                var configs = Props.configs ?? Props.GetLegacyConfigList();
                var tooltips = new List<string>();

                if (Props.productionMode == ProductionMode.Fixed)
                {
                    // 固定模式：显示每个配置的提示
                    foreach (var config in configs)
                    {
                        if (!config.showInTooltip)
                            continue;

                        float remainingDays = 0f;
                        if (configTimers.TryGetValue(config, out int ticks))
                        {
                            remainingDays = (float)ticks / 60000f;
                        }

                        // 根据生产类型返回不同的提示
                        if (config.productionType == ProductionType.Honor)
                        {
                            tooltips.Add(TooltipHonorKey.Translate(
                                config.honorPoints,
                                config.productionIntervalDays,
                                remainingDays.ToString("0.0")
                            ));
                        }
                        else
                        {
                            tooltips.Add(TooltipKey.Translate(
                                config.productDef.label,
                                config.productCount,
                                config.productionIntervalDays,
                                remainingDays.ToString("0.0")
                            ));
                        }
                    }
                }
                else
                {
                    // 随机模式：显示随机生产的提示
                    float remainingDays = (float)globalTicksUntilProduction / 60000f;
                    tooltips.Add(TooltipRandomModeKey.Translate());
                    tooltips.Add(TooltipRemainingTimeKey.Translate(remainingDays.ToString("0.0")));

                    // 显示所有可能的产物
                    var validConfigs = configs.Where(c => c.showInTooltip).ToList();
                    if (validConfigs.Count > 0)
                    {
                        tooltips.Add(TooltipPossibleProductsKey.Translate());
                        foreach (var config in validConfigs)
                        {
                            if (config.productionType == ProductionType.Honor)
                            {
                                tooltips.Add($"- {config.honorPoints} {HonorPointsLabelKey.Translate()} ({TooltipWeightKey.Translate(config.weight)})");
                            }
                            else if (config.productDef != null)
                            {
                                tooltips.Add($"- {config.productDef.label} x{config.productCount} ({TooltipWeightKey.Translate(config.weight)})");
                            }
                        }
                    }
                }

                return tooltips.Any() ? string.Join("\n", tooltips) : null;
            }
        }
    }
}