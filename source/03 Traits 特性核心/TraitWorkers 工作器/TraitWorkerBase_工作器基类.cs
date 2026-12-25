using RimWorld;
using Verse;
using System;
using System.Runtime.CompilerServices;

namespace QING_Traits
{
    /// <summary>
    /// 特性工作器基类 — QING_Traits v2.0 核心框架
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
        /// </summary>
        public virtual void Tick(Pawn pawn, Trait trait) { }

        /// <summary>
        /// 每 2500 Tick 调用（约1次/游戏小时）
        /// </summary>
        public virtual void TickRare(Pawn pawn, Trait trait) { }

        /// <summary>
        /// 每 60000 Tick 调用（约1次/游戏天）
        /// </summary>
        public virtual void TickLong(Pawn pawn, Trait trait) { }

        #endregion

        #region C组：战斗事件（已验证可用）

        /// <summary>
        /// Pawn 造成伤害时触发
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
        /// </summary>
        public virtual void OnRecruited(Pawn recruiter, Trait trait, Pawn recruited) { }

        /// <summary>
        /// 关系建立/变更时触发
        /// </summary>
        public virtual void OnRelationshipChanged(Pawn pawn, Trait trait, Pawn other, PawnRelationDef relationDef, bool gained) { }

        #endregion

        #region I组：每 Pawn 周期计时（长周期检测型 Worker 专用）

        /// <summary>
        /// 单个 Pawn 的周期计时记录。
        /// TraitWorker 是「每个 TraitDef 一个全局单例」，被所有拥有该特性的 Pawn 共享，
        /// 所以计时状态必须按 Pawn 分开存，不能放普通实例字段（否则全殖民地共用同一个计时器）。
        /// </summary>
        private sealed class IntervalRecord
        {
            /// <summary>上一次判定通过（或建立基准）时的 TicksGame</summary>
            public int LastTick;
        }

        /// <summary>
        /// 按 Pawn 保存计时。选 ConditionalWeakTable 的三个理由：
        /// ① Pawn 被 GC 时记录自动消失，无需在 OnRemoveTrait / OnKill 里手动清理，杜绝字典无界增长；
        /// ② 以 Pawn 对象引用为键，不会像 thingIDNumber 那样跨存档重复分配而串号；
        /// ③ 弱引用，不阻止 Pawn 被回收。
        /// </summary>
        private readonly ConditionalWeakTable<Pawn, IntervalRecord> _intervalRecords = new();

        /// <summary>
        /// 判断该 Pawn 距上次通过是否已满 interval 个 tick（每个 Pawn 独立计时）。
        /// <para>
        /// 为什么不直接用 <c>pawn.IsHashIntervalTick(interval)</c>：该 API 的语义是
        /// <c>(TicksGame + thingIDNumber 相邻偏移) % interval == 0</c>，
        /// 只在 TicksGame 恰好整除 interval 的那一帧为 true。而 TickRare 是稀疏采样
        /// （每个 Pawn 约 2520t 才轮到一次），采样点与 interval 的公因数不匹配时，
        /// 大量 Pawn 永远命中不到，长周期特性形同虚设。本方法用累计差值判定，与采样密度无关。
        /// </para>
        /// </summary>
        /// <param name="pawn">目标 Pawn，null 直接返回 false</param>
        /// <param name="interval">间隔 tick 数，必须大于 0</param>
        /// <returns>首次遇见该 Pawn 只建立基准并返回 false；之后每满 interval 返回一次 true</returns>
        protected bool IntervalElapsedFor(Pawn pawn, int interval)
        {
            if (pawn == null || interval <= 0) return false;

            TickManager tickManager = Find.TickManager;
            if (tickManager == null) return false;

            int now = tickManager.TicksGame;

            if (!_intervalRecords.TryGetValue(pawn, out IntervalRecord record))
            {
                // 首次见到：只记基准。新获得特性后应该等满一个周期，不立刻触发
                _intervalRecords.Add(pawn, new IntervalRecord { LastTick = now });
                return false;
            }

            // 时钟回退保护（读档回退 / 开发者调试改 tick）：重置基准，防止长时间不触发
            if (now < record.LastTick)
            {
                record.LastTick = now;
                return false;
            }

            if (now - record.LastTick < interval) return false;

            // 累加 interval 而非直接对齐 now：采样点几乎不会是 interval 的整数倍，
            // 直接对齐会让实际周期每次被悄悄拉长，长期累积越偏越多。
            record.LastTick += interval;

            // 落后满一整个周期以上（Pawn 长期离图 / 冷冻休眠）时基准归位到当前，
            // 只补这一次，不会连环触发。
            if (now - record.LastTick >= interval) record.LastTick = now;

            return true;
        }

        #endregion
    }
}
