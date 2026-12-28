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
        public float crystalEnergyMax = 80f;

        /// <summary>
        /// 护盾冷却时间（游戏刻）
        /// </summary>
        public int cooldownTicks = 600000; // 10游戏天，实际冷却由 AbilityDef 控制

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

            // 护盾成功挂上目标的一刻：冰蓝盾牌图标从目标身上跳出 + 自建「护盾成形」音
            // 图标走原版 meta icon 通道（自带 30~60 度上抛弧线、0.7 缩放、轻微自旋）
            if (targetPawn.Spawned && targetPawn.MapHeld != null)
            {
                FleckDef shieldIcon = DefDatabase<FleckDef>.GetNamedSilentFail("QING_Fleck_ShieldIcon");
                if (shieldIcon != null)
                {
                    FleckMaker.ThrowMetaIcon(targetPawn.Position, targetPawn.MapHeld, shieldIcon);
                }

                SoundDef formSound = DefDatabase<SoundDef>.GetNamedSilentFail("QING_CrystalShield_Form");
                formSound?.PlayOneShot(new TargetInfo(targetPawn.Position, targetPawn.MapHeld));
            }
        }

        /// <summary>
        /// 获取技能描述
        /// </summary>
        public override string ExtraLabelMouseAttachment(LocalTargetInfo target)
        {
            return "QING_CrystalShield_AbilityTip".Translate(Props.crystalEnergyMax.ToString("F0"));
        }
    }
}