using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 资源消耗配置项 - 定义单个资源的消耗规则
    /// 支持的资源类型：Food, Rest, Comfort, Mood, Joy, Beauty, Outdoors, Indoors, MechEnergy
    /// </summary>
    public class ResourceCostConfig
    {
        /// <summary>
        /// 资源类型标识符
        /// 可选值：Food（饱食度）, Rest（休息值）, Comfort（舒适度）, Mood（心情）, 
        ///         Joy（娱乐）, Beauty（环境美感）, Outdoors（户外需求）, Indoors（室内需求）, MechEnergy（机械能量）
        /// </summary>
        public string resourceType = "Food";

        /// <summary>
        /// 消耗百分比（0-1，例如0.5表示50%）
        /// </summary>
        public float costPercent = 0f;

        /// <summary>
        /// 是否启用此消耗项
        /// </summary>
        public bool enabled = true;
    }

    /// <summary>
    /// 技能资源消耗组件属性 - 可复用的通用资源消耗配置
    /// 采用列表式配置，支持9种资源类型的任意组合消耗
    /// 用于技能释放时的代价系统，可独立使用或与其他效果组件组合使用
    /// </summary>
    public class CompProperties_AbilityResourceCost : CompProperties_AbilityEffect
    {
        /// <summary>
        /// 资源消耗配置列表 - 每个元素定义一种资源的消耗规则
        /// 示例XML配置：
        /// <resourceCosts>
        ///   <li><resourceType>Rest</resourceType><costPercent>0.5</costPercent></li>
        ///   <li><resourceType>Food</resourceType><costPercent>0.5</costPercent></li>
        ///   <li><resourceType>Mood</resourceType><costPercent>0.3</costPercent></li>
        /// </resourceCosts>
        /// </summary>
        public List<ResourceCostConfig> resourceCosts = [];

        /// <summary>
        /// 是否显示消耗消息
        /// </summary>
        public bool showMessages = true;

        public CompProperties_AbilityResourceCost()
        {
            this.compClass = typeof(CompAbilityEffect_ResourceCost);
        }
    }

    /// <summary>
    /// 技能资源消耗效果实现 - 通用的技能资源消耗组件
    /// 在技能释放时检查并扣除施法者的指定资源（支持9种资源类型）
    /// 可独立使用或与其他效果组件组合使用
    /// 
    /// 使用示例：
    /// 1. 纯资源消耗技能：仅包含此组件
    /// 2. 组合技能：与治疗效果、伤害效果等组件配合使用
    /// 3. 高代价技能：配置多种资源的高额消耗
    /// </summary>
    public class CompAbilityEffect_ResourceCost : CompAbilityEffect
    {
        /// <summary>
        /// 获取组件属性
        /// </summary>
        private new CompProperties_AbilityResourceCost Props => (CompProperties_AbilityResourceCost)this.props;

        /// <summary>
        /// 验证施法者是否有足够的资源释放技能
        /// 在Valid方法中检查，确保资源不足时无法释放
        /// 遍历所有启用的资源消耗项，逐一验证资源是否充足
        /// </summary>
        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (!base.Valid(target, throwMessages))
                return false;

            Pawn caster = this.parent.pawn;

            // 检查施法者是否存活
            if (caster == null || caster.Dead)
            {
                if (throwMessages)
                    Messages.Message("QING_ResourceCost_CasterDead".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            // 检查是否有足够的资源（遍历所有启用的消耗项）
            if (!CanPay(caster, null))
            {
                if (throwMessages)
                    Messages.Message("QING_ResourceCost_NotEnoughResources".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            return true;
        }

        /// <summary>
        /// 检查施法者是否有足够的所有资源配置
        /// 预览时只检查，执行时记录本次应扣的需求和金额。
        /// </summary>
        private bool CanPay(Pawn caster, Dictionary<Need, float> costs)
        {
            if (caster == null || caster.Dead || caster.needs == null || Props.resourceCosts == null)
                return false;

            foreach (var config in Props.resourceCosts)
            {
                if (config == null || !config.enabled || config.costPercent <= 0f)
                    continue;

                // 缺少需求和未知类型均不能免单。鼠标预览时不分配结算表。
                Need need = GetNeedByType(caster, config.resourceType);
                if (need == null || need.MaxLevel <= 0f)
                    return false;

                float amount = CalculateCost(need, config);
                if (costs != null)
                {
                    amount += costs.GetValueOrDefault(need);
                    costs[need] = amount;
                }
                if (need.CurLevel < amount)
                    return false;
            }
            return true;
        }

        // 效果执行前一次性核准所有需求与金额，结果只在本次同步调用中使用。
        internal bool TryPrepare(out Dictionary<Need, float> costs)
        {
            costs = [];
            return CanPay(parent.pawn, costs);
        }

        public override void PostApplied(List<LocalTargetInfo> targets, Map map)
        {
            base.PostApplied(targets, map);
            // 两项技能由效果组件根据实际成功数结算，原始目标数不能代表成功数。
            if (parent.def.defName is "QING_Ability_SelfSacrifice" or "QING_Ability_DecayingBirthe")
                return;
            if (targets.Count > 0 && TryPrepare(out var costs))
                ChargeOnce(costs);
        }

        internal void ChargeOnce(Dictionary<Need, float> costs)
        {
            foreach (var (need, amount) in costs)
                need.CurLevel = Mathf.Max(0f, need.CurLevel - amount);

            Pawn caster = parent.pawn;
            if (Props.showMessages && caster.IsColonistPlayerControlled)
            {
                Messages.Message(
                    "QING_ResourceCost_Applied".Translate(caster.LabelShort),
                    caster,
                    MessageTypeDefOf.NeutralEvent
                );
            }
        }

        /// <summary>
        /// 计算单项资源的实际消耗量（准入检查与扣费必须共用此方法）。
        ///
        /// 语义：costPercent 是「该 Need 最大值的百分比」，不是绝对点数。
        /// 食物容量可受特性影响，不能假定上限恒为 1。
        /// </summary>
        private static float CalculateCost(Need need, ResourceCostConfig costConfig)
        {
            if (need == null || costConfig == null)
            {
                return 0f;
            }

            return need.MaxLevel * costConfig.costPercent;
        }

        /// <summary>
        /// 根据资源类型字符串获取对应的Need对象
        /// 支持9种环世界原生资源类型的自动识别和获取
        /// </summary>
        /// <param name="caster">施法者角色</param>
        /// <param name="resourceType">资源类型标识符</param>
        /// <returns>对应的Need对象，如果角色没有该需求则返回null</returns>
        private Need GetNeedByType(Pawn caster, string resourceType)
        {
            if (caster?.needs == null)
                return null;

            return resourceType switch
            {
                "Food" => caster.needs.food,
                "Rest" => caster.needs.rest,
                "Comfort" => caster.needs.TryGetNeed<Need_Comfort>(),
                "Mood" => caster.needs.mood,
                "Joy" => caster.needs.TryGetNeed<Need_Joy>(),
                "Beauty" => caster.needs.TryGetNeed<Need_Beauty>(),
                "Outdoors" => caster.needs.TryGetNeed<Need_Outdoors>(),
                "Indoors" => caster.needs.TryGetNeed<Need_Indoors>(),
                "MechEnergy" => caster.needs.TryGetNeed<Need_MechEnergy>(),
                _ => null // 未知的资源类型返回null
            };
        }

        /// <summary>
        /// 获取鼠标悬停时显示的资源消耗信息
        /// 用于技能tooltip展示消耗详情，自动格式化所有启用的消耗项
        /// </summary>
        public override string ExtraLabelMouseAttachment(LocalTargetInfo target)
        {
            // 过滤出所有启用的消耗项
            var enabledCosts = Props.resourceCosts?.Where(c => c.enabled && c.costPercent > 0f) ?? [];

            if (enabledCosts.Count() == 0)
                return "";

            // 构建消耗项显示列表
            List<string> costList = [];

            foreach (var costConfig in enabledCosts)
            {
                // 获取资源类型的本地化名称
                string typeName = GetResourceTypeName(costConfig.resourceType);

                // 格式化：百分比 + 资源名称（例如："50%休息值"）
                costList.Add(string.Format("{0}%{1}", (costConfig.costPercent * 100).ToString("F0"), typeName));
            }

            // 格式化输出消耗信息
            return "QING_ResourceCost_Tooltip".Translate(string.Join(", ", costList));
        }

        /// <summary>
        /// 获取资源类型的本地化显示名称
        /// 将内部标识符转换为用户友好的翻译文本
        /// </summary>
        /// <param name="resourceType">资源类型标识符</param>
        /// <returns>本地化的资源名称</returns>
        private string GetResourceTypeName(string resourceType)
        {
            // 使用翻译key获取本地化名称，支持中英文切换
            return resourceType switch
            {
                "Food" => "QING_ResourceCost_Food".Translate(),
                "Rest" => "QING_ResourceCost_Rest".Translate(),
                "Comfort" => "QING_ResourceCost_Comfort".Translate(),
                "Mood" => "QING_ResourceCost_Mood".Translate(),
                "Joy" => "QING_ResourceCost_Joy".Translate(),
                "Beauty" => "QING_ResourceCost_Beauty".Translate(),
                "Outdoors" => "QING_ResourceCost_Outdoors".Translate(),
                "Indoors" => "QING_ResourceCost_Indoors".Translate(),
                "MechEnergy" => "QING_ResourceCost_MechEnergy".Translate(),
                _ => resourceType // 未知类型直接显示标识符
            };
        }
    }
}
