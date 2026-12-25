using System;
using System.Collections.Generic;
using System.Linq;
using QING_Traits.Utilities;
using QING_Traits.CacheSystem;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{

    /// <summary>检查攻击条件、阵营与目标免疫规则。</summary>
    public partial class CompTraitAttackEffect
    {
        /// <summary>
        /// 基础过滤条件检查（两个模式共享）
        /// 检查：近战/远程限制、敌对过滤、种族限制、体型限制、文化过滤器
        /// </summary>
        private bool PassesBasicFilters(Pawn target, Pawn instigator, HediffEffectConfig config, bool isMeleeAttack)
        {
            if (config.meleeOnly && !isMeleeAttack) return false;
            if (config.rangedOnly && isMeleeAttack) return false;

            if (config.enemiesOnly && !this.IsEnemy(target, instigator)) return false;

            if (config.targetRaceDefs != null && config.targetRaceDefs.Count > 0)
            {
                if (!config.targetRaceDefs.Contains(target.def.defName)) return false;
            }

            if (config.targetBodySize.HasValue)
            {
                if (Math.Abs(target.BodySize - config.targetBodySize.Value) > 0.1f) return false;
            }

            // 文化过滤器
            if (config.ideoFilter != IdeoFilterMode.None)
            {
                if (target.ideo == null || target.ideo.Ideo == null ||
                    instigator.ideo == null || instigator.ideo.Ideo == null)
                    return false;

                bool sameIdeo = target.ideo.Ideo == instigator.ideo.Ideo;
                if (config.ideoFilter == IdeoFilterMode.Different && sameIdeo) return false;
                if (config.ideoFilter == IdeoFilterMode.Same && !sameIdeo) return false;
            }

            return true;
        }

        /// <summary>
        /// 判断是否应该施加效果（传统模式使用）
        /// </summary>
        /// <param name="target">目标Pawn</param>
        /// <param name="instigator">攻击者</param>
        /// <param name="config">效果配置</param>
        /// <param name="isMeleeAttack">是否为近战攻击</param>
        /// <returns>是否应该施加</returns>
        private bool ShouldApplyEffect(Pawn target, Pawn instigator, HediffEffectConfig config, bool isMeleeAttack)
        {
            // 基础过滤已由 PassesBasicFilters 处理

            if (config.ignoreExisting)
            {
                HediffDef hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(config.hediffDefName);
                if (hediffDef != null && target.health.hediffSet.HasHediff(hediffDef))
                {
                    return false;
                }
            }

            // 使用全局静态冷却（解决实例不持久的问题）
            string effectKey = config.hediffDefName ?? "effect";
            if (!CheckCooldown(instigator.thingIDNumber, target.thingIDNumber, effectKey, config.cooldownTicks))
            {
                return false;
            }

            // 使用联机兼容的确定性概率判断，确保联机同步
            if (MPSafeRandom.Value(target, "AttackEffectChance") > config.chance)
            {
                return false;
            }

            HediffDef hediffDef2 = DefDatabase<HediffDef>.GetNamedSilentFail(config.hediffDefName);
            if (hediffDef2 != null && !this.CheckImmunity(target, hediffDef2, config))
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// 检查目标是否对指定Hediff免疫
        /// </summary>
        /// <param name="target">目标Pawn</param>
        /// <param name="hediffDef">Hediff定义</param>
        /// <param name="config">效果配置</param>
        /// <returns>true表示可以施加，false表示免疫应跳过</returns>
        private bool CheckImmunity(Pawn target, HediffDef hediffDef, HediffEffectConfig config)
        {
            if (config.isDisease)
            {
                if (this.IsImmuneToDisease(target, hediffDef))
                {
                    return false;
                }
                return true;
            }

            if (config.skipMechanoid && target.RaceProps.IsMechanoid)
            {
                return false;
            }

            if (config.checkImmunity)
            {
                if (this.IsImmuneToHediff(target, hediffDef))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// 检查目标是否对疾病免疫
        /// 综合检查所有免疫来源
        /// </summary>
        /// <param name="target">目标Pawn</param>
        /// <param name="hediffDef">疾病Hediff定义</param>
        /// <returns>是否免疫</returns>
        private bool IsImmuneToDisease(Pawn target, HediffDef hediffDef)
        {
            if (target.RaceProps.IsMechanoid)
            {
                return true;
            }

            if (target.RaceProps.IsFlesh && target.def.race != null && target.def.race.isImmuneToInfections)
            {
                return true;
            }

            if (this.CheckGeneImmunity(target, hediffDef))
            {
                return true;
            }

            if (this.CheckHediffImmunity(target, hediffDef))
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// 检查目标是否对Hediff免疫（通用检查）
        /// </summary>
        /// <param name="target">目标Pawn</param>
        /// <param name="hediffDef">Hediff定义</param>
        /// <returns>是否免疫</returns>
        private bool IsImmuneToHediff(Pawn target, HediffDef hediffDef)
        {
            if (this.CheckGeneImmunity(target, hediffDef))
            {
                return true;
            }

            if (this.CheckHediffImmunity(target, hediffDef))
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// 检查基因免疫
        /// 检查目标是否拥有提供免疫的基因（如PerfectImmunity）
        /// </summary>
        /// <param name="target">目标Pawn</param>
        /// <param name="hediffDef">Hediff定义</param>
        /// <returns>是否免疫</returns>
        private bool CheckGeneImmunity(Pawn target, HediffDef hediffDef)
        {
            if (!ModDetectionUtility.IsBiotechActive || target.genes == null)
            {
                return false;
            }

            foreach (Gene gene in target.genes.GenesListForReading)
            {
                if (gene.Active && gene.def.makeImmuneTo != null)
                {
                    if (gene.def.makeImmuneTo.Contains(hediffDef))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// 检查Hediff免疫
        /// 检查目标是否拥有提供免疫的Hediff（如药物、仿生器官）
        /// </summary>
        /// <param name="target">目标Pawn</param>
        /// <param name="hediffDef">要检查的Hediff定义</param>
        /// <returns>是否免疫</returns>
        private bool CheckHediffImmunity(Pawn target, HediffDef hediffDef)
        {
            if (target.health?.hediffSet == null)
            {
                return false;
            }

            foreach (Hediff existingHediff in target.health.hediffSet.hediffs)
            {
                if (existingHediff.def.stages != null)
                {
                    int currentStageIndex = existingHediff.CurStageIndex;
                    if (currentStageIndex >= 0 && currentStageIndex < existingHediff.def.stages.Count)
                    {
                        HediffStage currentStage = existingHediff.def.stages[currentStageIndex];
                        if (currentStage.makeImmuneTo != null && currentStage.makeImmuneTo.Contains(hediffDef))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// 判断两个Pawn是否为敌对关系
        /// </summary>
        /// <param name="target">目标</param>
        /// <param name="instigator">攻击者</param>
        /// <returns>是否为敌对关系</returns>
        private bool IsEnemy(Pawn target, Pawn instigator)
        {
            if (target.Faction == null || instigator.Faction == null)
            {
                return true;
            }
            return target.Faction.HostileTo(instigator.Faction);
        }
    }
}
