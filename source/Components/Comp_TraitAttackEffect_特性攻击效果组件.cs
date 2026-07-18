using System;
using System.Collections.Generic;
using System.Linq;
using QING_Traits.Utilities;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 通用特性攻击效果处理器
    /// 用于特性在攻击时对目标施加Hediff效果
    /// </summary>
    /// <remarks>
    /// 构造函数
    /// </remarks>
    /// <param name="props">配置属性</param>
    public class CompTraitAttackEffect(CompProperties_TraitAttackEffect props)
    {
        /// <summary>
        /// 每个目标的冷却时间记录
        /// Key: 目标Pawn的ThingID
        /// Value: 上次施加效果的tick
        /// </summary>
        private readonly Dictionary<int, int> targetCooldowns = [];

        /// <summary>
        /// 配置属性
        /// </summary>
        private readonly CompProperties_TraitAttackEffect props = props;

        /// <summary>
        /// 尝试对目标施加Hediff效果
        /// </summary>
        /// <param name="target">目标Pawn</param>
        /// <param name="instigator">攻击者</param>
        /// <param name="isMeleeAttack">是否为近战攻击</param>
        /// <returns>是否成功施加了至少一个效果</returns>
        public bool TryApplyEffects(Pawn target, Pawn instigator, bool isMeleeAttack)
        {
            if (target == null || instigator == null || this.props == null || target.Dead)
            {
                return false;
            }

            bool anyEffectApplied = false;

            foreach (HediffEffectConfig config in this.props.hediffEffects)
            {
                if (target.Dead)
                {
                    break;
                }

                if (this.ShouldApplyEffect(target, instigator, config, isMeleeAttack))
                {
                    if (this.ApplyHediffEffect(target, instigator, config))
                    {
                        anyEffectApplied = true;
                    }
                }
            }

            return anyEffectApplied;
        }

        /// <summary>
        /// 判断是否应该施加效果
        /// </summary>
        /// <param name="target">目标Pawn</param>
        /// <param name="instigator">攻击者</param>
        /// <param name="config">效果配置</param>
        /// <param name="isMeleeAttack">是否为近战攻击</param>
        /// <returns>是否应该施加</returns>
        private bool ShouldApplyEffect(Pawn target, Pawn instigator, HediffEffectConfig config, bool isMeleeAttack)
        {
            if (config.meleeOnly && !isMeleeAttack)
            {
                return false;
            }
            if (config.rangedOnly && isMeleeAttack)
            {
                return false;
            }

            if (config.enemiesOnly && !this.IsEnemy(target, instigator))
            {
                return false;
            }

            if (config.targetRaceDefs != null && config.targetRaceDefs.Count > 0)
            {
                if (!config.targetRaceDefs.Contains(target.def.defName))
                {
                    return false;
                }
            }

            if (config.targetBodySize.HasValue)
            {
                if (Math.Abs(target.BodySize - config.targetBodySize.Value) > 0.1f)
                {
                    return false;
                }
            }

            // === 文化过滤器 ===
            // 根据目标与攻击者的文化(Ideo)关系来过滤
            // 无文化的目标（非人类、野人等）会被自然排除
            if (config.ideoFilter != IdeoFilterMode.None)
            {
                // 目标或攻击者无文化 → 跳过
                if (target.ideo == null || target.ideo.Ideo == null ||
                    instigator.ideo == null || instigator.ideo.Ideo == null)
                {
                    return false;
                }

                bool sameIdeo = target.ideo.Ideo == instigator.ideo.Ideo;

                // Different模式：仅对异教徒生效，同信仰者跳过
                if (config.ideoFilter == IdeoFilterMode.Different && sameIdeo)
                {
                    return false;
                }
                // Same模式：仅对同信仰者生效，异教徒跳过
                if (config.ideoFilter == IdeoFilterMode.Same && !sameIdeo)
                {
                    return false;
                }
            }

            if (config.ignoreExisting)
            {
                HediffDef hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(config.hediffDefName);
                if (hediffDef != null && target.health.hediffSet.HasHediff(hediffDef))
                {
                    return false;
                }
            }

            if (config.cooldownTicks > 0)
            {
                int targetId = target.thingIDNumber;
                int currentTick = Find.TickManager.TicksGame;
                if (this.targetCooldowns.ContainsKey(targetId))
                {
                    int lastAppliedTick = this.targetCooldowns[targetId];
                    if (currentTick - lastAppliedTick < config.cooldownTicks)
                    {
                        return false;
                    }
                }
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

        /// <summary>
        /// 施加Hediff效果
        /// </summary>
        /// <param name="target">目标Pawn</param>
        /// <param name="instigator">攻击者</param>
        /// <param name="config">效果配置</param>
        /// <returns>是否成功施加</returns>
        private bool ApplyHediffEffect(Pawn target, Pawn instigator, HediffEffectConfig config)
        {
            if (target == null || target.Dead)
            {
                return false;
            }

            HediffDef hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(config.hediffDefName);
            if (hediffDef == null)
            {
                return false;
            }

            if (target.Dead)
            {
                return false;
            }

            Hediff existingHediff = target.health.hediffSet.GetFirstHediffOfDef(hediffDef);

            if (existingHediff != null)
            {
                HediffComp_AcidErosion acidComp = existingHediff.TryGetComp<HediffComp_AcidErosion>();
                if (acidComp != null)
                {
                    acidComp.UpdateDamageSource();
                    acidComp.damageInstigator = instigator;
                }
                else
                {
                    existingHediff.Severity = Math.Min(existingHediff.Severity + config.initialSeverity, existingHediff.def.maxSeverity);
                }
            }
            else
            {
                BodyPartRecord bodyPart = null;

                // 对于需要身体部位的Hediff类型（如Burn、Frostbite、BloodLoss等），必须先确定身体部位
                // 因为MakeHediff需要传入身体部位
                if (config.randomBodyPart || 
                    hediffDef.hediffClass == typeof(Hediff_Injury) || 
                    typeof(Hediff_Injury).IsAssignableFrom(hediffDef.hediffClass) ||
                    hediffDef.defName == "BloodLoss" || // 特殊处理BloodLoss
                    hediffDef.defName == "Burn" ||     // 特殊处理Burn
                    hediffDef.defName == "Frostbite")   // 特殊处理Frostbite
                {
                    bodyPart = this.GetRandomBodyPart(target);
                }

                if (target.Dead)
                {
                    return false;
                }

                // 对于Hediff_Injury类型，必须在MakeHediff时传入身体部位
                Hediff hediff = HediffMaker.MakeHediff(hediffDef, target, bodyPart);
                hediff.Severity = config.initialSeverity;

                target.health.AddHediff(hediff, bodyPart, null, null);

                HediffComp_AcidErosion acidComp = hediff.TryGetComp<HediffComp_AcidErosion>();
                if (acidComp != null)
                {
                    acidComp.UpdateDamageSource();
                    acidComp.damageInstigator = instigator;
                }
            }

            if (config.cooldownTicks > 0)
            {
                this.targetCooldowns[target.thingIDNumber] = Find.TickManager.TicksGame;
            }

            return true;
        }

        /// <summary>
        /// 获取随机身体部位
        /// 优先选择重要部位（如头部、躯干），但也可能选择其他部位
        /// </summary>
        /// <param name="target">目标Pawn</param>
        /// <returns>随机选择的身体部位</returns>
        private BodyPartRecord GetRandomBodyPart(Pawn target)
        {
            if (target == null || target.health == null || target.health.hediffSet == null)
            {
                return null;
            }

            List<BodyPartRecord> availableParts = [.. target.health.hediffSet.GetNotMissingParts()];

            if (availableParts.Count == 0)
            {
                return null;
            }

            List<BodyPartRecord> importantParts = [];
            foreach (BodyPartRecord part in availableParts)
            {
                if (part.def.tags.Contains(BodyPartTagDefOf.ConsciousnessSource) ||
                    part.def.tags.Contains(BodyPartTagDefOf.BloodPumpingSource) ||
                    part.def.tags.Contains(BodyPartTagDefOf.BreathingSource) ||
                    part.def.tags.Contains(BodyPartTagDefOf.BloodFiltrationSource) ||
                    part.def.tags.Contains(BodyPartTagDefOf.MetabolismSource))
                {
                    importantParts.Add(part);
                }
            }

            // 使用联机兼容的确定性随机数，确保联机同步
            if (importantParts.Count > 0 && MPSafeRandom.Value(target, "ImportantPartSelect") < 0.7f)
            {
                return importantParts.RandomElement();
            }

            return availableParts.RandomElement();
        }
    }
}
