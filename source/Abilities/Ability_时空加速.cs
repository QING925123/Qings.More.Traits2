using RimWorld;
using System;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.Sound;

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
    /// 清除目标所有技能的冷却时间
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
            if (targetPawn.Faction != caster.Faction)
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

            // 检查目标是否有处于冷却中的技能
            if (!HasAnyAbilityOnCooldown(targetPawn))
            {
                if (throwMessages)
                    Messages.Message("QING_TimeAcceleration_NoCooldowns".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            return true;
        }

        /// <summary>
        /// 检查目标是否有处于冷却中的技能
        /// </summary>
        private bool HasAnyAbilityOnCooldown(Pawn pawn)
        {
            if (pawn?.abilities == null)
                return false;

            return pawn.abilities.AllAbilitiesForReading.Any(ability => ability.CooldownTicksRemaining > 0);
        }

        /// <summary>
        /// 获取处于冷却中的技能数量
        /// </summary>
        private int GetCooldownAbilityCount(Pawn pawn)
        {
            if (pawn?.abilities == null)
                return 0;

            return pawn.abilities.AllAbilitiesForReading.Count(ability => ability.CooldownTicksRemaining > 0);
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
                return;

            // 清除目标所有技能的冷却时间
            int clearedCount = ClearAllCooldowns(targetPawn);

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

            // 播放音效
            SoundDefOf.PsychicPulseGlobal.PlayOneShot(new TargetInfo(targetPawn.Position, targetPawn.Map));
        }

        /// <summary>
        /// 清除目标所有技能的冷却时间
        /// </summary>
        private int ClearAllCooldowns(Pawn pawn)
        {
            if (pawn?.abilities == null)
                return 0;

            int clearedCount = 0;

            foreach (Ability ability in pawn.abilities.AllAbilitiesForReading)
            {
                if (ability.CooldownTicksRemaining > 0)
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

            // 1. 时空扭曲特效 - 使用多个闪光粒子
            for (int i = 0; i < 5; i++)
            {
                Vector3 offset = new(
                    Rand.Range(-0.5f, 0.5f),
                    0,
                    Rand.Range(-0.5f, 0.5f)
                );
                FleckMaker.ThrowLightningGlow(targetPawn.DrawPos + offset, map, 1.5f);
            }

            // 2. 时间加速特效 - 使用闪光
            MoteMaker.MakeAttachedOverlay(targetPawn, DefDatabase<ThingDef>.GetNamed("Mote_ResurrectFlash"), default, 2f, -1f);

            // 3. 显示"时间加速"文字
            MoteMaker.ThrowText(
                targetPawn.DrawPos + new Vector3(0, 0, 0.5f),
                map,
                "QING_TimeAcceleration_Mote".Translate(),
                ColorLibrary.Cyan,
                3f
            );

            // 4. 环形扩散特效
            for (int i = 0; i < 8; i++)
            {
                float angle = (float)i / 8f * 2f * (float)Math.PI;
                Vector3 pos = targetPawn.DrawPos + new Vector3(
                    (float)Math.Cos(angle) * 1f,
                    0,
                    (float)Math.Sin(angle) * 1f
                );
                FleckMaker.ThrowLightningGlow(pos, map, 1.0f);
            }
        }

        /// <summary>
        /// 获取技能描述
        /// </summary>
        public override string ExtraLabelMouseAttachment(LocalTargetInfo target)
        {
            if (target.Pawn == null)
                return null;

            int cooldownCount = GetCooldownAbilityCount(target.Pawn);

            if (cooldownCount > 0)
            {
                return "QING_TimeAcceleration_Tooltip".Translate(cooldownCount);
            }
            else
            {
                return "QING_TimeAcceleration_TooltipNoCooldown".Translate();
            }
        }
    }
}
