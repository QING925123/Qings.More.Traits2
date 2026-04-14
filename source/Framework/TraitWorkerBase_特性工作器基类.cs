using RimWorld;
using Verse;
using System;

namespace QING_Traits
{
    /// <summary>
    /// 特性工作器基类 — QING_Traits v2.0 核心框架
    /// 
    /// 设计原则：
    /// 1. 务实主义 — 只定义经证实可 Hook 的原版事件（每个都有明确的 Harmony 补丁点）
    /// 2. 分层设计 — Core(高频必接) / Extended(低频已补) / Advanced(按需扩展)
    /// 3. 零侵入 — 所有方法均为 virtual 空实现，子类按需重写
    /// 4. 性能优先 — Tick 类事件需要配合 Registry 的 TickGroup 控制频率
    /// 
    /// 使用方式：
    /// 1. 继承此类创建 Worker 子类
    /// 2. 添加 [TraitWorkerFor("QING_xxx")] 标记关联特性
    /// 3. 重写需要的事件方法
    /// 4. 框架自动完成注册和分发
    /// </summary>
    public abstract class TraitWorkerBase
    {
        #region A组：核心生命周期事件（100%可验证，高频使用）

        /// <summary> 特性被添加到Pawn时触发（Hook: TraitSet.GainTrait Postfix） </summary>
        public virtual void OnAddTrait(Pawn pawn, Trait trait) { }

        /// <summary> 特性被移除时触发（Hook: TraitSet.RemoveTrait Postfix） </summary>
        public virtual void OnRemoveTrait(Pawn pawn, Trait trait) { }

        /// <summary> Pawn 生成/进入地图时触发（Hook: Pawn.SpawnSetup Postfix） </summary>
        public virtual void OnSpawn(Pawn pawn, Trait trait) { }

        /// <summary> Pawn 死亡时触发（Hook: Pawn.Kill Prefix） </summary>
        public virtual void OnKill(Pawn pawn, Trait trait, DamageInfo? dinfo) { }

        /// <summary> Pawn 复活时触发（Hook: Pawn_HealthTracker.Notify_Resurrected Postfix） </summary>
        public virtual void OnResurrected(Pawn pawn, Trait trait) { }

        #endregion

        #region B组：周期性事件（需配合 TickGroup 控制）

        /// <summary>
        /// 每 Tick 调用（约60次/秒）
        /// 警告：此方法性能敏感！仅在有实时需求时重写
        /// 需要在 Worker 上设置 [TraitWorkerTick(TickGroup.Tick)] 启用
        /// </summary>
        public virtual void Tick(Pawn pawn, Trait trait) { }

        /// <summary>
        /// 每 2500 Tick 调用（约1次/游戏小时）
        /// 适合：周期性状态检查、缓慢积累的效果
        /// 需要在 Worker 上设置 [TraitWorkerTick(TickGroup.TickRare)] 启用
        /// </summary>
        public virtual void TickRare(Pawn pawn, Trait trait) { }

        /// <summary>
        /// 每 60000 Tick 调用（约1次/游戏天）
        /// 适合：每日结算、长期效果衰减/增长
        /// 需要在 Worker 上设置 [TraitWorkerTick(TickGroup.TickLong)] 启用
        /// </summary>
        public virtual void TickLong(Pawn pawn, Trait trait) { }

        #endregion

        #region C组：战斗事件（已验证可用）

        /// <summary>
        /// Pawn 造成伤害时触发
        /// Hook: Verb_MeleeAttackDamage.ApplyMeleeDamageToTarget Postfix（近战）
        /// Hook: Thing.TakeDamage Postfix 过滤远程武器（远程）
        /// </summary>
        public virtual void OnDealDamage(Pawn attacker, Trait trait, Pawn victim, DamageInfo dinfo, bool isMelee) { }

