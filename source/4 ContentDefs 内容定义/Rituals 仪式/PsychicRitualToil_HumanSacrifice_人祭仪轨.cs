using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI.Group;
using UnityEngine;

namespace QING_Traits
{
    /// <summary>
    /// 献祭仪典 - 效果执行器（心灵仪式Toil）
    ///
    /// 继承自 Anomaly DLC 的 PsychicRitualToil
    /// 在 Start() 方法中执行献祭的核心逻辑：
    /// 1. 消耗活铁
    /// 2. 计算白银产出（基于目标市场价值）
    /// 3. 生成白银
    /// 4. 处死被献祭者
    /// 5. 施加心情效果
    /// </summary>
    public class PsychicRitualToil_HumanSacrifice : PsychicRitualToil
    {
        private PsychicRitualRoleDef invokerRole;
        private PsychicRitualRoleDef targetRole;

        // 质量乘数曲线（低质量=25%，高质量=300%）
        private static readonly SimpleCurve QualityMultiplierCurve = new SimpleCurve
        {
            new CurvePoint(0f, 0.25f),   // terrible: 25%
            new CurvePoint(0.3f, 0.6f),   // lackluster: 60%
            new CurvePoint(0.6f, 1.2f),   // good: 120%
            new CurvePoint(0.85f, 2.0f),  // impressive: 200%
            new CurvePoint(1.0f, 3.0f)    // glorious: 300%
        };

        protected PsychicRitualToil_HumanSacrifice() { }

        public PsychicRitualToil_HumanSacrifice(PsychicRitualRoleDef invokerRole, PsychicRitualRoleDef targetRole)
        {
            this.invokerRole = invokerRole;
            this.targetRole = targetRole;
        }

        /// <summary>
        /// Toil启动时执行献祭逻辑
        /// </summary>
        public override void Start(PsychicRitual psychicRitual, PsychicRitualGraph parent)
        {
            base.Start(psychicRitual, parent);

            try
            {
                ApplySacrificeOutcome(psychicRitual);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] 献祭仪典执行失败: {ex.Message}\n{ex.StackTrace}");
            }
        }

