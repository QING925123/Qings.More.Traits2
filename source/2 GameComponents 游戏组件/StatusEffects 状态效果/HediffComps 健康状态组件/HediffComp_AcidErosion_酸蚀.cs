using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 酸蚀状态的组件类
    /// 处理酸蚀状态的核心逻辑，包括伤害计算、护甲破坏和死亡判定
    /// </summary>
    public class HediffComp_AcidErosion : HediffComp
    {
        /// <summary>
        /// 计时器，用于控制伤害施加频率
        /// 每60个tick（约1秒）施加一次伤害
        /// </summary>
        private int tickCounter;

        /// <summary>
        /// 每秒增加的严重程度值
        /// 从XML配置中读取
        /// </summary>
        public float severityPerSecond;

        /// <summary>
        /// 伤害发起者
        /// 记录是谁施加了酸蚀效果
        /// </summary>
        public Pawn damageInstigator;

        /// <summary>
        /// 上次受到伤害的时间（tick）
        /// 用于判断是否还在持续受到攻击
        /// </summary>
        private int lastDamageTick;

        /// <summary>
        /// 酸蚀自然消退的每秒严重程度降低值
        /// 从XML配置中读取，默认为每秒降低0.01（约100秒完全消退）
        /// </summary>
        private float severityDecayPerSecond;

        /// <summary>
        /// 开始自然消退前的延迟时间（ticks）
        /// 从XML配置中读取，默认为300（5秒）
        /// </summary>
        private int decayStartDelayTicks;

        /// <summary>
        /// 是否正在执行死亡逻辑
        /// 防止在死亡过程中重复调用
        /// </summary>
        private bool isExecutingKill = false;

        /// <summary>
        /// 组件创建后的初始化
        /// 读取配置参数并初始化计时器
        /// </summary>
        public override void CompPostMake()
        {
            base.CompPostMake();
            HediffCompProperties_AcidErosion props = (HediffCompProperties_AcidErosion)this.props;
            this.severityPerSecond = props.severityPerSecond;
            this.severityDecayPerSecond = props.severityDecayPerSecond;
            this.decayStartDelayTicks = props.decayStartDelayTicks;
            this.tickCounter = 59;
            this.lastDamageTick = Find.TickManager.TicksGame;
        }

        /// <summary>
        /// 获取酸蚀伤害类型
        /// 动态获取，确保Def已加载
        /// </summary>
        private DamageDef GetAcidDamageDef()
        {
            DamageDef damageDef = DefDatabase<DamageDef>.GetNamedSilentFail("QING_AcidDamage") ?? DamageDefOf.Burn;
            return damageDef;
        }

        /// <summary>
        /// 每个tick执行一次
        /// 增加严重程度，并在严重程度达到最大时执行死亡逻辑
        /// 如果没有持续受到攻击，则慢慢降低严重程度
        /// </summary>
        /// <param name="severityAdjustment">严重程度调整值</param>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            // 如果Pawn已经死亡或正在执行死亡逻辑，直接返回
            if (this.parent.pawn.Dead || this.isExecutingKill)
            {
                return;
            }

            int currentTick = Find.TickManager.TicksGame;
            int ticksSinceLastDamage = currentTick - this.lastDamageTick;

            // 如果距离上次受到伤害超过配置的延迟时间，则开始自然消退
            if (ticksSinceLastDamage > this.decayStartDelayTicks)
            {
                // 如果配置了消退速度，则进行自然消退
                if (this.severityDecayPerSecond > 0f)
                {
                    // 自然消退：每秒降低严重程度
                    float decayAmount = this.severityDecayPerSecond / 60f;
                    severityAdjustment -= decayAmount;

                    // 如果严重程度降到0或以下，移除酸蚀状态
                    if (this.parent.Severity <= 0f)
                    {
                        this.parent.pawn.health.RemoveHediff(this.parent);
                        return;
                    }
                }
            }
            else
            {
                // 持续受到攻击：增加严重程度
                float num = this.severityPerSecond / 60f;
                severityAdjustment += num;
            }

            float num2 = this.parent.Severity + severityAdjustment;
            num2 = Mathf.Clamp(num2, 0f, 1f);

            if (num2 >= 1f)
            {
                // 标记正在执行死亡逻辑，防止重复调用
                this.isExecutingKill = true;
                this.parent.Severity = 1f;
                this.ExecuteCleanKill();
            }
            else
            {
                int num3 = this.tickCounter + 1;
                this.tickCounter = num3;
                if (num3 >= 60)
                {
                    this.tickCounter = 0;
                    this.ApplyDamage();
                }

                // 每30秒检查一次组织损伤（使用配置的间隔时间）
                if (num3 % this.Props.tissueDamageCheckInterval == 0)
                {
                    this.CheckTissueDamage();
                }
            }
        }

        /// <summary>
        /// 更新伤害来源的时间戳
        /// 当受到新的酸蚀伤害时调用此方法
        /// </summary>
        public void UpdateDamageSource()
        {
            this.lastDamageTick = Find.TickManager.TicksGame;
        }

        /// <summary>
        /// 执行清理死亡逻辑
        /// 当严重程度达到最大时，强制目标死亡
        /// </summary>
        private void ExecuteCleanKill()
        {
            Pawn pawn = this.parent.pawn;
            
            // 多重检查确保不会重复执行死亡逻辑
            if (pawn == null || pawn.Dead || !pawn.Spawned)
            {
                return;
            }

            try
            {
                // 先移除酸蚀Hediff，避免在死亡过程中触发额外的CompPostTick
                Hediff acidHediff = this.parent;
                pawn.health.RemoveHediff(acidHediff);

                // 再次检查是否已死亡（移除Hediff可能触发了其他死亡逻辑）
                if (pawn.Dead)
                {
                    return;
                }

                pawn.health.forceDowned = true;
                this.DestroyCriticalOrgan(pawn, this.damageInstigator);
                
                if (!pawn.Dead)
                {
                    // 使用酸蚀伤害类型
                    DamageDef damageDef = this.GetAcidDamageDef();
                    pawn.Kill(new DamageInfo?(new DamageInfo(damageDef, (float)Mathf.Max(pawn.MaxHitPoints * 2, 200), 0f, -1f, this.damageInstigator, null, null, DamageInfo.SourceCategory.ThingOrUnknown, null, true, true, QualityCategory.Normal, true, false)), null);
                }
                
                if (!pawn.Dead)
                {
                    this.ForceInstantDeath(pawn);
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] ExecuteCleanKill执行时发生异常: {ex}");
            }
        }

        /// <summary>
        /// 破坏关键器官
        /// 对机械体攻击核心，对生物攻击大脑或心脏
        /// </summary>
        /// <param name="pawn">目标单位</param>
        /// <param name="instigator">伤害发起者</param>
        private void DestroyCriticalOrgan(Pawn pawn, Pawn instigator)
        {
            // 检查Pawn是否已死亡
            if (pawn == null || pawn.Dead)
            {
                return;
            }

            DamageDef damageDef = this.GetAcidDamageDef();
            if (pawn.RaceProps.IsMechanoid)
            {
                BodyPartRecord bodyPartRecord = pawn.SafeGetNotMissingParts(BodyPartHeight.Undefined, BodyPartDepth.Undefined, null, null).FirstOrDefault(p => p.def.defName == "MechCore");
                if (bodyPartRecord != null)
                {
                    float amount = (float)pawn.MaxHitPoints * 2f;
                    float armorPenetration = 0f;
                    float angle = -1f;
                    BodyPartRecord hitPart = bodyPartRecord;
                    pawn.TakeDamage(new DamageInfo(damageDef, amount, armorPenetration, angle, instigator, hitPart, null, DamageInfo.SourceCategory.ThingOrUnknown, null, true, true, QualityCategory.Normal, true, false));
                    return;
                }
            }
            BodyPartRecord bodyPartRecord2 = this.GetVitalBodyPart(pawn);
            if (bodyPartRecord2 == null)
            {
                List<BodyPartRecord> list = [.. (from p in pawn.SafeGetNotMissingParts(BodyPartHeight.Undefined, BodyPartDepth.Undefined, null, null)
                                             where p.depth == BodyPartDepth.Inside
                                             select p)];
                if (!list.Any<BodyPartRecord>())
                {
                    return;
                }
                // 使用联机兼容的确定性随机选择，确保联机同步
                bodyPartRecord2 = MPSafeRandom.SelectFromList(list, this.Pawn, "AcidBodyPart1");
            }
            float amount2 = (float)pawn.MaxHitPoints * 3f;
            float armorPenetration2 = 999f;
            float angle2 = -1f;
            BodyPartRecord hitPart2 = bodyPartRecord2;
            pawn.TakeDamage(new DamageInfo(damageDef, amount2, armorPenetration2, angle2, instigator, hitPart2, null, DamageInfo.SourceCategory.ThingOrUnknown, null, true, true, QualityCategory.Normal, true, false));
        }

        /// <summary>
        /// 获取关键身体部位
        /// 优先返回大脑，其次心脏，其次肝脏
        /// </summary>
        /// <param name="pawn">目标单位</param>
        /// <returns>关键身体部位记录</returns>
        private BodyPartRecord GetVitalBodyPart(Pawn pawn)
        {
            if (pawn.RaceProps.IsMechanoid)
            {
                BodyPartRecord bodyPartRecord = pawn.RaceProps.body.AllParts.FirstOrDefault(p => p.def == BodyPartDefOf.Torso);
                if (bodyPartRecord != null)
                {
                    return bodyPartRecord;
                }
                BodyPartRecord bodyPartRecord2 = pawn.RaceProps.body.AllParts.FirstOrDefault(delegate (BodyPartRecord p)
                {
                    List<BodyPartTagDef> tags = p.def.tags;
                    return tags != null && tags.Contains(BodyPartTagDefOf.ConsciousnessSource);
                });
                if (bodyPartRecord2 != null)
                {
                    return bodyPartRecord2;
                }
                List<BodyPartRecord> source = [.. (from p in pawn.SafeGetNotMissingParts(BodyPartHeight.Undefined, BodyPartDepth.Undefined, null, null)
                                               where p.depth == BodyPartDepth.Inside
                                               select p)];
                // 使用联机兼容的确定性随机选择，确保联机同步
                return MPSafeRandom.SelectFromList(source, this.Pawn, "AcidInsidePart");
            }
            else
            {
                BodyPartRecord bodyPartRecord3;
                if ((bodyPartRecord3 = pawn.SafeGetBrain()) == null)
                {
                    if ((bodyPartRecord3 = pawn.RaceProps.body.AllParts.FirstOrDefault(p => p.def.tags.Contains(BodyPartTagDefOf.BloodPumpingSource))) == null)
                    {
                        bodyPartRecord3 = pawn.RaceProps.body.AllParts.FirstOrDefault(p => p.def.tags.Contains(BodyPartTagDefOf.BloodFiltrationLiver));
                    }
                }
                return bodyPartRecord3;
            }
        }

        /// <summary>
        /// 检查组织损伤
        /// 类似于冻伤，酸蚀会逐渐损伤组织，严重时可能导致肢体失去
        /// 每30秒检查一次
        /// </summary>
        private void CheckTissueDamage()
        {
            Pawn pawn = this.parent.pawn;
            if (pawn.Dead || !pawn.Spawned)
            {
                return;
            }

            float severity = this.parent.Severity;
            if (severity < this.Props.tissueDamageMinSeverity)
            {
                // 严重程度低于阈值时，不会造成组织损伤
                return;
            }

            // 获取所有非缺失的身体部位（使用安全访问方法）
            List<BodyPartRecord> nonMissingParts = [.. pawn.SafeGetNotMissingParts()];
            if (nonMissingParts.Count == 0)
            {
                return;
            }

            // 使用联机兼容的确定性随机选择，确保联机同步
            BodyPartRecord targetPart = MPSafeRandom.SelectFromList(nonMissingParts, this.Pawn, "AcidTargetPart");

            // 根据酸蚀严重程度计算组织损伤概率
            float damageChance = (severity - this.Props.tissueDamageMinSeverity) * this.Props.tissueDamageBaseChance;

            // 使用联机兼容的确定性概率判断，确保联机同步
            if (MPSafeRandom.Value(Pawn, "AcidTissueDamage") < damageChance)
            {
                // 应用组织损伤
                this.ApplyTissueDamage(pawn, targetPart);
            }
        }

        /// <summary>
        /// 应用组织损伤
        /// 对目标身体部位造成酸蚀损伤，可能导致肢体失去
        /// </summary>
        /// <param name="pawn">目标单位</param>
        /// <param name="bodyPart">目标身体部位</param>
        private void ApplyTissueDamage(Pawn pawn, BodyPartRecord bodyPart)
        {
            // 检查Pawn是否已死亡
            if (pawn == null || pawn.Dead)
            {
                return;
            }

            // 检查该部位是否已经有严重损伤（使用安全访问方法）
            float existingDamage = pawn.SafeGetPartHealth(bodyPart);
            float maxHealth = pawn.RaceProps.body.corePart.def.hitPoints;
            float damagePercent = existingDamage / maxHealth;

            // 如果该部位已经受损严重，则可能直接导致失去
            if (damagePercent < 0.5f)
            {
                // 使用联机兼容的确定性概率判断，确保联机同步
                if (MPSafeRandom.Value(Pawn, "AcidBodyPartLoss") < this.Props.bodyPartLossChance)
                {
                    this.CauseBodyPartLoss(pawn, bodyPart);
                    return;
                }
            }

            // 应用酸蚀灼伤到该部位
            HediffDef acidBurnDef = DefDatabase<HediffDef>.GetNamedSilentFail("QING_AcidBurn");
            if (acidBurnDef != null)
            {
                Hediff acidBurn = HediffMaker.MakeHediff(acidBurnDef, pawn, bodyPart);
                // 根据酸蚀严重程度设置灼伤严重程度
                acidBurn.Severity = this.parent.Severity * 0.5f;
                pawn.health.AddHediff(acidBurn, bodyPart, null, null);

                // 再次检查是否已死亡（添加Hediff可能触发死亡）
                if (pawn.Dead)
                {
                    return;
                }
            }

            // 对该部位造成直接伤害
            DamageDef acidDamageDef = this.GetAcidDamageDef();
            float damageAmount = pawn.RaceProps.body.corePart.def.hitPoints * 0.1f * this.parent.Severity;

            DamageInfo damageInfo = new(
                acidDamageDef,
                damageAmount,
                0f,
                -1f,
                this.damageInstigator,
                bodyPart,
                null,
                DamageInfo.SourceCategory.ThingOrUnknown,
                null,
                true,
                true,
                QualityCategory.Normal,
                true,
                false
            );

            pawn.TakeDamage(damageInfo);
        }

        /// <summary>
        /// 导致肢体失去
        /// 直接移除目标身体部位
        /// </summary>
        /// <param name="pawn">目标单位</param>
        /// <param name="bodyPart">目标身体部位</param>
        private void CauseBodyPartLoss(Pawn pawn, BodyPartRecord bodyPart)
        {
            // 检查Pawn是否已死亡
            if (pawn == null || pawn.Dead)
            {
                return;
            }

            // 核心部位（如大脑）被移除会导致死亡
            if (bodyPart.def.tags.Contains(BodyPartTagDefOf.ConsciousnessSource))
            {
                this.ExecuteCleanKill();
                return;
            }

            // 创建一个移除部位的hediff
            HediffDef missingPartDef = DefDatabase<HediffDef>.GetNamed("MissingBodyPart");
            if (missingPartDef != null)
            {
                Hediff missingPart = HediffMaker.MakeHediff(missingPartDef, pawn, bodyPart);
                pawn.health.AddHediff(missingPart, bodyPart, null, null);

                // 再次检查是否已死亡（添加Hediff可能触发死亡）
                if (pawn.Dead)
                {
                    return;
                }

                // 应用一些额外的伤害作为惩罚
                DamageDef acidDamageDef = this.GetAcidDamageDef();
                float penaltyDamage = pawn.MaxHitPoints * 0.1f;

                DamageInfo damageInfo = new(
                    acidDamageDef,
                    penaltyDamage,
                    0f,
                    -1f,
                    this.damageInstigator,
                    null,
                    null,
                    DamageInfo.SourceCategory.ThingOrUnknown,
                    null,
                    true,
                    true,
                    QualityCategory.Normal,
                    true,
                    false
                );

                pawn.TakeDamage(damageInfo);
            }
        }

        /// <summary>
        /// 强制立即死亡
        /// 通过添加致死烧伤状态来强制死亡
        /// </summary>
        /// <param name="pawn">目标单位</param>
        private void ForceInstantDeath(Pawn pawn)
        {
            // 多重检查确保不会重复执行
            if (pawn == null || pawn.Dead)
            {
                return;
            }

            try
            {
                HediffDef def = DefDatabase<HediffDef>.GetNamed("Burn");
                if (def != null)
                {
                    Hediff hediff = HediffMaker.MakeHediff(def, pawn, null);
                    hediff.Severity = hediff.def.lethalSeverity + 0.1f;
                    pawn.health.AddHediff(hediff, null, null, null);
                }

                if (!pawn.Dead)
                {
                    pawn.health.SetDead();
                    pawn.health.NotifyPlayerOfKilled(null, null, null);
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] ForceInstantDeath执行时发生异常: {ex}");
            }
        }

        /// <summary>
        /// 判断是否应该跳过伤害
        /// 如果目标已死亡或未生成，则跳过伤害
        /// </summary>
        /// <returns>是否跳过伤害</returns>
        private bool ShouldSkipDamage()
        {
            return this.parent.pawn.Dead || !this.parent.pawn.Spawned;
        }

        /// <summary>
        /// 施加伤害
        /// 根据当前严重程度计算伤害值并施加酸蚀伤害
        /// </summary>
        private void ApplyDamage()
        {
            if (!this.ShouldSkipDamage())
            {
                float severity = this.parent.Severity;
                float amount = this.Props.baseDamage * (1f + severity) * (1f + severity * this.Props.damageMultiplierPerSeverity);
                // 使用酸蚀伤害类型
                DamageDef damageDef = this.GetAcidDamageDef();
                this.parent.pawn.TakeDamage(new DamageInfo(damageDef, amount, 0f, -1f, this.damageInstigator, null, null, DamageInfo.SourceCategory.ThingOrUnknown, null, true, true, QualityCategory.Normal, true, false));
                this.ApplyArmorDegradeEffect();
            }
        }

        /// <summary>
        /// 施加护甲破坏效果
        /// 对目标穿戴的所有装备造成伤害
        /// </summary>
        private void ApplyArmorDegradeEffect()
        {
            // 检查是否启用装备破坏
            if (!this.Props.destroyApparel)
            {
                return;
            }

            Pawn pawn = this.parent.pawn;
            if (!pawn.Dead && pawn.Spawned && pawn.apparel != null)
            {
                List<Apparel> wornApparel = pawn.apparel.WornApparel;
                if (wornApparel != null && wornApparel.Count > 0)
                {
                    float severity = this.parent.Severity;
                    // 使用配置的装备破坏速度
                    float degradeAmount = this.Props.apparelDegradeBaseRate * (1f + severity * this.Props.apparelDegradeSeverityMultiplier);
                    // 创建列表的副本，避免在遍历时修改集合
                    List<Apparel> apparelList = [.. wornApparel];
                    foreach (Apparel apparel in apparelList)
                    {
                        if (apparel != null && apparel.HitPoints > 0)
                        {
                            int damage = Mathf.CeilToInt(apparel.MaxHitPoints * degradeAmount);
                            if (damage > 0)
                            {
                                // 使用酸蚀伤害类型
                                DamageDef damageDef = this.GetAcidDamageDef();
                                apparel.TakeDamage(new DamageInfo(damageDef, (float)damage, 0f, -1f, this.damageInstigator, null, null, DamageInfo.SourceCategory.ThingOrUnknown, null, true, true, QualityCategory.Normal, true, false));
                            }
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 序列化数据
        /// 保存计时器、严重程度、伤害发起者和上次伤害时间
        /// </summary>
        public override void CompExposeData()
        {
            Scribe_Values.Look<int>(ref this.tickCounter, "tickCounter", 0, false);
            Scribe_Values.Look<float>(ref this.severityPerSecond, "severityPerSecond", 0f, false);
            
            // 保存前检查引用的有效性
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                // 只保存仍然有效的 Pawn 引用
                if (this.damageInstigator == null || this.damageInstigator.Destroyed || this.damageInstigator.Dead || this.damageInstigator.Map == null)
                {
                    // 如果引用无效，不保存
                    this.damageInstigator = null;
                }
            }
            
            Scribe_References.Look<Pawn>(ref this.damageInstigator, "damageInstigator", false);
            Scribe_Values.Look<int>(ref this.lastDamageTick, "lastDamageTick", 0, false);
            Scribe_Values.Look<bool>(ref this.isExecutingKill, "isExecutingKill", false, false);
        }

        /// <summary>
        /// 获取属性配置
        /// </summary>
        public HediffCompProperties_AcidErosion Props
        {
            get
            {
                return (HediffCompProperties_AcidErosion)this.props;
            }
        }
    }
}