        /// <summary>
        /// Pawn 受到伤害时触发（实际受到伤害后）
        /// Hook: Thing.TakeDamage Postfix，检查 totalDamageDealt > 0
        /// </summary>
        public virtual void OnTakeDamage(Pawn pawn, Trait trait, DamageInfo dinfo, float damageTaken) { }

        #endregion

        #region D组：健康与状态事件（已验证可用）

        /// <summary> Pawn 获得新 Hediff 时触发（Hook: Pawn_HealthTracker.AddHediff Postfix） </summary>
        public virtual void OnGainHediff(Pawn pawn, Trait trait, Hediff hediff) { }

        /// <summary> Hediff 被移除时触发（Hook: Pawn_HealthTracker.RemoveHediff Postfix，需新建） </summary>
        public virtual void OnRemoveHediff(Pawn pawn, Trait trait, Hediff hediff) { }

        #endregion

        #region E组：技能与成长事件（已验证可用）

        /// <summary>
        /// 技能经验自然变化时触发（技能 decay/growth）
        /// Hook: SkillRecord.Interval Postfix
        /// </summary>
        public virtual void OnSkillInterval(Pawn pawn, Trait trait, SkillDef skill, bool isDecay) { }

        #endregion

        #region F组：社交与互动事件（已验证可用）

        /// <summary>
        /// 心情偏移量计算时触发（可用于修改心情值）
        /// Hook: Thought.MoodOffset Postfix
        /// </summary>
        public virtual void OnMoodOffsetCalculated(Pawn pawn, Trait trait, Thought thought, ref float offset) { }

        #endregion

        #region G组：世界事件（已验证可用）

        /// <summary>
        /// 地图事件执行成功后触发（袭击、资源舱、商人等）
        /// Hook: IncidentWorker.TryExecute Postfix
        /// </summary>
        public virtual void OnIncidentExecuted(Pawn pawn, Trait trait, IncidentDef incidentDef, Map map) { }

        /// <summary>
        /// 任务/任务线结束时触发
        /// Hook: Quest.End Postfix
        /// </summary>
        public virtual void OnQuestEnd(Pawn pawn, Trait trait, Quest quest) { }

        #endregion

        #region H组：高级扩展事件（需要额外补丁，按需启用）

        /// <summary>
        /// Pawn 进食/服用物品时触发
        /// 需要：Patch Ingestible.Ingested 或 Thing.Ingested
        /// 未来扩展点：当前未接入补丁
        /// </summary>
        public virtual void OnIngest(Pawn pawn, Trait trait, Thing ingested) { }

        /// <summary>
        /// Pawn 发起社交互动时触发
        /// 需要：Patch InteractionWorker.TryInteract 或具体交互类型
        /// 未来扩展点：当前未接入补丁
        /// </summary>
        public virtual void OnInteraction(Pawn initiator, Trait trait, Pawn recipient, InteractionDef interaction) { }

        /// <summary>
        /// Pawn 使用灵能能力时触发
        /// 需要：Patch Ability.TryStartCast 或 Verb_CastAbility.TryCastShot
        /// 未来扩展点：当前未接入补丁
        /// </summary>
        public virtual void OnCastPsycast(Pawn caster, Trait trait, AbilityDef abilityDef, LocalTargetInfo target) { }

        /// <summary>
        /// Pawn 被招募时触发
        /// 需要：Patch Pawn.TryRecruit 或相关方法
        /// 未来扩展点：当前未接入补丁
        /// </summary>
        public virtual void OnRecruited(Pawn recruiter, Trait trait, Pawn recruited) { }

        /// <summary>
        /// 关系建立/变更时触发
        /// 需要：Patch RelationWorker 或直接观察 opinion 变化
        /// 注意：原版关系系统高度内部化，此事件可能难以完美实现
        /// 未来扩展点：当前未接入补丁
        /// </summary>
        public virtual void OnRelationshipChanged(Pawn pawn, Trait trait, Pawn other, PawnRelationDef relationDef, bool gained) { }

        #endregion
    }
}
