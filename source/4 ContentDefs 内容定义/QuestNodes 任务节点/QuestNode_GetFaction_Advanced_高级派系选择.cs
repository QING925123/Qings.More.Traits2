using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 高级派系选择节点
    /// 逻辑与原版 QuestNode_GetFaction 保持一致，但额外过滤科技等级低于配置阈值的派系，
    /// 用于「解救特殊囚犯」系列任务排除部落/中世纪敌人，保证敌人具备工业级以上科技与穿甲价值
    /// </summary>
    public class QING_QuestNode_GetFaction_Advanced : QuestNode
    {
        [NoTranslate]
        public SlateRef<string> storeAs;

        public SlateRef<bool> allowEnemy;

        public SlateRef<bool> allowNeutral;

        public SlateRef<bool> allowAlly;

        public SlateRef<bool> allowAskerFaction;

        public SlateRef<bool?> allowPermanentEnemy;

        public SlateRef<bool> mustBePermanentEnemy;

        public SlateRef<bool> playerCantBeAttackingCurrently;

        public SlateRef<bool> peaceTalksCantExist;

        public SlateRef<bool> leaderMustBeSafe;

        public SlateRef<bool> mustHaveGoodwillRewardsEnabled;

        public SlateRef<Pawn> ofPawn;

        public SlateRef<Thing> mustBeHostileToFactionOf;

        public SlateRef<IEnumerable<Faction>> exclude;

        public SlateRef<IEnumerable<Faction>> allowedHiddenFactions;

        /// <summary>
        /// 允许的最低科技等级（默认工业级，用于排除部落/中世纪）
        /// </summary>
        public TechLevel minTechLevel = TechLevel.Industrial;

        protected override bool TestRunInt(Slate slate)
        {
            if (slate.TryGet<Faction>(storeAs.GetValue(slate), out var var) && IsGoodFaction(var, slate))
            {
                return true;
            }
            if (TryFindFaction(out var, slate))
            {
                slate.Set(storeAs.GetValue(slate), var);
                return true;
            }
            return false;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            if ((!QuestGen.slate.TryGet<Faction>(storeAs.GetValue(slate), out var var) || !IsGoodFaction(var, QuestGen.slate)) && TryFindFaction(out var, QuestGen.slate))
            {
                QuestGen.slate.Set(storeAs.GetValue(slate), var);
                if (!var.Hidden)
                {
                    QuestPart_InvolvedFactions part = new();
                    part.factions.Add(var);
                    QuestGen.quest.AddPart(part);
                }
            }
        }

        private bool TryFindFaction(out Faction faction, Slate slate)
        {
            // 联机兼容：原版 TryRandomElement 走全局 Rand，会破坏联机同步。
            // 任务生成阶段没有角色可作种子，故传 null（种子退化为 tick + context，两端仍然一致）；
            // 同一 tick 内 TestRunInt 与 RunInt 会得到同一个派系，恰好保证「判定与生成」结果一致。
            List<Faction> candidates = (from x in Find.FactionManager.GetFactions(allowHidden: true)
                where IsGoodFaction(x, slate)
                select x).ToList();
            faction = MPSafeRandom.SelectFromList(candidates, null, "QuestGetFactionAdvanced");
            return faction != null;
        }

        private bool IsGoodFaction(Faction faction, Slate slate)
        {
            // 新增：排除科技等级低于配置阈值的派系（部落/中世纪）
            if (faction.def.techLevel < minTechLevel)
            {
                return false;
            }

            // 以下逻辑与原版 QuestNode_GetFaction 保持一致
            if (faction.Hidden && (allowedHiddenFactions.GetValue(slate) == null || !allowedHiddenFactions.GetValue(slate).Contains(faction)))
            {
                return false;
            }
            if (ofPawn.GetValue(slate) != null && faction != ofPawn.GetValue(slate).Faction)
            {
                return false;
            }
            if (exclude.GetValue(slate) != null && exclude.GetValue(slate).Contains(faction))
            {
                return false;
            }
            if (mustBePermanentEnemy.GetValue(slate) && !faction.def.permanentEnemy)
            {
                return false;
            }
            if (!allowEnemy.GetValue(slate) && faction.HostileTo(Faction.OfPlayer))
            {
                return false;
            }
            if (!allowNeutral.GetValue(slate) && faction.PlayerRelationKind == FactionRelationKind.Neutral)
            {
                return false;
            }
            if (!allowAlly.GetValue(slate) && faction.PlayerRelationKind == FactionRelationKind.Ally)
            {
                return false;
            }
            bool? value = allowPermanentEnemy.GetValue(slate);
            if (value.HasValue && value != true && faction.def.permanentEnemy)
            {
                return false;
            }
            if (playerCantBeAttackingCurrently.GetValue(slate) && SettlementUtility.IsPlayerAttackingAnySettlementOf(faction))
            {
                return false;
            }
            if (mustHaveGoodwillRewardsEnabled.GetValue(slate) && !faction.allowGoodwillRewards)
            {
                return false;
            }
            if (peaceTalksCantExist.GetValue(slate))
            {
                if (PeaceTalksExist(faction))
                {
                    return false;
                }
                string tag = QuestNode_QuestUnique.GetProcessedTag("PeaceTalks", faction);
                if (Find.QuestManager.questsInDisplayOrder.Any(q => q.tags.Contains(tag)))
                {
                    return false;
                }
            }
            if (leaderMustBeSafe.GetValue(slate) && (faction.leader == null || faction.leader.Spawned || faction.leader.IsPrisoner))
            {
                return false;
            }
            Thing value2 = mustBeHostileToFactionOf.GetValue(slate);
            if (value2 != null && value2.Faction != null && (value2.Faction == faction || !faction.HostileTo(value2.Faction)))
            {
                return false;
            }
            return true;
        }

        private bool PeaceTalksExist(Faction faction)
        {
            List<PeaceTalks> peaceTalks = Find.WorldObjects.PeaceTalks;
            for (int i = 0; i < peaceTalks.Count; i++)
            {
                if (peaceTalks[i].Faction == faction)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
