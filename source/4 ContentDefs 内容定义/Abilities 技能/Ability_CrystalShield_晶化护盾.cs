using RimWorld;
using System;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace QING_Traits

{

    /// <summary>
    /// 晶化护盾技能组件属性
    /// </summary>
    public class CompProperties_AbilityCrystalShield : CompProperties_AbilityEffect
    {
        /// <summary>
        /// 晶化值最大值
        /// </summary>
        public float crystalEnergyMax = 100f;

        /// <summary>
        /// 护盾冷却时间（游戏刻）
        /// </summary>
        public int cooldownTicks = 60000; // 1天 = 60000游戏刻

        public CompProperties_AbilityCrystalShield()
        {
            this.compClass = typeof(CompAbilityEffect_CrystalShield);
        }
    }

    /// <summary>
    /// 晶化护盾技能效果组件
    /// </summary>
    public class CompAbilityEffect_CrystalShield : CompAbilityEffect
    {
        /// <summary>
        /// 获取组件属性
        /// </summary>
        public new CompProperties_AbilityCrystalShield Props =>
            (CompProperties_AbilityCrystalShield)this.props;

        /// <summary>
        /// 验证目标是否有效
        /// </summary>
        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            Pawn pawn = target.Pawn;
            if (pawn == null)
            {
                if (throwMessages)
                {
                    Messages.Message("QING_CrystalShield.MustSelectPawn".Translate(),
                        MessageTypeDefOf.RejectInput);
                }
                return false;
            }

            // 检查是否为友方
            if (pawn.Faction != this.parent.pawn.Faction)
            {
                if (throwMessages)
                {
                    Messages.Message("QING_CrystalShield.MustTargetFriendly".Translate(),
                        MessageTypeDefOf.RejectInput);
                }
                return false;
            }

            // 检查是否已经死亡
            if (pawn.Dead)
            {
                if (throwMessages)
                {
                    Messages.Message("QING_CrystalShield.TargetDead".Translate(),
                        MessageTypeDefOf.RejectInput);
                }
                return false;
            }

            // 检查是否已经有晶化护盾效果
            Hediff existingShield = pawn.health.hediffSet
                .GetFirstHediffOfDef(HediffDef.Named("QING_CrystalShield"));
            if (existingShield != null)
            {
                if (throwMessages)
                {
                    Messages.Message("QING_CrystalShield.AlreadyHasShield".Translate(),
                        MessageTypeDefOf.RejectInput);
                }
                return false;
            }

            return base.Valid(target, throwMessages);
        }

        /// <summary>
        /// 应用技能效果
        /// </summary>
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);

            Pawn targetPawn = target.Pawn;
            if (targetPawn == null)
                return;

            // 创建晶化护盾效果
            Hediff crystalShield = HediffMaker.MakeHediff(
                HediffDef.Named("QING_CrystalShield"), targetPawn);

            // 设置晶化护盾属性
            if (crystalShield.TryGetComp<HediffComp_CrystalShield>()
                is HediffComp_CrystalShield shieldComp)
            {
                shieldComp.crystalEnergy = this.Props.crystalEnergyMax;
                shieldComp.crystalEnergyMax = this.Props.crystalEnergyMax;
                shieldComp.caster = this.parent.pawn;
            }

            // 添加护盾效果
            targetPawn.health.AddHediff(crystalShield);

            // 显示效果（使用翻译key）
            string appliedText = "QING_CrystalShield.Applied".Translate();
            MoteMaker.ThrowText(targetPawn.DrawPos, targetPawn.Map,
                appliedText, ColorLibrary.Blue, 2f);

            // 添加原版特效
            // 1. 闪光效果
            MoteMaker.MakeAttachedOverlay(targetPawn, DefDatabase<ThingDef>.GetNamed("Mote_ResurrectFlash"), default, 2f, -1f);

            // 播放音效
            SoundDefOf.PsychicPulseGlobal.PlayOneShot(
                new TargetInfo(targetPawn.Position, targetPawn.Map));
        }

        /// <summary>
        /// 获取技能描述
        /// </summary>
        public override string ExtraLabelMouseAttachment(LocalTargetInfo target)
        {
            return "QING_CrystalShield.Description".Translate();
        }
    }
}