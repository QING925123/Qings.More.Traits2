using RimWorld;
using Verse;
using System;

namespace QING_Traits
{
    /// <summary>
    /// 始源驯化技能效果组件属性
    /// </summary>
    public class CompProperties_AbilityPrimalTaming : CompProperties_AbilityEffect
    {
        /// <summary>
        /// 是否显示消息
        /// </summary>
        public bool showMessages = true;

        public CompProperties_AbilityPrimalTaming()
        {
            this.compClass = typeof(CompAbilityEffect_PrimalTaming);
        }
    }

    /// <summary>
    /// 始源驯化技能效果实现
    /// </summary>
    public class CompAbilityEffect_PrimalTaming : CompAbilityEffect
    {
        /// <summary>
        /// 获取组件属性
        /// </summary>
        private new CompProperties_AbilityPrimalTaming Props => (CompProperties_AbilityPrimalTaming)this.props;

        /// <summary>
        /// 验证目标是否有效
        /// </summary>
        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (!base.Valid(target, throwMessages))
                return false;

            Pawn caster = this.parent.pawn;
            Pawn targetPawn = target.Pawn;

            if (caster == null || caster.Dead)
            {
                if (throwMessages)
                    Messages.Message("QING_PrimalTaming_CasterDead".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            if (targetPawn == null || targetPawn.Dead)
            {
                if (throwMessages)
                    Messages.Message("QING_PrimalTaming_TargetDead".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            if (caster.Map == null || targetPawn.Map == null || caster.Map != targetPawn.Map)
            {
                if (throwMessages)
                    Messages.Message("QING_PrimalTaming_DifferentMap".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            // 检查目标是否是虫族
            if (!IsInsect(targetPawn))
            {
                if (throwMessages)
                    Messages.Message("QING_PrimalTaming_NotInsect".Translate(targetPawn.Label), MessageTypeDefOf.RejectInput);
                return false;
            }

            // 检查目标是否已经是驯服的
            if (targetPawn.Faction != null && targetPawn.Faction == caster.Faction)
            {
                if (throwMessages)
                    Messages.Message("QING_PrimalTaming_AlreadyTamed".Translate(targetPawn.Label), MessageTypeDefOf.RejectInput);
                return false;
            }

            // 检查目标是否处于敌对状态
            if (targetPawn.Faction != null && targetPawn.HostileTo(caster.Faction))
            {
                if (throwMessages)
                    Messages.Message("QING_PrimalTaming_Hostile".Translate(targetPawn.Label), MessageTypeDefOf.RejectInput);
                return false;
            }

            return true;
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

            // 强制驯服目标
            ForceTameInsect(caster, targetPawn);

            // 显示驯服成功消息
            if (Props.showMessages && caster.IsColonistPlayerControlled)
            {
                Messages.Message(
                    "QING_PrimalTaming_Success".Translate(caster.LabelShort, targetPawn.Label),
                    caster,
                    MessageTypeDefOf.PositiveEvent
                );
            }

            // 播放驯服特效
            MoteMaker.ThrowText(targetPawn.DrawPos, targetPawn.Map, "QING_PrimalTaming_Mote".Translate(), 3f);
        }

        /// <summary>
        /// 检查目标是否是虫族
        /// </summary>
        private bool IsInsect(Pawn pawn)
        {
            if (pawn == null)
                return false;

            // 检查种族是否属于虫族
            // 通过检查种族的defName是否包含"Insect"或属于虫族派系
            if (pawn.kindDef != null)
            {
                // 检查是否属于虫族派系
                if (pawn.Faction != null && pawn.Faction.def != null && pawn.Faction.def.defName == "Insect")
                    return true;

                // 检查种族名称是否包含虫族特征
                string raceDefName = pawn.kindDef.defName.ToLower();
                if (raceDefName.Contains("insect") || raceDefName.Contains("spider") ||
                    raceDefName.Contains("megaspider") || raceDefName.Contains("centipede"))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 强制驯服虫族
        /// </summary>
        private void ForceTameInsect(Pawn caster, Pawn targetPawn)
        {
            // 将目标设置为施法者的派系
            targetPawn.SetFaction(caster.Faction, caster);

            // 清除目标的精神状态
            if (targetPawn.InMentalState)
            {
                targetPawn.mindState.mentalStateHandler.Reset();
            }

            // 清除目标的攻击目标
            if (targetPawn.mindState.duty != null)
            {
                targetPawn.mindState.duty = null;
            }

            // 清除目标的战斗目标
            if (targetPawn.mindState.enemyTarget != null)
            {
                targetPawn.mindState.enemyTarget = null;
            }

            // 添加驯服后的心情效果（可选）
            if (targetPawn.needs != null && targetPawn.needs.mood != null)
            {
                ThoughtDef tamedThought = DefDatabase<ThoughtDef>.GetNamedSilentFail("Tamed");
                if (tamedThought != null)
                {
                    Thought_Memory thought = (Thought_Memory)ThoughtMaker.MakeThought(tamedThought);
                    targetPawn.needs.mood.thoughts.memories.TryGainMemory(thought);
                }
            }
        }
    }
}
