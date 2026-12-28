using RimWorld;
using System;
using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    #region ==================== 通用随机健康状态附加组件 ====================

    /// <summary>
    /// 通用随机健康状态附加技能效果组件属性
    /// 用于XML配置随机赋予健康状态的列表和概率，适用于任何需要随机附加Hediff的技能
    /// 
    /// 设计意图：
    /// - 通用组件，不绑定特定技能，可复用于任意AbilityDef
    /// - 完全由XML驱动，支持任意数量的候选Hediff
    /// - 概率自动归一化，无需手动确保总和为1
    /// - 联机兼容，使用MPSafeRandom生成确定性随机数
    /// - 所有参数（持续时间、候选列表、消息开关）均由XML配置，代码不做硬编码假设
    /// </summary>
    public class CompProperties_AbilityRandomHediff : CompProperties_AbilityEffect
    {
        /// <summary>
        /// 候选健康状态条目列表
        /// 每个条目包含目标HediffDef和被选中的概率权重（必须在XML中配置）
        /// </summary>
        public List<RandomHediffEntry> hediffEntries = [];

        /// <summary>
        /// 是否显示获得状态的消息提示，默认true
        /// </summary>
        public bool showMessages = true;

        /// <summary>
        /// 获得状态时的消息翻译键（可自定义）
        /// 格式：{0}=施法者名称，{1}=技能名称，{2}=获得的状态名称
        /// 默认值 "QING_AbilityRandomHediff_GainMessage"
        /// 留空则不显示消息
        /// </summary>
        public string gainMessageKey = "QING_AbilityRandomHediff_GainMessage";

        public CompProperties_AbilityRandomHediff()
        {
            this.compClass = typeof(CompAbilityEffect_RandomHediff);
        }
    }

    /// <summary>
    /// 随机健康状态条目数据结构
    /// 在XML中配置每个候选健康状态及其概率权重
    /// </summary>
    public class RandomHediffEntry
    {
        /// <summary>
        /// 目标健康状态定义名称（HediffDef的defName），必须有效
        /// </summary>
        public string hediffDefName = "";

        /// <summary>
        /// 被选中的概率权重（相对值，会自动归一化）
        /// 例如：四个各0.25表示均等概率
        /// </summary>
        public float chance = 1f;
    }

    /// <summary>
    /// 通用随机健康状态附加技能效果实现
    /// 根据XML配置的概率列表，随机选择一个Hediff并赋予目标Pawn
    /// 
    /// 使用方式：
    /// 作为AbilityDef的comps子元素使用，适用于任何需要随机附加Hediff的场景
    /// 持续时间等参数由各Hediff自身的Disappears组件控制，本组件仅负责选择和附加
    /// </summary>
    public class CompAbilityEffect_RandomHediff : CompAbilityEffect
    {
        /// <summary>
        /// 获取组件属性（类型安全转换）
        /// </summary>
        private new CompProperties_AbilityRandomHediff Props => (CompProperties_AbilityRandomHediff)this.props;

        // 同一组赐福由 XML 决定，不干预复用本组件的其他技能。
        private bool Blocked(Pawn caster)
        {
            if (parent.def.defName != "QING_Ability_SpiritDive" ||
                caster?.health?.hediffSet == null || Props.hediffEntries == null) return false;
            foreach (var entry in Props.hediffEntries)
            {
                var def = DefDatabase<HediffDef>.GetNamedSilentFail(entry.hediffDefName);
                if (def != null && caster.health.hediffSet.HasHediff(def)) return true;
            }
            return false;
        }

        public override bool CanCast => base.CanCast && !Blocked(parent.pawn);

        public override bool GizmoDisabled(out string reason)
        {
            if (!Blocked(parent.pawn)) return base.GizmoDisabled(out reason);
            reason = "QING_SpiritDive_Active".Translate().ToString();
            return true;
        }

        /// <summary>
        /// 应用随机健康状态附加效果
        /// 从配置的候选列表中按概率选择一个Hediff并赋予目标
        /// </summary>
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);

            Pawn caster = this.parent.pawn;
            if (caster == null || caster.Dead || Blocked(caster))
                return;

            CompProperties_AbilityRandomHediff props = Props;

            // 防御性检查：候选列表不能为空
            if (props.hediffEntries == null || props.hediffEntries.Count == 0)
            {
                LogUtil.Warning("AbilityRandomHediff：候选健康状态列表为空，请检查XML配置");
                return;
            }

            // 构建权重数组用于加权随机选择
            float[] weights = new float[props.hediffEntries.Count];
            for (int i = 0; i < props.hediffEntries.Count; i++)
            {
                weights[i] = Math.Max(0f, props.hediffEntries[i].chance);
            }

            // 使用联机兼容的加权随机选择
            int selectedIndex = MPSafeRandom.SelectByWeight(weights, caster, "AbilityRandomHediff");
            if (selectedIndex < 0 || selectedIndex >= props.hediffEntries.Count)
            {
                LogUtil.Warning("AbilityRandomHediff：随机选择失败，使用默认第一个");
                selectedIndex = 0;
            }

            RandomHediffEntry selectedEntry = props.hediffEntries[selectedIndex];

            // 解析HediffDef（防御性：找不到则跳过）
            HediffDef targetHediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(selectedEntry.hediffDefName);
            if (targetHediffDef == null)
            {
                LogUtil.Error($"AbilityRandomHediff：找不到HediffDef '{selectedEntry.hediffDefName}'，请确认defName正确");
                return;
            }

            // 创建并赋予健康状态
            Hediff hediff = HediffMaker.MakeHediff(targetHediffDef, caster);
            if (hediff == null)
            {
                LogUtil.Error($"AbilityRandomHediff：创建Hediff '{selectedEntry.hediffDefName}' 失败");
                return;
            }

            // 设置初始严重度为1（满效果）
            hediff.Severity = 1f;

            // 将Hediff添加到Pawn身上
            // 注意：持续时间由Hediff自身定义的HediffCompProperties_Disappears控制，
            // 本组件不干预任何与时间相关的参数，完全由XML驱动
            caster.health.AddHediff(hediff);
            // 其他技能也使用此组件。仅灵潜在增益实际存在后确认本次收尾。
            if (parent.def.defName == "QING_Ability_SpiritDive" && caster.health.hediffSet.HasHediff(targetHediffDef))
                Patch_Ability_FinishFx.Confirm(parent, caster);

            // 显示获得状态的消息提示
            // 消息格式由XML配置的gainMessageKey决定，参数：{0}=施法者，{1}=技能名，{2}=状态名
            if (props.showMessages && caster.IsColonistPlayerControlled && !string.IsNullOrEmpty(props.gainMessageKey))
            {
                Messages.Message(
                    props.gainMessageKey.Translate(caster.LabelShort, this.parent.def.label, targetHediffDef.label),
                    caster,
                    MessageTypeDefOf.PositiveEvent
                );
            }
        }

        /// <summary>
        /// 验证目标是否有效
        /// 确保施法者存活
        /// </summary>
        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (!base.Valid(target, throwMessages))
                return false;

            Pawn caster = this.parent.pawn;
            if (caster == null || caster.Dead)
            {
                if (throwMessages)
                    Messages.Message("QING_AbilityRandomHediff_CasterInvalid".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            if (Blocked(caster))
            {
                if (throwMessages) Messages.Message("QING_SpiritDive_Active".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            return true;
        }
    }

    #endregion
}
