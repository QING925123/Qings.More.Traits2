using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 随身血浆技能效果组件属性
    /// </summary>
    public class CompProperties_AbilityPortablePlasma : CompProperties_AbilityEffect
    {
        /// <summary>
        /// 失血严重度的固定扣减量
        /// </summary>
        public float bloodLossRecoveryPercent = 0.35f;

        /// <summary>
        /// 是否显示治疗消息
        /// </summary>
        public bool showMessage = true;

        public CompProperties_AbilityPortablePlasma()
        {
            this.compClass = typeof(CompAbilityEffect_PortablePlasma);
        }
    }

    /// <summary>
    /// 随身血浆技能效果实现
    /// </summary>
    public class CompAbilityEffect_PortablePlasma : CompAbilityEffect
    {
        /// <summary>
        /// 获取组件属性
        /// </summary>
        private new CompProperties_AbilityPortablePlasma Props => (CompProperties_AbilityPortablePlasma)this.props; // 使用 new 关键字

        /// <summary>
        /// 验证目标是否有效
        /// </summary>
        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            Pawn targetPawn = target.Pawn;

            // 基础验证
            if (!base.Valid(target, throwMessages))
                return false;

            // 目标必须是活着的生物
            if (targetPawn == null || targetPawn.Dead)
            {
                if (throwMessages)
                    Messages.Message("QING_PortablePlasma_TargetDead".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            // 检查目标是否有失血状态
            if (!HasBloodLoss(targetPawn))
            {
                if (throwMessages)
                    Messages.Message("QING_PortablePlasma_NoBloodLoss".Translate(targetPawn.LabelShort), MessageTypeDefOf.RejectInput);
                return false;
            }

            return true;
        }

        /// <summary>
        /// 检查目标是否有失血状态
        /// </summary>
        private bool HasBloodLoss(Pawn pawn)
        {
            if (pawn == null || pawn.health == null || pawn.health.hediffSet == null)
                return false;

            // 检查是否有失血hediff
            Hediff bloodLossHediff = pawn.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.BloodLoss);
            return bloodLossHediff != null && bloodLossHediff.Severity > 0f;
        }

        /// <summary>
        /// 应用技能效果
        /// </summary>
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);

            Pawn targetPawn = target.Pawn;
            if (targetPawn == null || targetPawn.Dead)
                return;

            if (Props.bloodLossRecoveryPercent <= 0f || !HasBloodLoss(targetPawn))
                return;

            HealthUtility.AdjustSeverity(targetPawn, HediffDefOf.BloodLoss, -Props.bloodLossRecoveryPercent);

            // 显示治疗消息
            if (Props.showMessage && targetPawn.IsColonistPlayerControlled)
            {
                Messages.Message(
                    "QING_PortablePlasma_Applied".Translate(this.parent.pawn.LabelShort, targetPawn.LabelShort),
                    targetPawn,
                    MessageTypeDefOf.PositiveEvent
                );
            }

            // 添加视觉特效
            if (targetPawn.Spawned)
            {
                // 使用治疗十字特效替代 MedicalTreatment[161]
                FleckMaker.ThrowMetaIcon(targetPawn.Position, targetPawn.Map, FleckDefOf.HealingCross);
            }
        }

        /// <summary>
        /// 获取技能描述
        /// </summary>
        public override string ExtraLabelMouseAttachment(LocalTargetInfo target)
        {
            Pawn targetPawn = target.Pawn;
            if (targetPawn != null && HasBloodLoss(targetPawn))
            {
                // 显示目标当前的失血量
                Hediff bloodLoss = targetPawn.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.BloodLoss);
                if (bloodLoss != null)
                {
                    float bloodLossPercent = bloodLoss.Severity * 100f;
                    return "QING_PortablePlasma_BloodLossInfo".Translate(
                        targetPawn.LabelShort,
                        bloodLossPercent.ToString("F1")
                    );
                }
            }
            return base.ExtraLabelMouseAttachment(target);
        }
    }
}