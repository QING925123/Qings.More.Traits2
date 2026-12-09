using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性工作器调度器 — QING_Traits v2.0 分发层
    /// </summary>
    internal static class TraitWorkerDispatch
    {

        #region 生命周期事件分发

        /// <summary>
        /// 分发特性添加事件
        /// 调用时机：TraitSet.GainTrait Postfix（在现有 TraitAbilityUtility 等逻辑之后）
        /// </summary>
        public static void OnTraitAdded(Pawn pawn, Trait trait)
        {
            if (pawn == null || trait == null) return;
            TryDispatch(pawn, trait, w => w.OnAddTrait(pawn, trait));

            if (TraitWorkerRegistry.TraitDefHasAnyTickWorker(trait.def))
                GameComponent_TraitWorkerTicker.RegisterActivePawn(pawn);
        }

        /// <summary>
        /// 分发特性移除事件
        /// 调用时机：TraitSet.RemoveTrait Postfix
        /// </summary>
        public static void OnTraitRemoved(Pawn pawn, Trait trait)
        {
            if (pawn == null || trait == null) return;
            TryDispatch(pawn, trait, w => w.OnRemoveTrait(pawn, trait));

            if (TraitWorkerRegistry.TraitDefHasAnyTickWorker(trait.def))
                GameComponent_TraitWorkerTicker.ReevaluateActiveStatus(pawn);
        }

        /// <summary>
        /// 分发 Pawn 生成事件
        /// 调用时机：Pawn.SpawnSetup Postfix
        /// </summary>
        [Obsolete("尚未接入补丁")]
        public static void OnPawnSpawned(Pawn pawn)
        {
            if (pawn == null || pawn.story?.traits == null) return;
            DispatchToAllTraits(pawn, w => w.OnSpawn(pawn, GetTrait(pawn, w)));
        }

        /// <summary>
        /// 分发死亡事件
        /// 调用时机：Pawn.Kill Prefix
        /// </summary>
        public static void OnPawnKilled(Pawn pawn, DamageInfo? dinfo)
        {
            if (pawn == null || pawn.story?.traits == null) return;
            DispatchToAllTraits(pawn, w => w.OnKill(pawn, GetTrait(pawn, w), dinfo));
        }

        /// <summary>
        /// 分发复活事件
        /// 调用时机：Pawn_HealthTracker.Notify_Resurrected Postfix
        /// </summary>
        public static void OnPawnResurrected(Pawn pawn)
        {
            if (pawn == null || pawn.story?.traits == null) return;
            DispatchToAllTraits(pawn, w => w.OnResurrected(pawn, GetTrait(pawn, w)));
        }

        #endregion

        #region Tick 事件分发

        /// <summary>
        /// 对单个 Pawn 分发 Tick 事件（每 ~60 次/秒）
        /// 调用时机：GameComponent.GameComponentTick() 中对每个 Pawn 调用
        /// 注意：只会分发给标记了 [TraitWorkerTick(TickGroup.Tick)] 的 Worker
        /// </summary>
        public static void DispatchTick(Pawn pawn)
        {
            if (pawn == null || pawn.story?.traits == null || !pawn.Spawned) return;

            // 采样范围只包「取列表 + 逐个分发」，早退判断留在外面：
            // 空 Pawn 不该被计入均值，否则每次都会把「每 pawn 成本」稀释。
            using (TraitPerfTimer.Measure(TraitPerfTimer.KeyDispatchTick))
            {
                var workers = TraitWorkerRegistry.GetTickWorkers();
                DispatchFromList(pawn, workers, TickGroup.Tick);
            }
        }

        /// <summary>
        /// 对单个 Pawn 分发 TickRare 事件（每 2500 tick ≈ 1游戏小时）
        /// 调用时机：GameComponent 中用计数器控制频率后调用
        /// </summary>
        public static void DispatchTickRare(Pawn pawn)
        {
            if (pawn == null || pawn.story?.traits == null || !pawn.Spawned) return;

            using (TraitPerfTimer.Measure(TraitPerfTimer.KeyDispatchRare))
            {
                var workers = TraitWorkerRegistry.GetTickRareWorkers();
                DispatchFromList(pawn, workers, TickGroup.TickRare);
            }
        }

        /// <summary>
        /// 对单个 Pawn 分发 TickLong 事件（每 60000 tick ≈ 1游戏天）
        /// 调用时机：GameComponent 中用计数器控制频率后调用
        /// </summary>
        public static void DispatchTickLong(Pawn pawn)
        {
            if (pawn == null || pawn.story?.traits == null || !pawn.Spawned) return;

            using (TraitPerfTimer.Measure(TraitPerfTimer.KeyDispatchLong))
            {
                var workers = TraitWorkerRegistry.GetTickLongWorkers();
                DispatchFromList(pawn, workers, TickGroup.TickLong);
            }
        }

        #endregion

        #region 战斗事件分发

        /// <summary>
        /// 分发造成伤害事件
        /// 调用时机：近战/远程攻击造成伤害后的 Postfix
        /// </summary>
        [Obsolete("尚未接入补丁")]
        public static void OnDealDamage(Pawn attacker, Pawn victim, DamageInfo dinfo, bool isMelee)
        {
            if (attacker == null || attacker.story?.traits == null) return;
            DispatchToAllTraits(attacker, w => w.OnDealDamage(attacker, GetTrait(attacker, w), victim, dinfo, isMelee));
        }

        /// <summary>
        /// 分发受到伤害事件
        /// 调用时机：Thing.TakeDamage Postfix，totalDamageDealt > 0
        /// </summary>
        [Obsolete("尚未接入补丁")]
        public static void OnTakeDamage(Pawn pawn, DamageInfo dinfo, float damageTaken)
        {
            if (pawn == null || pawn.story?.traits == null) return;
            DispatchToAllTraits(pawn, w => w.OnTakeDamage(pawn, GetTrait(pawn, w), dinfo, damageTaken));
        }

        #endregion

        #region 健康状态事件分发

        /// <summary>
        /// 分发获得 Hediff 事件
        /// 调用时机：Pawn_HealthTracker.AddHediff Postfix
        /// </summary>
        [Obsolete("尚未接入补丁")]
        public static void OnGainHediff(Pawn pawn, Hediff hediff)
        {
            if (pawn == null || pawn.story?.traits == null || hediff == null) return;
            DispatchToAllTraits(pawn, w => w.OnGainHediff(pawn, GetTrait(pawn, w), hediff));
        }

        /// <summary>
        /// 分发移除 Hediff 事件
        /// 调用时机：Pawn_HealthTracker.RemoveHediff Postfix（需新建补丁）
        /// </summary>
        [Obsolete("尚未接入补丁")]
        public static void OnRemoveHediff(Pawn pawn, Hediff hediff)
        {
            if (pawn == null || pawn.story?.traits == null || hediff == null) return;
            DispatchToAllTraits(pawn, w => w.OnRemoveHediff(pawn, GetTrait(pawn, w), hediff));
        }

        #endregion

        #region 技能与成长事件分发

        /// <summary>
        /// 分发技能经验间隔事件
        /// 调用时机：SkillRecord.Interval Postfix
        /// </summary>
        [Obsolete("尚未接入补丁")]
        public static void OnSkillInterval(Pawn pawn, SkillDef skill, bool isDecay)
        {
            if (pawn == null || pawn.story?.traits == null || skill == null) return;
            DispatchToAllTraits(pawn, w => w.OnSkillInterval(pawn, GetTrait(pawn, w), skill, isDecay));
        }

        #endregion

        #region 社交与互动事件分发

        /// <summary>
        /// 分发心情偏移计算事件
        /// 调用时机：Thought.MoodOffset Postfix
        /// </summary>
        public static void OnMoodOffsetCalculated(Pawn pawn, Thought thought, ref float offset)
        {
            if (pawn == null || pawn.story?.traits == null || thought == null) return;
            var traits = pawn.story.traits.allTraits;
            for (int i = 0; i < traits.Count; i++)
            {
                Trait trait = traits[i];
                if (trait == null || trait.Suppressed) continue;
                var worker = TraitWorkerRegistry.GetWorker(trait.def);
                if (worker == null) continue;
                try
                {
                    worker.OnMoodOffsetCalculated(pawn, trait, thought, ref offset);
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"[TraitWorkerDispatch] OnMoodOffsetCalculated 异常 (Pawn={pawn.LabelShort}, Worker={worker.GetType().Name}): {ex}");
                }
            }
        }

        #endregion

        #region 世界事件分发

        /// <summary>
        /// 分发地图事件执行事件
        /// 调用时机：IncidentWorker.TryExecute Postfix
        /// </summary>
        [Obsolete("尚未接入补丁")]
        public static void OnIncidentExecuted(Map map, IncidentDef incidentDef)
        {
            if (map == null || incidentDef == null) return;
            var colonists = map.mapPawns.FreeColonistsSpawned;
            for (int i = 0; i < colonists.Count; i++)
            {
                Pawn pawn = colonists[i];
                if (pawn.story?.traits != null)
                {
                    DispatchToAllTraits(pawn, w => w.OnIncidentExecuted(pawn, GetTrait(pawn, w), incidentDef, map));
                }
            }
        }

        /// <summary>
        /// 分发任务结束事件
        /// 调用时机：Quest.End Postfix
        /// </summary>
        [Obsolete("尚未接入补丁")]
        public static void OnQuestEnd(Quest quest)
        {
            if (quest == null) return;
            foreach (var target in quest.QuestLookTargets)
            {
                if (target.Thing is Pawn pawn && pawn.story?.traits != null)
                {
                    DispatchToAllTraits(pawn, w => w.OnQuestEnd(pawn, GetTrait(pawn, w), quest));
                }
            }
        }

        #endregion

        #region 高级扩展事件分发（未来补丁接入点）

        /// <summary> 分发进食事件（待接入 Ingestible.Ingested 补丁） </summary>
        public static void OnIngest(Pawn pawn, Thing ingested)
        {
            if (pawn == null || pawn.story?.traits == null || ingested == null) return;
            DispatchToAllTraits(pawn, w => w.OnIngest(pawn, GetTrait(pawn, w), ingested));
        }

        /// <summary> 分发社交互动事件（待接入 InteractionWorker 补丁） </summary>
        public static void OnInteraction(Pawn initiator, Pawn recipient, InteractionDef interaction)
        {
            if (initiator == null || initiator.story?.traits == null) return;
            DispatchToAllTraits(initiator, w => w.OnInteraction(initiator, GetTrait(initiator, w), recipient, interaction));
        }

        /// <summary> 分发灵能施放事件（待接入 Ability.TryStartCast 补丁） </summary>
        public static void OnCastPsycast(Pawn caster, AbilityDef abilityDef, LocalTargetInfo target)
        {
            if (caster == null || caster.story?.traits == null) return;
            DispatchToAllTraits(caster, w => w.OnCastPsycast(caster, GetTrait(caster, w), abilityDef, target));
        }

        /// <summary> 分发招募事件（待接入 Recruit 补丁） </summary>
        public static void OnRecruited(Pawn recruiter, Pawn recruited)
        {
            if (recruiter == null || recruiter.story?.traits == null) return;
            DispatchToAllTraits(recruiter, w => w.OnRecruited(recruiter, GetTrait(recruiter, w), recruited));
        }

        /// <summary> 分发关系变更事件（待接入 RelationWorker 补丁） </summary>
        public static void OnRelationshipChanged(Pawn pawn, Pawn other, PawnRelationDef relationDef, bool gained)
        {
            if (pawn == null || pawn.story?.traits == null) return;
            DispatchToAllTraits(pawn, w => w.OnRelationshipChanged(pawn, GetTrait(pawn, w), other, relationDef, gained));
        }

        #endregion

        #region 内部分发核心

        private static void TryDispatch(Pawn pawn, Trait trait, Action<TraitWorkerBase> action)
        {
            var worker = TraitWorkerRegistry.GetWorker(trait.def);
            if (worker == null) return;
            try
            {
                action(worker);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[TraitWorkerDispatch] {worker.GetType().Name} 执行异常 (Pawn={pawn.LabelShort}, Trait={trait.def.defName}): {ex}");
            }
        }

        private static void DispatchToAllTraits(Pawn pawn, Action<TraitWorkerBase> action)
        {
            var traits = pawn.story.traits.allTraits;
            for (int i = 0; i < traits.Count; i++)
            {
                Trait trait = traits[i];
                if (trait == null || trait.Suppressed) continue;
                var worker = TraitWorkerRegistry.GetWorker(trait.def);
                if (worker == null) continue;
                try
                {
                    action(worker);
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"[TraitWorkerDispatch] {worker.GetType().Name} 执行异常 (Pawn={pawn.LabelShort}, Trait={trait.def.defName}): {ex}");
                }
            }
        }

        /// <summary>
        /// 按 TickGroup 分派到对应的虚方法。
        /// <para>
        /// 【为什么必须带 group 参数】历史上本方法固定调用 <c>worker.Tick()</c>，
        /// 而 DispatchTickRare / DispatchTickLong 都复用它，导致所有只在
        /// <c>TickRare</c> / <c>TickLong</c> 里写逻辑的 Worker 业务代码永不执行，
        /// 且因为调用的是合法方法而不会抛异常、不会打日志 —— 属于最隐蔽的静默失效。
        /// 分派依据必须与 TraitWorkerRegistry 分桶依据（[TraitWorkerTick] 特性）一致。
        /// </para>
        /// </summary>
        private static void DispatchFromList(
            Pawn pawn,
            IReadOnlyList<(TraitDef def, TraitWorkerBase worker)> workers,
            TickGroup group)
        {
            for (int i = 0; i < workers.Count; i++)
            {
                var (def, worker) = workers[i];
                if (worker == null) continue;
                Trait trait = pawn.story.traits.GetTrait(def);
                if (trait == null || trait.Suppressed) continue;
                try
                {
                    switch (group)
                    {
                        case TickGroup.Tick:
                            worker.Tick(pawn, trait);
                            break;
                        case TickGroup.TickRare:
                            worker.TickRare(pawn, trait);
                            break;
                        case TickGroup.TickLong:
                            worker.TickLong(pawn, trait);
                            break;
                        default:
                            // TickGroup.None 的 Worker 不会进入任何分桶列表，走到这里说明
                            // 注册表与分派器不一致，直接跳过（不刷日志，避免每 tick 刷屏）。
                            continue;
                    }
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"[TraitWorkerDispatch] {group} 异常 (Pawn={pawn.LabelShort}, Worker={worker.GetType().Name}): {ex}");
                }
            }
        }

        /// <summary>
        /// 获取 Worker 对应的 Trait（优化：通过反向映射字典查询，消除反射）
        /// </summary>
        private static Trait GetTrait(Pawn pawn, TraitWorkerBase worker)
        {
            if (pawn?.story?.traits == null || worker == null) return null;
            TraitDef def = TraitWorkerRegistry.GetTraitDefByWorkerType(worker.GetType());
            if (def == null) return null;
            return pawn.story.traits.GetTrait(def);
        }

        #endregion
    }
}
