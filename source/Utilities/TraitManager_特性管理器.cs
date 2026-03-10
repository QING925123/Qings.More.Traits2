using RimWorld;
using Verse;
using System.Collections.Generic;
using System.Linq;

namespace QING_Traits
{
    /// <summary>
    /// 特性管理器 - 监控殖民地中特性的存在状态
    /// 用于优化补丁性能，在没有对应特性时禁用相关补丁
    /// </summary>
    public static class TraitManager
    {
        /// <summary>
        /// 检查间隔（游戏刻）
        /// </summary>
        private const int CHECK_INTERVAL_TICKS = 600; // 10秒

        /// <summary>
        /// 上次检查的游戏刻
        /// </summary>
        private static int lastCheckTick = -1;

        /// <summary>
        /// 技术融合特性是否存在于任何殖民者
        /// </summary>
        private static bool hasTechnicalFusionTrait = false;

        /// <summary>
        /// 机械师网络状态是否存在于任何殖民者
        /// </summary>
        private static bool hasMechanistNetworkResonance = false;

        /// <summary>
        /// 热络特性是否存在于任何殖民者
        /// </summary>
        private static bool hasReLuoTrait = false;

        /// <summary>
        /// 检查是否有殖民者拥有技术融合特性
        /// </summary>
        /// <returns>是否存在技术融合特性</returns>
        public static bool HasTechnicalFusionTrait()
        {
            UpdateTraitStatus();
            return hasTechnicalFusionTrait;
        }

        /// <summary>
        /// 检查是否有殖民者拥有机械师网络状态
        /// </summary>
        /// <returns>是否存在机械师网络状态</returns>
        public static bool HasMechanistNetworkResonance()
        {
            UpdateTraitStatus();
            return hasMechanistNetworkResonance;
        }

        /// <summary>
        /// 检查是否有殖民者拥有热络特性
        /// </summary>
        /// <returns>是否存在热络特性</returns>
        public static bool HasReLuoTrait()
        {
            UpdateTraitStatus();
            return hasReLuoTrait;
        }

        /// <summary>
        /// 通用方法：检查是否有殖民者拥有指定的特性
        /// </summary>
        /// <param name="traitDefName">特性的defName</param>
        /// <returns>是否存在指定特性</returns>
        public static bool HasTraitInColony(string traitDefName)
        {
            // 特殊处理已知特性
            return traitDefName switch
            {
                "QING_JSRH" => HasTechnicalFusionTrait(),
                "QING_RL" => HasReLuoTrait(),
                _ => CheckTraitInColony(traitDefName),// 对于其他特性，直接检查
            };
        }

        /// <summary>
        /// 直接检查殖民地中是否有任何殖民者拥有指定特性
        /// </summary>
        /// <param name="traitDefName">特性的defName</param>
        /// <returns>是否存在指定特性</returns>
        private static bool CheckTraitInColony(string traitDefName)
        {
            foreach (Map map in Find.Maps)
            {
                if (!map.IsPlayerHome)
                    continue;

                foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned)
                {
                    if (pawn?.story?.traits != null &&
                        pawn.story.traits.HasTrait(TraitDef.Named(traitDefName)))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// 更新特性状态
        /// </summary>
        private static void UpdateTraitStatus()
        {
            // 检查是否需要更新（每CHECK_INTERVAL_TICKS刻更新一次）
            if (GenTicks.TicksGame < lastCheckTick + CHECK_INTERVAL_TICKS && lastCheckTick != -1)
            {
                return;
            }

            lastCheckTick = GenTicks.TicksGame;

            // 重置状态
            hasTechnicalFusionTrait = false;
            hasMechanistNetworkResonance = false;
            hasReLuoTrait = false;

            // 检查所有殖民地中的殖民者
            foreach (Map map in Find.Maps)
            {
                if (!map.IsPlayerHome)
                    continue;

                foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned)
                {
                    // 检查技术融合特性
                    if (pawn?.story?.traits != null &&
                        pawn.story.traits.HasTrait(TraitDef.Named("QING_JSRH")))
                    {
                        hasTechnicalFusionTrait = true;
                    }

                    // 检查机械师网络状态
                    if (pawn?.health?.hediffSet != null &&
                        pawn.health.hediffSet.GetFirstHediffOfDef(HediffDef.Named("QING_MechanistNetworkResonance")) != null)
                    {
                        hasMechanistNetworkResonance = true;
                    }

                    // 检查热络特性
                    if (pawn?.story?.traits != null &&
                        pawn.story.traits.HasTrait(TraitDef.Named("QING_RL")))
                    {
                        hasReLuoTrait = true;
                    }

                    // 如果已经找到所有特性，提前退出
                    if (hasTechnicalFusionTrait && hasMechanistNetworkResonance && hasReLuoTrait)
                    {
                        return;
                    }
                }
            }
        }
    }
}

