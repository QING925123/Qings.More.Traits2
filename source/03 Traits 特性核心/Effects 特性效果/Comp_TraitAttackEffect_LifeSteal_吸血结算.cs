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

    /// <summary>计算吸血量，处理治疗、血原质恢复和特效。</summary>
    public partial class CompTraitAttackEffect
    {
        /// <summary>
        /// 吸血效果：造成伤害后回复自身生命值
        ///
        /// 支持三种吸血模式：
        /// 1. DamagePercent - 按造成伤害百分比吸血
        /// 2. FlatAmount - 固定量回复
        /// 3. Mixed - 混合模式（基础量 + 伤害百分比）
        ///
        /// 额外功能：
        /// - 单次吸血上限
        /// - 血原质恢复（仅血族，需Biotech DLC）
        /// - 满血/无伤口时不吸血（避免浪费）
        /// </summary>
        /// <param name="target">攻击目标</param>
        /// <param name="instigator">攻击者（吸血回复的对象）</param>
        /// <param name="config">效果配置</param>
        /// <param name="damageAmount">实际造成的伤害量</param>
        /// <returns>是否成功回复了生命值</returns>
        private bool TryLifeSteal(Pawn target, Pawn instigator, HediffEffectConfig config, float damageAmount)
        {
            // ========== 基础防御性检查 ==========
            if (instigator == null || instigator.Dead || instigator.health?.hediffSet == null)
            {
                return false;
            }

            if (target == null || target.Dead)
            {
                return false;
            }

            // ========== 血族限制检查 ==========
            if (config.lifeStealRequireHemogenic)
            {
                // 检查 Biotech DLC
                if (!ModLister.BiotechInstalled)
                {
                    return false;
                }

                // 检查是否有 Hemogenic 基因
                if (instigator.genes == null || !instigator.genes.HasActiveGene(GeneDefOf.Hemogenic))
                {
                    return false;
                }
            }

            // ========== 计算吸血量 ==========
            float healAmount = 0f;

            switch (config.lifeStealMode)
            {
                case LifeStealMode.DamagePercent:
                    // 按伤害百分比吸血
                    if (damageAmount <= 0f)
                    {
                        return false;
                    }
                    healAmount = damageAmount * config.lifeStealDamagePercent;
                    break;

                case LifeStealMode.FlatAmount:
                    // 固定量回复
                    healAmount = config.lifeStealFlatAmount;
                    break;

                case LifeStealMode.Mixed:
                    // 混合模式：基础量 + 伤害百分比
                    healAmount = config.lifeStealFlatAmount;
                    if (damageAmount > 0f)
                    {
                        healAmount += damageAmount * config.lifeStealDamagePercent;
                    }
                    break;
            }

            // 吸血量不能为负或零
            if (healAmount <= 0f)
            {
                return false;
            }

            // 应用单次吸血上限
            if (config.lifeStealMaxPerHit > 0f && healAmount > config.lifeStealMaxPerHit)
            {
                healAmount = config.lifeStealMaxPerHit;
            }

            // ========== 检查是否有可愈合的伤口（满血不吸血） ==========
            List<Hediff_Injury> healableInjuries = [];
            instigator.health.hediffSet.GetHediffs<Hediff_Injury>(
                ref healableInjuries,
                x => x.CanHealNaturally() || x.CanHealFromTending()
            );

            // 没有可愈合的伤口，满血状态不吸血
            if (healableInjuries.Count == 0)
            {
                return false;
            }

            // ========== 执行治疗 ==========
            bool healed = false;
            float remainingHeal = healAmount;

            // 随机选择一个伤口开始治疗（优先治疗随机伤口，模拟"吸血优先愈合某处"）
            // 联机兼容：替换 RandomElement，用施血者作为种子
            Hediff_Injury selectedInjury = MPSafeRandom.SelectFromList(healableInjuries, instigator, "LifeStealInjuryPick");
            if (selectedInjury != null)
            {
                float beforeSeverity = selectedInjury.Severity;
                selectedInjury.Heal(remainingHeal);
                float actualHealed = beforeSeverity - selectedInjury.Severity;

                if (actualHealed > 0f)
                {
                    healed = true;
                    remainingHeal -= actualHealed;
                }
            }

            // 如果还有剩余治疗量且有多个伤口，继续治疗其他伤口
            if (remainingHeal > 0.01f && healableInjuries.Count > 1)
            {
                foreach (Hediff_Injury injury in healableInjuries)
                {
                    if (injury == selectedInjury)
                    {
                        continue;
                    }

                    if (injury.Severity <= 0f)
                    {
                        continue;
                    }

                    float beforeSeverity = injury.Severity;
                    injury.Heal(remainingHeal);
                    float actualHealed = beforeSeverity - injury.Severity;

                    if (actualHealed > 0f)
                    {
                        healed = true;
                        remainingHeal -= actualHealed;
                    }

                    if (remainingHeal <= 0.01f)
                    {
                        break;
                    }
                }
            }

            // ========== 血原质恢复（可选） ==========
            // 注意：血原质恢复与生命值吸血独立判断
            // 即使攻击者满血（healed=false），只要攻击造成了伤害且有血族基因，就应该加血清
            if (damageAmount > 0f && ModLister.BiotechInstalled)
            {
                // 仅对有 Hemogenic 基因的血族生效
                if (instigator.genes != null && instigator.genes.HasActiveGene(GeneDefOf.Hemogenic))
                {
                    float totalHemogenGain = 0f;

                    // 百分比方式：吸血量 × 百分比（再除以100，因为 Hemogen 内部是 0-1 范围，配置值是 UI 点数百分比）
                    // 例：伤害 20 × percent 0.3 = 6（UI点数）→ 内部 0.06
                    if (config.lifeStealHemogenPercent > 0f)
                    {
                        totalHemogenGain += damageAmount * config.lifeStealHemogenPercent * 0.01f;
                    }

                    // 固定量方式：每次固定回复（配置值为 UI 显示点数，除以 100 转为内部 0-1 值）
                    // 例：lifeStealHemogenFlatAmount = 1 → UI 显示加 1 点 → 内部加 0.01
                    if (config.lifeStealHemogenFlatAmount > 0f)
                    {
                        totalHemogenGain += config.lifeStealHemogenFlatAmount * 0.01f;
                    }

                    if (totalHemogenGain > 0f)
                    {
                        // 使用原版 GeneUtility.OffsetHemogen 增加血原质
                        GeneUtility.OffsetHemogen(instigator, totalHemogenGain);
                    }
                }
            }

            // ========== 视觉特效 ==========
            if (healed && instigator.Spawned)
            {
                // 治疗十字特效
                FleckMaker.ThrowMetaIcon(instigator.Position, instigator.Map, FleckDefOf.HealingCross);
            }

            return healed;
        }
    }
}
