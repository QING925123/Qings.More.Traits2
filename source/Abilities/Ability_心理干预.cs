using RimWorld;
using Verse;
using Verse.AI;

namespace QING_Traits
{
    // =====================================================================
    //  组件一：解除精神崩溃 —— 通用可配置组件
    //  用途：立即结束目标的精神崩溃状态，打断当前工作
    //  配置项：无需额外配置（纯行为组件）
    //  复用方式：任何技能XML中添加此comp即可赋予"解除崩溃"效果
    // =====================================================================

    /// <summary>
    /// 解除精神崩溃技能效果属性
    /// </summary>
    public class CompProperties_AbilityEndMentalBreak : CompProperties_AbilityEffect
    {
        public CompProperties_AbilityEndMentalBreak()
        {
            this.compClass = typeof(CompAbilityEffect_EndMentalBreak);
        }
    }

    /// <summary>
    /// 解除精神崩溃技能效果实现
    /// 核心逻辑：检测目标是否处于精神崩溃状态 → 重置精神状态 → 强制打断当前工作
    /// 为纯行为组件，无额外配置参数，可直接复用
    /// </summary>
    public class CompAbilityEffect_EndMentalBreak : CompAbilityEffect
    {
        /// <summary>
        /// 验证目标是否有效
        /// 目标必须：非空、存活、非敌对、有精神状态系统
        /// </summary>
        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            Pawn caster = this.parent.pawn;
            Pawn targetPawn = target.Pawn ?? caster;

            if (caster == null)
                return false;

            if (targetPawn == null || targetPawn.Dead)
                return false;

            if (targetPawn.HostileTo(caster))
            {
                if (throwMessages)
                    Messages.Message("QING_PsychicIntervention_Hostile".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            if (targetPawn.mindState?.mentalStateHandler == null)
                return false;

            return true;
        }

        /// <summary>
        /// 应用效果：结束目标的精神崩溃
        /// </summary>
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);

            Pawn caster = this.parent.pawn;
            Pawn targetPawn = target.Pawn ?? caster;

            // 安全检查
            if (caster == null || targetPawn == null)
                return;

            if (targetPawn.mindState?.mentalStateHandler == null)
                return;

            if (targetPawn.HostileTo(caster))
                return;

            // 仅在目标处于精神崩溃状态时执行
            if (targetPawn.mindState.mentalStateHandler.InMentalState)
            {
                // 立即重置精神状态 —— 结束当前的精神崩溃
                targetPawn.mindState.mentalStateHandler.Reset();

                // 强制打断当前工作，让角色从崩溃行为中脱离
                Pawn_JobTracker jobTracker = targetPawn.jobs;
                jobTracker?.EndCurrentJob(JobCondition.InterruptForced, true, true);
            }

            // 显示施放成功消息
            Messages.Message(
                "QING_PsychicIntervention_Applied".Translate(caster.LabelShort, targetPawn.LabelShort),
                targetPawn,
                MessageTypeDefOf.PositiveEvent
            );
        }
    }


    // =====================================================================
    //  组件二：赋予心情记忆 —— 通用可配置组件
    //  用途：通过ThoughtDef为目标赋予一个持续的心情记忆
    //  配置项：thoughtDef（指定要赋予的ThoughtDef名称）
    //  复用方式：在XML中配置不同的thoughtDef即可用于不同技能
    // =====================================================================

    /// <summary>
    /// 赋予心情记忆技能效果属性
    /// 可配置项：thoughtDefName —— 指定要赋予的ThoughtDef的defName
    /// </summary>
    public class CompProperties_AbilityGrantThought : CompProperties_AbilityEffect
    {
        /// <summary>
        /// 要赋予的ThoughtDef的defName（必填）
        /// 示例：QING_PsychicInterventionCalm
        /// </summary>
        public string thoughtDefName;

        public CompProperties_AbilityGrantThought()
        {
            this.compClass = typeof(CompAbilityEffect_GrantThought);
        }
    }

    /// <summary>
    /// 赋予心情记忆技能效果实现
    /// 核心逻辑：从XML读取thoughtDefName → 解析为ThoughtDef → 通过TryGainMemory赋予目标
    /// 完全通用化，只需在XML中指定不同的thoughtDefName即可复用
    /// </summary>
    public class CompAbilityEffect_GrantThought : CompAbilityEffect
    {
        /// <summary>
        /// 获取组件属性（类型安全转换）
        /// </summary>
        private new CompProperties_AbilityGrantThought Props => (CompProperties_AbilityGrantThought)this.props;

        /// <summary>
        /// 缓存解析后的ThoughtDef（避免每次Apply都重新查找）
        /// </summary>
        private ThoughtDef cachedThoughtDef;

        /// <summary>
        /// 获取（或首次解析并缓存）目标ThoughtDef
        /// 带空值保护：如果XML中未配置或defName无效则返回null
        /// </summary>
        private ThoughtDef ResolvedThoughtDef
        {
            get
            {
                if (cachedThoughtDef == null && !string.IsNullOrEmpty(Props.thoughtDefName))
                {
                    cachedThoughtDef = ThoughtDef.Named(Props.thoughtDefName);
                }
                return cachedThoughtDef;
            }
        }

        /// <summary>
        /// 验证目标有效性 + ThoughtDef配置有效性
        /// </summary>
        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            // 先检查ThoughtDef是否有效配置
            if (string.IsNullOrEmpty(Props.thoughtDefName) || ResolvedThoughtDef == null)
            {
                if (throwMessages)
                {
                    Messages.Message(
                        "QING_GrantThought_InvalidConfig".Translate(),
                        MessageTypeDefOf.RejectInput
                    );
                }
                return false;
            }

            Pawn caster = this.parent.pawn;
            Pawn targetPawn = target.Pawn ?? caster;

            if (caster == null || targetPawn == null || targetPawn.Dead)
                return false;

            if (targetPawn.HostileTo(caster))
                return false;

            // 目标必须有心情系统才能接收心情记忆
            if (targetPawn.needs?.mood?.thoughts?.memories == null)
                return false;

            return true;
        }

        /// <summary>
        /// 应用效果：赋予目标指定的心情记忆
        /// </summary>
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);

            Pawn caster = this.parent.pawn;
            Pawn targetPawn = target.Pawn ?? caster;

            // 安全检查
            if (caster == null || targetPawn == null)
                return;

            // 再次验证ThoughtDef和目标的心情系统
            ThoughtDef thoughtDef = ResolvedThoughtDef;
            if (thoughtDef == null)
            {
                LogUtil.Warning($"[QING_Traits] GrantThought: 无法找到ThoughtDef '{Props.thoughtDefName}'，请检查XML配置");
                return;
            }

            if (targetPawn.needs?.mood?.thoughts?.memories == null)
                return;

            // 赋予心情记忆（Thought_Memory类型会自动处理持续时间和叠加逻辑）
            targetPawn.needs.mood.thoughts.memories.TryGainMemory(thoughtDef);
        }
    }
}
