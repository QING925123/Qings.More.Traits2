using RimWorld;
using System;
using System.Linq;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 时空加速技能组件属性
    /// </summary>
    public class CompProperties_AbilityTimeAcceleration : CompProperties_AbilityEffect
    {
        /// <summary>
        /// 是否显示消息
        /// </summary>
        public bool showMessages = true;

        /// <summary>
        /// 是否显示特效
        /// </summary>
        public bool showEffects = true;

        public CompProperties_AbilityTimeAcceleration()
        {
            this.compClass = typeof(CompAbilityEffect_TimeAcceleration);
        }
    }

    /// <summary>
    /// 时空加速技能效果实现
    /// 清除目标除时空加速外的技能冷却
    /// </summary>
    public class CompAbilityEffect_TimeAcceleration : CompAbilityEffect
    {
        /// <summary>
        /// 获取组件属性
        /// </summary>
        private new CompProperties_AbilityTimeAcceleration Props => (CompProperties_AbilityTimeAcceleration)this.props;

        /// <summary>
        /// 验证目标是否有效
        /// </summary>
        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (!base.Valid(target, throwMessages))
                return false;

            Pawn caster = this.parent.pawn;
            Pawn targetPawn = target.Pawn;

            // 检查施法者是否存活
            if (caster == null || caster.Dead)
            {
                if (throwMessages)
                    Messages.Message("QING_TimeAcceleration_CasterDead".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            // 检查目标是否为Pawn
            if (targetPawn == null)
            {
                if (throwMessages)
                    Messages.Message("QING_TimeAcceleration_MustTargetPawn".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            // 检查目标是否为友方
            if (targetPawn == caster || !targetPawn.Spawned || targetPawn.Map != caster.Map ||
                targetPawn.Faction != caster.Faction)
            {
                if (throwMessages)
                    Messages.Message("QING_TimeAcceleration_MustTargetFriendly".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            // 检查目标是否死亡
            if (targetPawn.Dead)
            {
                if (throwMessages)
                    Messages.Message("QING_TimeAcceleration_TargetDead".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            // 检查目标是否有技能系统
            if (targetPawn.abilities == null)
            {
                if (throwMessages)
                    Messages.Message("QING_TimeAcceleration_NoAbilities".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            // 检查目标是否有可刷新的技能
            if (!HasRefreshableAbility(targetPawn))
            {
                if (throwMessages)
                    Messages.Message("QING_TimeAcceleration_NoneEligible".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            return true;
        }

        // 不同角色持有不同的 Ability 实例，按定义排除同名技能，防止相互刷新。
        private bool CanRefresh(Ability ability) =>
            ability.def != parent.def && ability.CooldownTicksRemaining > 0;

        /// <summary>
        /// 检查目标是否有可刷新的技能
        /// </summary>
        private bool HasRefreshableAbility(Pawn pawn)
        {
            if (pawn?.abilities == null)
                return false;

            return pawn.abilities.AllAbilitiesForReading.Any(CanRefresh);
        }

        /// <summary>
        /// 获取可刷新的技能数量
        /// </summary>
        private int GetRefreshableAbilityCount(Pawn pawn)
        {
            if (pawn?.abilities == null)
                return 0;

            return pawn.abilities.AllAbilitiesForReading.Count(CanRefresh);
        }

        /// <summary>
        /// 应用技能效果
        /// </summary>
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);

            Pawn caster = this.parent.pawn;
            Pawn targetPawn = target.Pawn;

            if (caster == null || targetPawn == null)
            {
                parent.ResetCooldown();
                return;
            }
            int clearedCount = ClearEligibleCooldowns(targetPawn);
            if (clearedCount == 0)
            {
                parent.ResetCooldown();
                return;
            }
            Patch_Ability_FinishFx.Confirm(parent, target);

            // 显示成功消息
            if (Props.showMessages && caster.IsColonistPlayerControlled)
            {
                Messages.Message(
                    "QING_TimeAcceleration_Success".Translate(
                        caster.LabelShort,
                        targetPawn.LabelShort,
                        clearedCount
                    ),
                    targetPawn,
                    MessageTypeDefOf.PositiveEvent
                );
            }

            // 播放视觉特效
            if (Props.showEffects && targetPawn.Spawned)
            {
                PlayVisualEffects(targetPawn);
            }
        }

        /// <summary>
        /// 清除目标除时空加速外的技能冷却
        /// </summary>
        private int ClearEligibleCooldowns(Pawn pawn)
        {
            if (pawn?.abilities == null)
                return 0;

            int clearedCount = 0;

            foreach (Ability ability in pawn.abilities.AllAbilitiesForReading)
            {
                if (CanRefresh(ability))
                {
                    // 清除冷却
                    ability.StartCooldown(0);
                    clearedCount++;
                }
            }

            return clearedCount;
        }

        /// <summary>
        /// 播放视觉特效
        /// </summary>
        private void PlayVisualEffects(Pawn targetPawn)
        {
            Map map = targetPawn.Map;

            // 表盘与轨道由前摇驱动，到点只闪一次。
            FleckMaker.ThrowLightningGlow(targetPawn.DrawPos, map, 1.1f);
            MoteMaker.ThrowText(
                targetPawn.DrawPos + new Vector3(0, 0, 0.5f),
                map,
                "QING_TimeAcceleration_Mote".Translate(),
                ColorLibrary.Cyan,
                3f
            );
        }

        /// <summary>
        /// 获取技能描述
        /// </summary>
        public override string ExtraLabelMouseAttachment(LocalTargetInfo target)
        {
            if (target.Pawn == null)
                return null;

            int cooldownCount = GetRefreshableAbilityCount(target.Pawn);

            if (cooldownCount > 0)
            {
                return "QING_TimeAcceleration_EligibleCount".Translate(cooldownCount);
            }
            else
            {
                return "QING_TimeAcceleration_NoneEligible".Translate();
            }
        }
    }
}
