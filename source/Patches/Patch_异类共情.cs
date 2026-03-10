using HarmonyLib;
using RimWorld;
using Verse;
using System;
using System.Collections.Generic;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 异类共情特性补丁
    /// 当威胁事件发生时，拥有异类共情特性的殖民者会获得心情加成和懒惰健康状态
    /// </summary>
    [HarmonyPatch(typeof(IncidentWorker), nameof(IncidentWorker.TryExecute))]
    public static class Patch_异类共情
    {
        private static HashSet<IncidentDef> _threatIncidents;
        private static bool _defsInitialized = false;
        private static TraitDef _traitDef;
        private static ThoughtDef _thoughtDef;
        private static HediffDef _hediffDef;

        /// <summary>
        /// 事件执行后置补丁
        /// </summary>
        [HarmonyPostfix]
        public static void Postfix(IncidentWorker __instance, IncidentParms parms, ref bool __result)
        {
            try
            {
                // 快速失败
                if (!__result ||
                    parms.target is not Map map ||
                    !IsThreatIncident(__instance.def))
                {
                    return;
                }

                // 延迟初始化Def引用
                if (!_defsInitialized)
                {
                    InitializeDefs();
                }

                // 如果任何必要的Def不存在，提前返回
                if (_traitDef == null || _thoughtDef == null || _hediffDef == null)
                {
                    return;
                }

                // 处理所有符合条件的殖民者
                ProcessColonists(map);
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_Traits] 异类共情特性补丁错误: {ex}");
            }
        }

        /// <summary>
        /// 初始化Def引用
        /// </summary>
        private static void InitializeDefs()
        {
            _traitDef = QING_TraitsDefOf.QING_YLGQ;
            _thoughtDef = QING_TraitsDefOf.QING_T_YLGQ_ThreatExcitement;
            _hediffDef = QING_TraitsDefOf.QING_H_YLGQ_Sloth;
            _defsInitialized = true;
        }

        /// <summary>
        /// 处理地图上的所有殖民者
        /// </summary>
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

        /// <summary>
        /// 应用效果到殖民者
        /// </summary>
        private static void ApplyEffects(Pawn pawn)
        {
            // 添加心情
            pawn.needs?.mood?.thoughts?.memories?.TryGainMemory(_thoughtDef);

            // 添加或更新健康状态
            HealthUtility.AdjustSeverity(pawn, _hediffDef, 1.0f);
        }

        /// <summary>
        /// 检查是否为威胁事件
        /// </summary>
        private static bool IsThreatIncident(IncidentDef def)
        {
            if (def == null) return false;

            // 检查分类
            if (def.category == IncidentCategoryDefOf.ThreatBig ||
                def.category == IncidentCategoryDefOf.ThreatSmall)
            {
                return true;
            }

            // 检查特定事件
            return IsSpecificThreatIncident(def);
        }

        /// <summary>
        /// 检查是否为特定威胁事件
        /// </summary>
        private static bool IsSpecificThreatIncident(IncidentDef def)
        {
            // 延迟初始化威胁事件集合
            if (_threatIncidents == null)
            {
                _threatIncidents =
                [
                    IncidentDefOf.RaidEnemy,
                    IncidentDefOf.MechCluster,
                    IncidentDefOf.Infestation
                ];

                // 可以添加MOD兼容性检查
                AddModSpecificThreats();
            }

            return _threatIncidents.Contains(def);
        }

        /// <summary>
        /// 为其他MOD添加威胁事件兼容
        /// </summary>
        private static void AddModSpecificThreats()
        {
            // 例如：if (ModLister.HasActiveModWithName("Vanilla Expanded")) { ... }
        }
    }
}