        /// <summary>
        /// 执行献祭核心逻辑
        /// </summary>
        private void ApplySacrificeOutcome(PsychicRitual ritual)
        {
            Map map = ritual.Map;

            // 1. 获取被献祭者
            Pawn sacrificeTarget = GetSacrificeTarget(ritual);
            if (sacrificeTarget == null || sacrificeTarget.Dead)
            {
                Messages.Message("QING_SacrificeTargetInvalid".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            // 2. 获取施法者（用于处决）
            Pawn invoker = ritual.assignments.FirstAssignedPawn(invokerRole);

            // 3. 活铁消耗说明：XML 中 requiredOffering(35) 已由仪式框架在收集/施法阶段
            //    自动从主持者手中消耗（GatherOfferings → ConsumeRequiredOffering），
            //    此处不再重复扣除，只负责执行献祭效果。

            // 4. 获取市场价值（直接使用Pawn.MarketValue，已包含装备、植入物等）
            float marketValue = sacrificeTarget.MarketValue;
            float multiplier = QualityMultiplierCurve.Evaluate(ritual.PowerPercent);
            int silverAmount = Mathf.RoundToInt(marketValue * multiplier);

            // 5. 释放所有参与者（必须在效果执行前释放）
            ritual.ReleaseAllPawnsAndBuildings();

            // 6. 生成白银（在目标位置）
            IntVec3 spawnPos = sacrificeTarget.Spawned ? sacrificeTarget.Position : map.Center;
            Thing spawnedSilver = SpawnSilver(spawnPos, map, silverAmount);

            // 6.5 发送可点击跳转到白银位置的提示消息
            //    —— 放在生成之后、处死之前，确保即使后续步骤抛异常，这条提示也已经发出
            SendSilverSpawnedMessage(spawnedSilver, silverAmount);

            // 7. 处死被献祭者
            KillSacrificeTarget(sacrificeTarget, invoker);

            // 7.5 触发祭牲特性效果（在处死后执行）
            TriggerSacrificeTraitEffects(sacrificeTarget, ritual, map);

            // 8. 施加心情效果
            ApplyMoodEffects(ritual);

            // 9. 发送结果信件
            SendResultLetter(sacrificeTarget, marketValue, silverAmount, multiplier, ritual, invoker);
        }

        #region 辅助方法

        /// <summary>
        /// 获取被献祭者
        /// </summary>
        private Pawn GetSacrificeTarget(PsychicRitual ritual)
        {
            if (targetRole != null)
            {
                return ritual.assignments.FirstAssignedPawn(targetRole);
            }
            return null; // 必须有targetRole
        }

        /// <summary>
        /// 生成白银
        ///
        /// 使用 ThingPlaceMode.Near，白银会落在指定点附近的空格；
        /// 若附近已有银堆，stackCount 会被合并进去，因此这里返回
        /// 实际落地的堆叠（out resultingThing），供后续提示消息定位使用。
        /// </summary>
        /// <returns>实际落地的白银堆叠；生成失败返回 null</returns>
        private Thing SpawnSilver(IntVec3 position, Map map, int amount)
        {
            if (amount <= 0) return null;

            Thing silver = ThingMaker.MakeThing(ThingDefOf.Silver);
            silver.stackCount = amount;

            if (GenPlace.TryPlaceThing(silver, position, map, ThingPlaceMode.Near, out Thing resultingThing))
            {
                return resultingThing;
            }

            LogUtil.Warning($"[QING_Traits] 献祭白银生成失败: 数量{amount}, 位置{position}");
            return null;
        }

        /// <summary>
        /// 发送「白银已降临」的可点击提示消息
        ///
        /// 消息自带 LookTargets 指向实际落地的白银，
        /// 玩家点击消息即可把镜头跳转并高亮到白银位置，避免找不到物品。
        /// </summary>
        /// <param name="silver">实际落地的白银堆叠（可能为 null）</param>
        /// <param name="amount">白银数量（仅用于文案显示）</param>
        private void SendSilverSpawnedMessage(Thing silver, int amount)
        {
            // 白银无效或未落图时静默跳过，避免生成指向无效目标的空消息
            if (silver == null || !silver.Spawned) return;

            Messages.Message(
                "QING_SacrificeSilverSpawned".Translate(amount.ToString()),
                new LookTargets(silver),
                MessageTypeDefOf.PositiveEvent);
        }

        /// <summary>
        /// 处死被献祭者
        /// </summary>
        private void KillSacrificeTarget(Pawn target, Pawn killer)
        {
            // 使用切割伤害模拟处决
            DamageInfo dinfo = new DamageInfo(DamageDefOf.Cut, 99999f, 9999f, -1, killer);
            target.Kill(dinfo);

            // 标记尸体为禁止状态
            if (target.Corpse != null)
            {
                target.Corpse.SetForbidden(true);
            }
        }

        /// <summary>
        /// 施加心情效果给所有参与者
        /// </summary>
        private void ApplyMoodEffects(PsychicRitual ritual)
        {
            float quality = ritual.PowerPercent;

            // 根据质量决定心情def
            string thoughtDefName;
            if (quality >= 0.8f)
            {
                thoughtDefName = "QING_GloriousHumanSacrifice";  // 宏伟 +15
            }
            else if (quality >= 0.5f)
            {
                thoughtDefName = "QING_GoodHumanSacrifice";      // 良好 +8
            }
            else if (quality >= 0.25f)
            {
                thoughtDefName = "QING_LacklusterHumanSacrifice"; // 平庸 -4
            }
            else
            {
                thoughtDefName = "QING_TerribleHumanSacrifice";   // 糟糕 -12
            }

            ThoughtDef thoughtDef = ThoughtDef.Named(thoughtDefName);
            if (thoughtDef == null) return;

            // 遍历所有角色分配
            foreach (var roleAssignment in ritual.assignments.AllAssignedPawns)
            {
                Pawn participant = roleAssignment;
                if (participant != null && !participant.Dead)
                {
                    // 持续时间：3天（180000 ticks）
                    participant.needs.mood.thoughts.memories.TryGainMemory(
                        thoughtDef,
                        participant  // 第二个参数是关联的Pawn（通常是自身）
                    );
                }
            }
        }

        /// <summary>
        /// 发送结果信件
        /// </summary>
        private void SendResultLetter(Pawn victim, float marketValue, int silverAmount, float multiplier, PsychicRitual ritual, Pawn invoker)
        {
            string letterLabel = "QING_SacrificeComplete_Label".Translate();
            string letterText = "QING_SacrificeComplete_Text".Translate(
                victim.LabelShort,
                marketValue.ToString("F0"),
                (multiplier * 100f).ToString("F0"),
                silverAmount.ToString(),
                ritual.def.label
            );

            Find.LetterStack.ReceiveLetter(
                letterLabel,
                letterText,
                LetterDefOf.PositiveEvent,
                invoker ?? victim
            );
        }

        /// <summary>
        /// 触发被献祭者的「祭牲」特性效果
        ///
        /// 检查被献祭者是否拥有 TraitSacrificeEffectExtension 扩展的特性，
        /// 如果有则执行配置的奖励效果（复用 QING_RitualEffectExecutor 的执行逻辑）
        /// </summary>
        /// <param name="victim">被献祭者</param>
        /// <param name="ritual">仪式实例</param>
        /// <param name="map">地图</param>
        private void TriggerSacrificeTraitEffects(Pawn victim, PsychicRitual ritual, Map map)
        {
            // 安全检查：目标必须有效且有特性
            if (victim == null || victim.story?.traits == null) return;

            // 获取施法者（作为组织者传入奖励执行器）
            Pawn organizer = ritual.assignments.FirstAssignedPawn(invokerRole);

            // 收集所有仪式参与者（用于 AllParticipants 目标）
            List<Pawn> allRitualParticipants = GatherAllParticipants(ritual);

            // 遍历被献祭者的所有特性
            foreach (var trait in victim.story.traits.allTraits)
            {
                if (trait?.def == null) continue;

                // 获取祭牲效果扩展
                var sacrificeExt = trait.def.GetModExtension<TraitSacrificeEffectExtension>();
                if (sacrificeExt == null || !sacrificeExt.enableSacrificeEffects) continue;

                // 遍历所有祭牲效果配置
                foreach (var config in sacrificeExt.sacrificeEffects)
                {
                    if (config == null || !config.IsValid) continue;

                    try
                    {
                        // 收集本次奖励实际生成的物品，用于把通知定位到物品位置
                        var spawnedItems = new List<Thing>();
                        QING_TraitRewardExecutor.ExecuteRewardList(config.rewards, victim, organizer, map, 0f, allRitualParticipants, null, spawnedItems);
                        QING_TraitRewardExecutor.SendNotification(config.messageText, config.messageType, victim, config.letterTitleKey, config.letterTextKey, null, spawnedItems);
                    }
                    catch (Exception ex)
                    {
                        LogUtil.Error($"[QING_Traits] 祭牲效果执行异常 (Trait: {trait.def.defName}): {ex.Message}");
                    }
                }
            }
        }

        /// <summary>
        /// 收集仪式中的所有存活参与者（排除已被处死的被献祭者）
        /// 通过遍历仪式的所有角色分配来获取完整参与者列表
        /// </summary>
        private List<Pawn> GatherAllParticipants(PsychicRitual ritual)
        {
            var participants = new List<Pawn>();

            try
            {
                if (ritual.assignments == null) return participants;

                // 获取施法者（invoker）
                Pawn invoker = ritual.assignments.FirstAssignedPawn(invokerRole);
                if (invoker != null && !invoker.Dead)
                {
                    participants.Add(invoker);
                }

                // === 方式2：通过反射获取 chanterRole ===
                try
                {
                    var ritualDef = ritual.def as PsychicRitualDef_HumanSacrifice;
                    if (ritualDef != null)
                    {
                        // 反射获取 chanterRole 字段
                        var chanterField = typeof(PsychicRitualDef_InvocationCircle).GetField("chanterRole",
                            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                        if (chanterField != null)
                        {
                            var chanterRole = chanterField.GetValue(ritualDef) as PsychicRitualRoleDef;
                            if (chanterRole != null)
                            {
                                var chanters = ritual.assignments.AssignedPawns(chanterRole);
                                if (chanters != null)
                                {
                                    foreach (var p in chanters)
                                    {
                                        if (p != null && !p.Dead && !participants.Contains(p))
                                            participants.Add(p);
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }

            }
            catch (Exception ex)
            {
                LogUtil.Warning($"[QING_Traits] 收集仪式参与者时出错: {ex.Message}");
            }

            return participants;
        }

        #endregion

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref invokerRole, "invokerRole");
            Scribe_Defs.Look(ref targetRole, "targetRole");
        }
    }
}
