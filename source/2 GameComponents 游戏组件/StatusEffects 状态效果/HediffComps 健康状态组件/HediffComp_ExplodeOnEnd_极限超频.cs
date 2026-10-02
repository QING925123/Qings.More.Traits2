using System;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 爆炸结束主组件类
    /// 当状态移除时对目标造成伤害
    /// </summary>
    public class HediffComp_ExplodeOnEnd : HediffComp
    {
        public HediffCompProperties_ExplodeOnEnd Props
        {
            get
            {
                return (HediffCompProperties_ExplodeOnEnd)this.props;
            }
        }

        /// <summary>
        /// 当状态移除时调用
        /// </summary>
        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();

            Pawn pawn = this.Pawn;

            if (pawn != null && !pawn.Dead)
            {
                // 使用翻译键的日志（可选）
                if (Prefs.DevMode)
                {
                    LogUtil.Message("HediffExplodeOnEnd_LogMessage".Translate(
                        pawn.LabelCap,
                        Props.damageAmount.ToString("F0"),
                        Props.DamageDef.label
                    ));
                }

                // 对目标造成伤害
                DamageInfo damageInfo = new(
                    Props.DamageDef,
                    Props.damageAmount,
                    armorPenetration: 9999f,
                    instigator: pawn,
                    hitPart: pawn.health.hediffSet.GetBrain() ?? pawn.RaceProps.body.corePart,
                    category: DamageInfo.SourceCategory.Collapse
                );

                // 添加战斗日志记录
                damageInfo.SetAllowDamagePropagation(false);
                pawn.TakeDamage(damageInfo);

                // 发送消息（如果需要通知玩家）
                if (pawn.Faction == Faction.OfPlayer)
                {
                    Messages.Message(
                        "HediffExplodeOnEnd_DestroyedMessage".Translate(pawn.LabelShortCap),
                        pawn,
                        MessageTypeDefOf.NegativeEvent
                    );
                }
            }
        }

        /// <summary>
        /// 在状态描述中显示额外信息
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                // 检查是否有倒计时组件
                HediffComp_Disappears disappearComp = this.parent.TryGetComp<HediffComp_Disappears>();
                if (disappearComp != null && disappearComp.ticksToDisappear > 0)
                {
                    return "HediffExplodeOnEnd_TipWarning".Translate(
                        disappearComp.ticksToDisappear.ToStringTicksToPeriod()
                    );
                }
                return "HediffExplodeOnEnd_Tip".Translate();
            }
        }

        /// <summary>
        /// 在检视面板中显示描述
        /// </summary>
        public override string CompLabelInBracketsExtra
        {
            get
            {
                if (Props.descriptionKey != null)
                {
                    return Props.descriptionKey.Translate();
                }
                return base.CompLabelInBracketsExtra;
            }
        }
    }
}