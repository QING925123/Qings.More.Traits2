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

    /// <summary>结算命中阈值和阈值伤害。</summary>
    public partial class CompTraitAttackEffect
    {
        #region 阈值触发逻辑

        /// <summary>
        /// 阈值触发模式的核心逻辑
        /// 1. 检查冷却
        /// 2. 递增计数器
        /// 3. 达到阈值时触发效果（伤害 + Hediff + 消息）
        /// 4. 根据配置决定是否重置计数器
        /// </summary>
        private bool TryTriggerThresholdEffect(Pawn target, Pawn instigator, HediffEffectConfig config)
        {
            string effectKey = config.hediffDefName ?? "threshold";
            int attackerId = instigator.thingIDNumber;
            int targetId = target.thingIDNumber;

            // 检查冷却
            if (!CheckCooldown(attackerId, targetId, effectKey, config.cooldownTicks))
            {
                return false;
            }

            // 概率检查：是否计入本次命中
            if (MPSafeRandom.Value(target, "AttackEffectChance") > config.chance)
            {
                return false;
            }

            // 递增计数器
            int currentCount = GetAndIncrementHitCounter(attackerId, targetId, effectKey);

            // 未达到阈值：仅计数，不触发效果
            if (currentCount < config.hitCountThreshold)
            {
                return false;
            }

            // ===== 达到阈值！触发效果 =====

            // 1. 施加Hediff效果（如果有配置）
            if (!string.IsNullOrEmpty(config.hediffDefName))
            {
                ApplyHediffEffect(target, instigator, config);
            }

            // 2. 造成直接伤害（如落雷）
            if (config.triggerDamage > 0f)
            {
                DealThresholdDamage(target, instigator, config);
            }

            // 3. 发送消息
            if (!string.IsNullOrEmpty(config.triggerMessageKey))
            {
                Messages.Message(
                    config.triggerMessageKey.Translate(
                        instigator.Named("PAWN"),
                        target.Named("TARGET"),
                        config.hitCountThreshold.Named("COUNT")
                    ),
                    target,
                    MessageTypeDefOf.ThreatBig
                );
            }

            // 4. 重置计数器
            if (config.resetHitCounter)
            {
                ResetHitCounter(attackerId, targetId, effectKey);
            }

            return true;
        }

        /// <summary>
        /// 对目标造成阈值触发伤害（支持AoE），附带可配置的视觉特效
        /// 视觉特效类型由 XML 中的 triggerFleckDef / triggerSparks / triggerSmoke 控制
        /// </summary>
        private void DealThresholdDamage(Pawn target, Pawn instigator, HediffEffectConfig config)
        {
            if (target.Map == null) return;

            DamageDef damageDef = DefDatabase<DamageDef>.GetNamedSilentFail(config.triggerDamageDef)
                ?? DamageDefOf.Bomb;

            if (config.triggerExplosionRadius > 0f)
            {
                // AoE爆炸伤害（GenExplosion自带爆炸动画和音效）
                GenExplosion.DoExplosion(
                    target.Position,
                    target.Map,
                    config.triggerExplosionRadius,
                    damageDef,
                    instigator,
                    Mathf.RoundToInt(config.triggerDamage),
                    armorPenetration: 1f);
            }
            else
            {
                // 单体直接伤害
                target.TakeDamage(new DamageInfo(
                    damageDef,
                    config.triggerDamage,
                    armorPenetration: 1f,
                    angle: -1f,
                    instigator: instigator
                ));
            }

            // ===== 视觉特效（不分单体/AoE，统一在目标位置播放） =====
            // 1. 真正的"从天而降"闪电（带光束+闪光+音效）
            if (config.triggerLightningStrike && target.Map != null)
            {
                target.Map.weatherManager.eventHandler.AddEvent(
                    new WeatherEvent_LightningStrike(target.Map, target.Position));
            }

            // 2. 静态Fleck特效（如闪光/爆炸云/气浪）
            if (!string.IsNullOrEmpty(config.triggerFleckDef))
            {
                FleckDef fleck = DefDatabase<FleckDef>.GetNamedSilentFail(config.triggerFleckDef);
                if (fleck != null)
                {
                    FleckMaker.Static(target.Position, target.Map, fleck, config.triggerFleckScale);
                }
            }

            // 2. 火花四溅
            if (config.triggerSparks)
            {
                FleckMaker.ThrowMicroSparks(target.Position.ToVector3(), target.Map);
            }

            // 3. 烟雾效果
            if (config.triggerSmoke)
            {
                float smokeRadius = config.triggerExplosionRadius > 0f
                    ? config.triggerExplosionRadius
                    : 2.5f;
                FleckMaker.ThrowSmoke(target.Position.ToVector3(), target.Map, smokeRadius);
            }
        }

        #endregion
    }
}
