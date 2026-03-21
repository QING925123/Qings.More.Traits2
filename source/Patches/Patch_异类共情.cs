using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 异类共情特性补丁
    /// 当威胁事件发生时，拥有异类共情特性的殖民者会获得心情加成和懒惰健康状态
    /// </summary>
    [StaticConstructorOnStartup]
    public static class Patch_异类共情
    {
        private static HashSet<IncidentDef> _threatIncidents;
        private static bool _defsInitialized = false;
        private static TraitDef _traitDef;
        private static ThoughtDef _thoughtDef;
        private static HediffDef _hediffDef;

        static Patch_异类共情()
        {
            Qing_PatchManager.Qing_EventSystem.OnIncidentExecuted += OnIncidentExecuted;
        }

        private static void OnIncidentExecuted(IncidentWorker worker, IncidentParms parms, bool success)
        {
            try
            {
                if (!success)
                {
                    return;
                }

                if (parms.target is not Map map)
                {
                    return;
                }

                if (!IsThreatIncident(worker.def))
                {
                    return;
                }

                if (!_defsInitialized)
                {
                    InitializeDefs();
                }

                if (_traitDef == null || _thoughtDef == null || _hediffDef == null)
                {
                    return;
                }

                ProcessColonists(map);
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_Traits] 异类共情特性补丁错误: {ex}");
            }
        }

        private static void InitializeDefs()
        {
            _traitDef = QING_TraitsDefOf.QING_YLGQ;
            _thoughtDef = QING_TraitsDefOf.QING_T_YLGQ_ThreatExcitement;
            _hediffDef = QING_TraitsDefOf.QING_H_YLGQ_Sloth;
            _defsInitialized = true;
        }

        private static void ProcessColonists(Map map)
        {
            var colonists = map.mapPawns.FreeColonists;
            for (int i = 0; i < colonists.Count; i++)
            {
                var pawn = colonists[i];
                if (pawn?.story?.traits?.HasTrait(_traitDef) == true)
                {
                    ApplyEffects(pawn);
                }
            }
        }

        private static void ApplyEffects(Pawn pawn)
        {
            pawn.needs?.mood?.thoughts?.memories?.TryGainMemory(_thoughtDef);
            HealthUtility.AdjustSeverity(pawn, _hediffDef, 1.0f);
        }

        private static bool IsThreatIncident(IncidentDef def)
        {
            if (def == null)
            {
                return false;
            }

            if (def.category == IncidentCategoryDefOf.ThreatBig || def.category == IncidentCategoryDefOf.ThreatSmall)
            {
                return true;
            }

            return IsSpecificThreatIncident(def);
        }

        private static bool IsSpecificThreatIncident(IncidentDef def)
        {
            if (_threatIncidents == null)
            {
                _threatIncidents =
                [
                    IncidentDefOf.RaidEnemy,
                    IncidentDefOf.MechCluster,
                    IncidentDefOf.Infestation
                ];

                AddModSpecificThreats();
            }

            return _threatIncidents.Contains(def);
        }

        private static void AddModSpecificThreats()
        {
        }
    }
}
