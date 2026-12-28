using RimWorld;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 召唤商队技能效果组件属性
    /// </summary>
    public class CompProperties_AbilitySummonCaravan : CompProperties_AbilityEffect
    {
        /// <summary>
        /// 是否显示消息
        /// </summary>
        public bool showMessages = true;

        public CompProperties_AbilitySummonCaravan()
        {
            this.compClass = typeof(CompAbilityEffect_SummonCaravan);
        }
    }

    /// <summary>
    /// 召唤商队技能效果实现
    /// </summary>
    public class CompAbilityEffect_SummonCaravan : CompAbilityEffect
    {
        /// <summary>
        /// 获取组件属性
        /// </summary>
        private new CompProperties_AbilitySummonCaravan Props => (CompProperties_AbilitySummonCaravan)this.props;

        /// <summary>
        /// 验证目标是否有效
        /// </summary>
        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (!base.Valid(target, throwMessages))
                return false;

            Pawn caster = this.parent.pawn;

            if (caster == null || caster.Dead)
            {
                if (throwMessages)
                    Messages.Message("QING_SummonCaravan_CasterDead".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            if (caster.Map == null)
            {
                if (throwMessages)
                    Messages.Message("QING_SummonCaravan_NoMap".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            if (!Find.FactionManager.AllFactionsVisible.Any(IsEligible))
            {
                if (throwMessages) Messages.Message("QING_SummonCaravan_NoFaction".Translate(), MessageTypeDefOf.RejectInput);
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
            if (caster?.Map == null)
            {
                parent.ResetCooldown();
                return;
            }

            Map map = caster.Map;

            // 1. 获取一个随机的友好或中立派系
            Faction faction = GetRandomTraderFaction();
            if (faction == null)
            {
                parent.ResetCooldown();
                if (Props.showMessages && caster.IsColonistPlayerControlled)
                {
                    Messages.Message(
                        "QING_SummonCaravan_NoFaction".Translate(),
                        caster,
                        MessageTypeDefOf.RejectInput
                    );
                }
                return;
            }

            // 2. 获取该派系的商队类型
            TraderKindDef traderKind = GetTraderKind(faction);
            if (traderKind == null)
            {
                parent.ResetCooldown();
                if (Props.showMessages && caster.IsColonistPlayerControlled)
                {
                    Messages.Message(
                        "QING_SummonCaravan_NoTraderKind".Translate(faction.Name),
                        caster,
                        MessageTypeDefOf.RejectInput
                    );
                }
                return;
            }

            // 3. 使用原版商队事件系统触发商队
            IncidentParms parms = new()
            {
                target = map,
                faction = faction,
                traderKind = traderKind,
                raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn,
                points = Mathf.Max(300, 1000f * 0.5f) // 使用固定值避免调用不存在的API
            };

            // 4. 触发商队事件
            IncidentDef incidentDef = DefDatabase<IncidentDef>.GetNamedSilentFail("TraderCaravanArrival");
            if (incidentDef != null && incidentDef.Worker.TryExecute(parms))
            {
                // 5. 显示成功消息
                if (Props.showMessages && caster.IsColonistPlayerControlled)
                {
                    Messages.Message(
                        "QING_SummonCaravan_Success".Translate(
                            caster.LabelShort,
                            faction.Name
                        ),
                        caster,
                        MessageTypeDefOf.PositiveEvent
                    );
                }

                // 事件真正接受请求后才给出金币与抵达音。
                QingCastCue.PointToCaravan(caster, parms.spawnCenter);
                Patch_Ability_FinishFx.Confirm(parent, caster);
            }
            else
            {
                parent.ResetCooldown();
                if (Props.showMessages && caster.IsColonistPlayerControlled)
                {
                    Messages.Message(
                        "QING_SummonCaravan_Failed".Translate(),
                        caster,
                        MessageTypeDefOf.RejectInput
                    );
                }
            }
        }

        /// <summary>
        /// 获取一个随机的友好或中立派系
        /// </summary>
        private Faction GetRandomTraderFaction()
        {
            // 获取所有非玩家、非敌对的派系
            List<Faction> potentialFactions = [.. Find.FactionManager.AllFactionsVisible.Where(IsEligible)];

            if (potentialFactions.Count == 0)
                return null;

            // 使用联机兼容的确定性随机选择，确保联机同步
            return MPSafeRandom.SelectFromList(potentialFactions, parent.pawn, "Caravan_Faction");
        }

        private static bool IsEligible(Faction f) =>
            !f.IsPlayer && !f.HostileTo(Faction.OfPlayer) && !f.def.hidden &&
            !f.def.caravanTraderKinds.NullOrEmpty() && f.def.caravanTraderKinds.Any(tk => tk.requestable);


        /// <summary>
        /// 获取派系的商队类型
        /// </summary>
        private TraderKindDef GetTraderKind(Faction faction)
        {
            if (faction.def.caravanTraderKinds.NullOrEmpty())
                return null;

            // 优先选择可请求的商队类型
            List<TraderKindDef> requestableTraders = [.. faction.def.caravanTraderKinds.Where(tk => tk.requestable)];

            if (requestableTraders.Count > 0)
                // 使用联机兼容的确定性随机选择，确保联机同步
                return MPSafeRandom.SelectFromList(requestableTraders, parent.pawn, "Caravan_Trader");

            // 使用联机兼容的确定性随机选择，确保联机同步
            return MPSafeRandom.SelectFromList(faction.def.caravanTraderKinds, parent.pawn, "Caravan_TraderFallback");
        }

        /// <summary>
        /// 获取技能描述
        /// </summary>
        public override string ExtraLabelMouseAttachment(LocalTargetInfo target)
        {
            return "QING_SummonCaravan_Tooltip".Translate();
        }
    }
}
