using RimWorld;
using System.Collections.Generic;
using System.Linq;
using Verse;
using QING_Traits;

namespace QING_Storytellers
{
    /// <summary>
    /// 青茗特殊商队事件Worker
    /// 特殊商队必定携带至少一个提取剂或移除剂，并发送特殊信件
    /// </summary>
    public class IncidentWorker_SpecialCaravan : IncidentWorker_TraderCaravanArrival
    {
        protected override bool TryResolveParmsGeneral(IncidentParms parms)
        {
            Map map = parms.target as Map;
            if (map == null)
                return false;

            bool baseResult = base.TryResolveParmsGeneral(parms);
            if (!baseResult)
                return false;

            TraderKindDef specialTraderKind = DefDatabase<TraderKindDef>.GetNamedSilentFail("QING_SpecialCaravanTrader");
            if (specialTraderKind == null)
                return false;

            parms.traderKind = specialTraderKind;

            return true;
        }

        protected override bool CanFireNowSub(IncidentParms parms)
        {
            Map map = parms.target as Map;
            if (map == null)
                return false;

            return map.mapPawns.FreeColonistsSpawned.Any();
        }

        protected override float TraderKindCommonality(TraderKindDef traderKind, Map map, Faction faction)
        {
            return traderKind.CalculatedCommonality;
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            // 检查设置中是否启用此事件（学习自 VEE：事件开关必须真正生效）
            if (!Qing_Mod.Settings.IsEventEnabled("QING_Incident_SpecialCaravan"))
            {
                return true;
            }

            Map map = parms.target as Map;
            if (map == null)
                return false;

            bool success = base.TryExecuteWorker(parms);
            if (!success)
                return false;

            SendSpecialCaravanLetter(map, parms.faction);

            return true;
        }

        /// <summary>
        /// 发送特殊商队信件
        /// </summary>
        private void SendSpecialCaravanLetter(Map map, Faction faction)
        {
            string caravanName = faction.Name;
            string letterLabel = "QING_Letter_SpecialCaravan_Label".Translate();
            string letterText = "QING_Letter_SpecialCaravan_Text".Translate(caravanName);
            
            Find.LetterStack.ReceiveLetter(
                letterLabel,
                letterText,
                LetterDefOf.PositiveEvent,
                new LookTargets(map.mapPawns.AllPawnsSpawned.FirstOrDefault(p => p.Faction == faction))
            );
        }
    }
}
