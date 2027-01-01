using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;
using QING_Traits.CacheSystem;

namespace QING_Traits
{
    /// <summary>
    /// 限伤系统组件（运行时状态机）
    /// 可以挂在任意 HediffWithComps 上，实现可配置的「最大限伤 / 最小限伤」
    /// 
    /// ⚡ 工作链路：
    /// Patch_限伤系统（Pawn.PreApplyDamage Prefix）
    ///   → 遍历所有限伤Comp
    ///     → TryApplyLimit() 截断伤害
    ///       → 扣次数 / 进冷却 / 触发联动效果
    ///         → 次数耗尽 → ExecuteExpireAction() 到期行为
    /// 
    /// 💡 状态机 3 种状态：
    ///   1. Ready             就绪（次数未用完，冷却已结束）
    ///   2. OnCooldown        大冷却中（次数刚耗尽，在等冷却结束）
    ///   3. TriggerSmallCD    小冷却中（每次触发后短时间不连触）
    /// 
    /// ⏳ 新增 渐进恢复：
    ///   ChargeRecovering     次数恢复中（未冷却，次数未满，有恢复间隔）
    /// </summary>
    public class HediffComp_DamageLimiter : HediffComp
    {
        #region 持久化运行时字段（Scribe保存）

        /// <summary>剩余次数（最大限伤用；共用模式下也用于最小限伤）-1 = 无限次</summary>
        private int remainingCharges = -1;

        /// <summary>剩余次数（最小限伤专用，仅 separateChargesForMinLimit = true 时用）</summary>
        private int remainingChargesForMin = -1;

        /// <summary>大冷却结束的绝对 tick</summary>
        private int cooldownUntilTick = 0;

        /// <summary>每次触发后的小冷却结束绝对 tick</summary>
        private int perTriggerCooldownUntil = 0;

        /// <summary>是否已执行过到期动作（防止重复执行）</summary>
        private bool expireActionExecuted = false;

        /// <summary>【最大限伤】次数上次渐进恢复的绝对 tick</summary>
        private int lastChargeRecoveryTick = 0;

        /// <summary>【最小限伤】次数上次渐进恢复的绝对 tick</summary>
        private int lastChargeRecoveryTickForMin = 0;

        #endregion

        #region 快速引用

        private HediffCompProperties_DamageLimiter Props => (HediffCompProperties_DamageLimiter)props;

        /// <summary>宿主Pawn（统一通过 this.parent.pawn 访问）</summary>
        private Pawn PawnOwner => this.parent?.pawn;

        #endregion

        #region 初始化 & 序列化

        public override void CompPostMake()
        {
            base.CompPostMake();
            remainingCharges = Props.totalCharges;
            remainingChargesForMin = Props.totalChargesForMin;

            int now = GenTicks.TicksGame;
            if (Props.cooldownMode == LimitCooldownMode.PeriodicResetCharges
                && Props.cooldownTicks > 0)
            {
                cooldownUntilTick = now + Props.cooldownTicks;
            }
            // 渐进恢复计时起点：从创建时刻开始算
            lastChargeRecoveryTick = now;
            lastChargeRecoveryTickForMin = now;
        }

        /// <summary>
        /// 挂载到健康状态后：通知限伤组件查找缓存失效（下次伤害事件重新收集组件）
        /// </summary>
        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            Qing_DamageLimiterCache.Invalidate(PawnOwner);
        }

        /// <summary>
        /// 从健康状态移除后：通知限伤组件查找缓存失效
        /// </summary>
        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            Qing_DamageLimiterCache.Invalidate(PawnOwner);
        }

        public override void CompExposeData()
        {
            base.CompExposeData();

            Scribe_Values.Look(ref remainingCharges, "qingLimit_remainingCharges", Props.totalCharges);
            Scribe_Values.Look(ref remainingChargesForMin, "qingLimit_remainingMinCharges", Props.totalChargesForMin);
            Scribe_Values.Look(ref cooldownUntilTick, "qingLimit_cooldownUntilTick", 0);
            Scribe_Values.Look(ref perTriggerCooldownUntil, "qingLimit_smallCooldownUntil", 0);
            Scribe_Values.Look(ref expireActionExecuted, "qingLimit_expireExecuted", false);
            // ⭐ 新增：渐进恢复时间点
            Scribe_Values.Look(ref lastChargeRecoveryTick, "qingLimit_lastRecoverTick", 0);
            Scribe_Values.Look(ref lastChargeRecoveryTickForMin, "qingLimit_lastRecoverMinTick", 0);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (Props.totalCharges != -1 && remainingCharges < -1)
                    remainingCharges = 0;
                if (Props.totalChargesForMin != -1 && remainingChargesForMin < -1)
                    remainingChargesForMin = 0;
                // 兼容旧存档：未保存过恢复时间 → 用当前时间初始化，避免恢复风暴
                if (lastChargeRecoveryTick == 0)
                    lastChargeRecoveryTick = GenTicks.TicksGame;
                if (lastChargeRecoveryTickForMin == 0)
                    lastChargeRecoveryTickForMin = GenTicks.TicksGame;
            }
        }

        #endregion

        #region 状态查询

        /// <summary>
        /// 大冷却状态（次数用尽后的停摆期）。
        /// 注意：PeriodicResetCharges（周期刷新）模式的 cooldownUntilTick 记录的是「下次刷新时间」，
        /// 期间限伤照常可用，因此不视为大冷却，否则限伤会永远不触发。
        /// </summary>
        public bool InBigCooldown =>
            Props.cooldownMode != LimitCooldownMode.PeriodicResetCharges
            && Props.cooldownTicks > 0
            && GenTicks.TicksGame < cooldownUntilTick;

        public bool InPerTriggerCooldown =>
            Props.cooldownMode == LimitCooldownMode.PerTriggerAndAfterExhausted
            && Props.cooldownTicksPerTrigger > 0
            && GenTicks.TicksGame < perTriggerCooldownUntil;

        public bool IsMaxLimitAvailable
        {
            get
            {
                if (Props == null) return false;
                if (Props.maxDamagePerHit <= 0f || TraitSilence.Suppresses(parent)) return false;
                if (InBigCooldown) return false;
                if (InPerTriggerCooldown) return false;
                if (Props.totalCharges != -1 && remainingCharges <= 0) return false;
                return true;
            }
        }

        public bool IsMinLimitAvailable
        {
            get
            {
                if (Props == null) return false;
                if (Props.minDamagePerHit <= 0f || TraitSilence.Suppresses(parent)) return false;
                if (InBigCooldown) return false;
                if (Props.separateChargesForMinLimit)
                {
                    if (Props.totalChargesForMin != -1 && remainingChargesForMin <= 0) return false;
                }
                else
                {
                    if (Props.totalCharges != -1 && remainingCharges <= 0) return false;
                }
                return true;
            }
        }

        #endregion

        #region 核心 API1：Patch 调用 —— 完整处理（最大限伤 + 最小限伤）

        public float TryApplyLimit(float rawDamage, DamageInfo dinfo,
            out bool didMaxLimit, out bool didMinLimit)
        {
            didMaxLimit = false;
            didMinLimit = false;
            float result = rawDamage;

            if (!PassDamageDefFilter(dinfo.Def)) return result;
            if (!PassBodyPartFilter(dinfo.HitPart)) return result;

            // ─────── 阶段1：最大限伤（伤害>上限 → 截断）───────
            if (IsMaxLimitAvailable && rawDamage > Props.maxDamagePerHit)
            {
                float delta = rawDamage - Props.maxDamagePerHit;

                if (!TryConsumeResource(delta, out bool resourcePassed))
                {
                    if (resourcePassed == false)
                        goto SkipMax;
                }

                result = Props.maxDamagePerHit;
                didMaxLimit = true;

                if (Props.totalCharges != -1)
                    remainingCharges = Mathf.Max(0, remainingCharges - Props.chargesConsumedOnMaxLimit);

                if (Props.cooldownMode == LimitCooldownMode.PerTriggerAndAfterExhausted
                    && Props.cooldownTicksPerTrigger > 0)
                    perTriggerCooldownUntil = GenTicks.TicksGame + Props.cooldownTicksPerTrigger;

                InternalOnMaxLimited(rawDamage, result, dinfo, delta);
            }
        SkipMax:

            // ─────── 阶段2：最小限伤（伤害<下限 → 抬高）───────
            if (IsMinLimitAvailable && result < Props.minDamagePerHit)
            {
                result = Props.minDamagePerHit;
                didMinLimit = true;

                if (Props.separateChargesForMinLimit)
                {
                    if (Props.totalChargesForMin != -1)
                        remainingChargesForMin = Mathf.Max(0, remainingChargesForMin - Props.chargesConsumedOnMinLimit);
                }
                else
                {
                    if (Props.totalCharges != -1)
                        remainingCharges = Mathf.Max(0, remainingCharges - Props.chargesConsumedOnMinLimit);
                }

                InternalOnMinLimited(rawDamage, result);
            }

            CheckExhaustionAndMaybeExpire();
            return result;
        }

        public float PeekMinLimitOnly(float result, DamageInfo dinfo)
        {
            if (!PassDamageDefFilter(dinfo.Def)) return result;
            if (!PassBodyPartFilter(dinfo.HitPart)) return result;
            if (!IsMinLimitAvailable) return result;
            if (result >= Props.minDamagePerHit) return result;
            return Props.minDamagePerHit;
        }

        #endregion

        #region 核心 API2：Tick 调度（含渐进恢复次数逻辑）

        public override void CompPostTick(ref float severityAdjustment)
        {
            if (Props == null) return;

            // 性能快速路径：未配置任何计时类功能（大冷却/周期刷新/渐进恢复）时，
            // 每 tick 无事可做直接返回，省掉后续多次 Props 读取与比较。
            // 覆盖：烈焰颂歌、成长护符、易碎、狂战印记 等纯限伤（无次数恢复/冷却）组件。
            // 注意：小冷却(perTriggerCooldownUntil)只在 TryApplyLimit 中维护，与本分支无关。
            if (Props.cooldownTicks <= 0
                && Props.chargeRecoveryIntervalTicks <= 0
                && Props.chargeRecoveryIntervalTicksForMin <= 0)
            {
                return;
            }

            int now = GenTicks.TicksGame;

            // ─── 周期性重置模式（旧功能保持不变） ───
            if (Props.cooldownMode == LimitCooldownMode.PeriodicResetCharges
                && Props.cooldownTicks > 0
                && now >= cooldownUntilTick)
            {
                ResetAllCharges();
                cooldownUntilTick = now + Props.cooldownTicks;
                lastChargeRecoveryTick = now;
                lastChargeRecoveryTickForMin = now;
            }

            // ─── 大冷却结束后自动恢复全部次数（旧功能） ───
            // ⚠ 修复点1：必须用 >= 而非 ==
            //   冷冻舱解冻/传送舱落地/地图切换等场景下 pawn 可能跨帧恢复 tick
            //   （GenTicks.TicksGame 跳跃），用 == 会永久错过恢复时机，
            //   导致「用完→冷却→恢复」循环彻底断掉。
            // ⚠ 修复点2：不能要求 !expireActionExecuted
            //   次数耗尽时 CheckExhaustionAndMaybeExpire 必然已调用 ExecuteExpireAction
            //   （finally 中该 flag 恒为 true），若保留此条件，本分支将永远不执行——
            //   这是死代码：甲质壳(5次/3天冷却)、防御符文(6次/5天冷却)等
            //   AfterChargesExhausted 配置在次数耗尽后永远不会恢复，限伤永久失效。
            //   到期动作由 CheckExhaustionAndMaybeExpire 的 flag 独立防重，此处恢复
            //   与到期动作互不冲突（终结型配置会移除宿主Hediff，组件已不存在）。
            //   覆盖两种含「大冷却」的模式：AfterChargesExhausted 与
            //   PerTriggerAndAfterExhausted（后者的次数耗尽后同样应在大冷却结束恢复）。
            if ((Props.cooldownMode == LimitCooldownMode.AfterChargesExhausted
                 || Props.cooldownMode == LimitCooldownMode.PerTriggerAndAfterExhausted)
                && Props.cooldownTicks > 0
                && now >= cooldownUntilTick)
            {
                bool mainExhausted = Props.totalCharges != -1 && remainingCharges <= 0;
                bool minExhausted = Props.separateChargesForMinLimit
                                    && Props.totalChargesForMin != -1
                                    && remainingChargesForMin <= 0;
                if (mainExhausted || minExhausted)
                {
                    ResetAllCharges();
                    lastChargeRecoveryTick = now;
                    lastChargeRecoveryTickForMin = now;
                }
            }

            // ⭐ 新增：渐进恢复 最大限伤次数
            // 用户规则：冷却期间不恢复；次数满了也不需要恢复
            if (Props.chargeRecoveryIntervalTicks > 0
                && Props.totalCharges != -1
                && !InBigCooldown
                && remainingCharges < Props.totalCharges
                && now - lastChargeRecoveryTick >= Props.chargeRecoveryIntervalTicks)
            {
                remainingCharges++;
                // 重置恢复计时锚点（用"应该恢复的时刻"而不是now → 避免长期离线后一次性恢复太多次）
                lastChargeRecoveryTick += Props.chargeRecoveryIntervalTicks;
                // 飘字「次数+1」
                if (Props.showMoteOnChargeRecovery)
                    ThrowMoteChargeRecovery();
            }

            // ⭐ 新增：渐进恢复 最小限伤次数（仅独立池时）
            if (Props.separateChargesForMinLimit
                && Props.chargeRecoveryIntervalTicksForMin > 0
                && Props.totalChargesForMin != -1
                && !InBigCooldown
                && remainingChargesForMin < Props.totalChargesForMin
                && now - lastChargeRecoveryTickForMin >= Props.chargeRecoveryIntervalTicksForMin)
            {
                remainingChargesForMin++;
                lastChargeRecoveryTickForMin += Props.chargeRecoveryIntervalTicksForMin;
                if (Props.showMoteOnChargeRecovery)
                    ThrowMoteChargeRecovery();
            }
        }

        private void ThrowMoteChargeRecovery()
        {
            // 全局开关：关闭限伤飘字后，次数恢复飘字也不显示
            if (!Qing_Mod.Settings.ShowLimitDamageMote) return;

            Pawn p = PawnOwner;
            if (p == null || !p.Spawned) return;
            string text = Props.moteTextChargeRecovery.NullOrEmpty()
                ? "QING_DamageLimiter_Mote_ChargeRecovery".Translate()
                : Props.moteTextChargeRecovery;
            MoteMaker.ThrowText(p.DrawPos, p.Map, text, new Color(0.4f, 1f, 0.7f));
        }

        #endregion

        #region 过滤条件

        private bool PassDamageDefFilter(DamageDef def)
        {
            if (def == null) return true;

            if (Props.excludeDamageDefs != null && Props.excludeDamageDefs.Count > 0)
            {
                foreach (string s in Props.excludeDamageDefs)
                    if (def.defName == s) return false;
            }

            if (Props.onlyWorkForDamageDefs != null && Props.onlyWorkForDamageDefs.Count > 0)
            {
                bool inWhite = false;
                foreach (string s in Props.onlyWorkForDamageDefs)
                {
                    if (def.defName == s) { inWhite = true; break; }
                }
                if (!inWhite) return false;
            }
            return true;
        }

        private bool PassBodyPartFilter(BodyPartRecord part)
        {
            if (Props.onlyWorkForBodyPartTags == null || Props.onlyWorkForBodyPartTags.Count == 0)
                return true;
            if (part == null || part.def == null || part.def.tags == null)
                return false;

            foreach (string tag in Props.onlyWorkForBodyPartTags)
                foreach (BodyPartTagDef t in part.def.tags)
                    if (t.defName == tag) return true;
            return false;
        }

        #endregion

        #region 资源消耗（已移除ShieldEnergy，保留 Psyfocus 和 SeverityOf）

        private bool TryConsumeResource(float limitedAmount, out bool passFailInfo)
        {
            passFailInfo = true;
            if (Props.resourceCost == null) return true;
            if (Props.resourceCost.costPerLimitedDamage <= 0f) return true;

            float need = limitedAmount * Props.resourceCost.costPerLimitedDamage;
            if (need <= 0f) return true;

            switch (Props.resourceCost.resourceType)
            {
                case "Psyfocus":
                case "Entropy":
                    return ConsumePsyfocus(need, Props.resourceCost.failIfInsufficient, out passFailInfo);
                default:
                    if (Props.resourceCost.resourceType.StartsWith("SeverityOf:"))
                    {
                        string defName = Props.resourceCost.resourceType.Substring("SeverityOf:".Length);
                        return ConsumeHediffSeverity(defName, need,
                            Props.resourceCost.failIfInsufficient, out passFailInfo);
                    }
                    return true;
            }
        }

        private bool ConsumePsyfocus(float need, bool failIf, out bool passFail)
        {
            passFail = true;
            Pawn p = PawnOwner;
            if (p == null) { passFail = false; return false; }
            try
            {
                if (p.psychicEntropy != null)
                {
                    float curPsyfocus = p.psychicEntropy.CurrentPsyfocus;
                    if (curPsyfocus < need)
                    {
                        if (failIf) { passFail = false; return false; }
                        p.psychicEntropy.OffsetPsyfocusDirectly(-curPsyfocus);
                    }
                    else
                    {
                        p.psychicEntropy.OffsetPsyfocusDirectly(-need);
                    }
                    return true;
                }
            }
            catch (Exception ex) { LogUtil.Message("限伤系统", $"灵熵消耗失败（不致命）: {ex}"); }
            return true;
        }

        private bool ConsumeHediffSeverity(string hediffDefName, float need, bool failIf, out bool passFail)
        {
            passFail = true;
            Pawn p = PawnOwner;
            if (p?.health?.hediffSet == null) { passFail = false; return false; }

            HediffDef targetDef = DefDatabase<HediffDef>.GetNamedSilentFail(hediffDefName);
            if (targetDef == null)
            {
                if (failIf) { passFail = false; return false; }
                return true;
            }

            Hediff target = p.health.hediffSet.GetFirstHediffOfDef(targetDef);
            if (target == null)
            {
                if (failIf) { passFail = false; return false; }
                return true;
            }
            if (target.Severity < need)
            {
                if (failIf) { passFail = false; return false; }
                target.Severity = 0f;
            }
            else
                target.Severity -= need;
            return true;
        }

        #endregion

        #region 内部联动效果

        private void InternalOnMaxLimited(float oldDmg, float newDmg, DamageInfo dinfo, float delta)
        {
            Pawn p = PawnOwner;
            QingPassiveFxAPI.Play(parent.def.defName, p, dinfo.Instigator, remainingCharges, Props.totalCharges);
            // 1. 飘字
            if (Qing_Mod.Settings.ShowLimitDamageMote && Props.showMoteOnTrigger && p != null && p.Spawned)
            {
                string moteStr = Props.moteTextMax.NullOrEmpty()
                    ? "QING_DamageLimiter_Mote_MaxLimit".Translate()
                    : Props.moteTextMax;
                MoteMaker.ThrowText(p.DrawPos, p.Map, moteStr, new Color(0.4f, 0.8f, 1f));
            }

            // 2. 反伤攻击者
            if (!Props.reflectDamageHediffToAttacker.NullOrEmpty()
                && Props.reflectDamageSeverityPerDamage > 0f
                && dinfo.Instigator is Pawn attacker
                && attacker != p
                && attacker.Spawned)
            {
                HediffDef atkHd = DefDatabase<HediffDef>.GetNamedSilentFail(Props.reflectDamageHediffToAttacker);
                if (atkHd != null)
                {
                    float sev = delta * Props.reflectDamageSeverityPerDamage;
                    Hediff atkH = HediffMaker.MakeHediff(atkHd, attacker);
                    atkH.Severity = sev;
                    attacker.health?.AddHediff(atkH);
                }
            }

            // 3. 叠层给自己
            if (!Props.giveHediffToSelfOnTrigger.NullOrEmpty()
                && Props.giveHediffToSelfSeverityPerTrigger > 0f
                && p != null)
            {
                HediffDef selfHd = DefDatabase<HediffDef>.GetNamedSilentFail(Props.giveHediffToSelfOnTrigger);
                if (selfHd != null)
                {
                    // 3.1 叠层兼容模式：目标状态是可堆叠层级状态（Hediff_QING_Level）→ 走统一叠层入口，
                    //     每次触发 +N 层，正确触发叠层计时器 / 层级触发效果（配合叠层组件）
                    if (Props.giveHediffToSelfUseLevelStack)
                    {
                        int levelAmount = Mathf.Max(1, Mathf.RoundToInt(Props.giveHediffToSelfSeverityPerTrigger));
                        Hediff_QING_Level.AddOrIncrease(p, selfHd, levelAmount);
                    }
                    // 3.2 普通模式：维持「加严重度」语义（默认，同样被支持）
                    else
                    {
                        Hediff exist = p.health?.hediffSet?.GetFirstHediffOfDef(selfHd);
                        if (exist != null)
                            exist.Severity += Props.giveHediffToSelfSeverityPerTrigger;
                        else
                        {
                            Hediff newH = HediffMaker.MakeHediff(selfHd, p);
                            newH.Severity = Props.giveHediffToSelfSeverityPerTrigger;
                            p.health?.AddHediff(newH);
                        }
                    }
                }
            }

            OnMaxLimited(oldDmg, newDmg, dinfo);
        }

        private void InternalOnMinLimited(float oldDmg, float newDmg)
        {
            Pawn p = PawnOwner;
            if (Qing_Mod.Settings.ShowLimitDamageMote && Props.showMoteOnTrigger && p != null && p.Spawned)
            {
                string moteStr = Props.moteTextMin.NullOrEmpty()
                    ? "QING_DamageLimiter_Mote_MinLimit".Translate()
                    : Props.moteTextMin;
                MoteMaker.ThrowText(p.DrawPos, p.Map, moteStr, new Color(1f, 0.8f, 0.4f));
            }
            OnMinLimited(oldDmg, newDmg);
        }

        protected virtual void OnMaxLimited(float oldDamage, float newDamage, DamageInfo dinfo) { }
        protected virtual void OnMinLimited(float oldDamage, float newDamage) { }
        protected virtual void OnExpired() { }

        #endregion

        #region 到期动作

        private void CheckExhaustionAndMaybeExpire()
        {
            if (expireActionExecuted) return;

            bool mainExhausted = Props.totalCharges != -1 && remainingCharges <= 0;
            bool minExhausted = Props.separateChargesForMinLimit
                                && Props.totalChargesForMin != -1
                                && remainingChargesForMin <= 0;
            bool anyConfigured = Props.totalCharges != -1
                                 || (Props.separateChargesForMinLimit && Props.totalChargesForMin != -1);

            bool allExhausted = Props.separateChargesForMinLimit
                ? mainExhausted && minExhausted
                : mainExhausted;

            if (!anyConfigured || !allExhausted) return;

            if ((Props.cooldownMode == LimitCooldownMode.AfterChargesExhausted
                 || Props.cooldownMode == LimitCooldownMode.PerTriggerAndAfterExhausted)
                && Props.cooldownTicks > 0)
            {
                if (GenTicks.TicksGame > cooldownUntilTick)
                    cooldownUntilTick = GenTicks.TicksGame + Props.cooldownTicks;
            }

            ExecuteExpireAction();
        }

        private void ExecuteExpireAction()
        {
            Pawn p = PawnOwner;
            try
            {
                // 通用奖励列表（统一走 QING_TraitRewardExecutor，如给Hediff/移除特性/心情等）
                // 在移除父状态之前执行，避免comp失效后无法访问Pawn
                if (Props.expireRewards != null && Props.expireRewards.Count > 0 && p != null)
                {
                    QING_TraitRewardExecutor.ExecuteRewardList(
                        Props.expireRewards, p, p, p.MapHeld ?? p.Map);
                }

                if (!Props.expireMessageKey.NullOrEmpty() && p != null)
                {
                    Messages.Message(Props.expireMessageKey.Translate(p.LabelShort),
                        p, MessageTypeDefOf.NeutralEvent);
                }

                switch (Props.expireAction)
                {
                    case LimitExpireAction.RemoveTraits:
                        DoRemoveTraits();
                        break;
                    case LimitExpireAction.GiveHediffsAndCleanup:
                        DoGiveExpireHediffs();
                        DoCleanup();
                        break;
                    case LimitExpireAction.RemoveParentHediff:
                        DoCleanup();
                        break;
                }

                if (Props.expireAction != LimitExpireAction.GiveHediffsAndCleanup)
                    DoGiveExpireHediffs();

                if (Props.removeParentHediffOnExpire)
                    DoCleanup();
                else if (Props.removeThisCompOnlyOnExpire)
                    DoRemoveSelfOnly();

                OnExpired();
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[限伤系统] 到期动作执行异常: {ex}");
            }
            finally
            {
                expireActionExecuted = true;
            }
        }

        private void DoRemoveTraits()
        {
            Pawn p = PawnOwner;
            if (p?.story?.traits == null) return;
            if (Props.traitDefNamesToRemove == null) return;

            for (int i = p.story.traits.allTraits.Count - 1; i >= 0; i--)
            {
                Trait t = p.story.traits.allTraits[i];
                foreach (string name in Props.traitDefNamesToRemove)
                {
                    if (t.def.defName == name)
                    {
                        p.story.traits.allTraits.RemoveAt(i);
                        break;
                    }
                }
            }
        }

        private void DoGiveExpireHediffs()
        {
            Pawn p = PawnOwner;
            if (p?.health == null) return;
            if (Props.hediffDefNamesToGiveOnExpire == null) return;

            foreach (string defName in Props.hediffDefNamesToGiveOnExpire)
            {
                HediffDef hd = DefDatabase<HediffDef>.GetNamedSilentFail(defName);
                if (hd != null)
                    p.health.AddHediff(hd);
            }
        }

        private void DoCleanup()
        {
            Pawn p = PawnOwner;
            if (p?.health == null || parent == null) return;
            if (Props.removeParentHediffOnExpire || Props.expireAction == LimitExpireAction.RemoveParentHediff)
                p.health.RemoveHediff(parent);
        }

        private void DoRemoveSelfOnly()
        {
            remainingCharges = 0;
            remainingChargesForMin = 0;
            cooldownUntilTick = GenTicks.TicksGame + 3600000 * 10;
        }

        #endregion

        #region 辅助：重置 / 格式化显示

        public void ResetAllCharges()
        {
            remainingCharges = Props.totalCharges;
            remainingChargesForMin = Props.totalChargesForMin;
            expireActionExecuted = false;
            perTriggerCooldownUntil = 0;
        }

        // ─────────────────────────────────────────────────────────
        // 【玩家侧短显示】Hediff 标签括号内内容（排版清晰版）
        // 规则：只显示已配置的内容，未配置一律不显示
        // 模块顺序：最大限伤值 → 最小限伤值 → 次数/冷却/恢复
        // 分隔符统一使用中文间隔号「 · 」
        // ─────────────────────────────────────────────────────────
        public override string CompLabelInBracketsExtra
        {
            get
            {
                if (!Props.showInLabel) return null;

                // 未配置任何限伤（最大/最小都没设）→ 整个括号内容不显示
                bool hasLimitConfig = Props.maxDamagePerHit > 0f || Props.minDamagePerHit > 0f;
                if (!hasLimitConfig) return null;

                StringBuilder sb = new();
                bool hasAny = false;

                // 主次数池是否被使用：最大限伤使用它；或最小限伤共用它
                bool mainPoolUsed = Props.maxDamagePerHit > 0f
                    || (Props.minDamagePerHit > 0f && !Props.separateChargesForMinLimit);

                // 模块1：最大限伤值（仅配置时显示）
                if (Props.maxDamagePerHit > 0f)
                {
                    sb.Append("QING_DamageLimiter_Label_MaxCap".Translate(Props.maxDamagePerHit.ToString("F0")));
                    hasAny = true;
                }
                // 模块2：最小限伤值（仅配置时显示）
                if (Props.minDamagePerHit > 0f)
                {
                    if (hasAny) sb.Append(" · ");
                    sb.Append("QING_DamageLimiter_Label_MinFloor".Translate(Props.minDamagePerHit.ToString("F0")));
                    hasAny = true;
                }

                // 模块3A：大冷却状态（优先显示；周期刷新模式不算大冷却）
                if (InBigCooldown)
                {
                    int remainTick = cooldownUntilTick - GenTicks.TicksGame;
                    if (hasAny) sb.Append(" · ");
                    sb.Append("QING_DamageLimiter_Label_BigCooldown".Translate(TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(remainTick)));
                }
                // 模块3B：小冷却状态
                else if (InPerTriggerCooldown)
                {
                    int remainTick = perTriggerCooldownUntil - GenTicks.TicksGame;
                    if (hasAny) sb.Append(" · ");
                    sb.Append("QING_DamageLimiter_Label_SmallCooldown".Translate(TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(remainTick)));
                }
                else
                {
                    // 模块3C：次数显示（仅显示与已配置限伤相关的次数池）
                    if (Props.totalCharges != -1 && mainPoolUsed)
                    {
                        if (hasAny) sb.Append(" · ");
                        sb.Append("QING_DamageLimiter_Label_Charges".Translate(remainingCharges, Props.totalCharges));
                        hasAny = true;
                    }
                    if (Props.minDamagePerHit > 0f
                        && Props.separateChargesForMinLimit
                        && Props.totalChargesForMin != -1)
                    {
                        if (hasAny) sb.Append(" · ");
                        sb.Append("QING_DamageLimiter_Label_MinCharges".Translate(remainingChargesForMin, Props.totalChargesForMin));
                        hasAny = true;
                    }
                    // 模块3D：渐进恢复提示（仅显示已配置且正在恢复的池）
                    if (mainPoolUsed
                        && Props.chargeRecoveryIntervalTicks > 0
                        && Props.totalCharges != -1
                        && remainingCharges < Props.totalCharges)
                    {
                        if (hasAny) sb.Append(" · ");
                        int remaining = Props.chargeRecoveryIntervalTicks
                                        - (GenTicks.TicksGame - lastChargeRecoveryTick);
                        if (remaining < 0) remaining = 0;
                        sb.Append("QING_DamageLimiter_Label_Recovering".Translate(TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(remaining)));
                        hasAny = true;
                    }
                    if (Props.minDamagePerHit > 0f
                        && Props.separateChargesForMinLimit
                        && Props.chargeRecoveryIntervalTicksForMin > 0
                        && Props.totalChargesForMin != -1
                        && remainingChargesForMin < Props.totalChargesForMin)
                    {
                        if (hasAny) sb.Append(" · ");
                        int remaining = Props.chargeRecoveryIntervalTicksForMin
                                        - (GenTicks.TicksGame - lastChargeRecoveryTickForMin);
                        if (remaining < 0) remaining = 0;
                        sb.Append("QING_DamageLimiter_Label_MinRecovering".Translate(TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(remaining)));
                        hasAny = true;
                    }
                }

                return sb.Length == 0 ? null : sb.ToString();
            }
        }

        // ─────────────────────────────────────────────────────────
        // 【玩家侧详细显示】Tooltip（分块）
        // 规则：只显示已配置的内容，未配置一律不显示（包括「就绪」状态）
        // ─────────────────────────────────────────────────────────
        public override string CompTipStringExtra
        {
            get
            {
                if (!Props.showInLabel) return null;
                StringBuilder sb = new();
                bool hasBlock = false;

                // 主次数池是否被使用：最大限伤使用它；或最小限伤共用它
                bool mainPoolUsed = Props.maxDamagePerHit > 0f
                    || (Props.minDamagePerHit > 0f && !Props.separateChargesForMinLimit);

                // ─── 块1：限伤数值（仅显示已配置项） ───
                if (Props.maxDamagePerHit > 0f)
                {
                    sb.AppendLine("QING_DamageLimiter_Tip_MaxCap".Translate(Props.maxDamagePerHit.ToString("F0")));
                    hasBlock = true;
                }
                if (Props.minDamagePerHit > 0f)
                {
                    sb.AppendLine("QING_DamageLimiter_Tip_MinFloor".Translate(Props.minDamagePerHit.ToString("F0")));
                    hasBlock = true;
                }

                // ─── 块2：次数显示（仅有限次数的已配置池） ───
                if (Props.totalCharges != -1 && mainPoolUsed)
                {
                    if (hasBlock) sb.AppendLine();
                    sb.AppendLine("QING_DamageLimiter_Tip_MaxCharges".Translate(remainingCharges, Props.totalCharges));
                    hasBlock = true;
                }
                if (Props.minDamagePerHit > 0f
                    && Props.separateChargesForMinLimit
                    && Props.totalChargesForMin != -1)
                {
                    if (hasBlock) sb.AppendLine();
                    sb.AppendLine("QING_DamageLimiter_Tip_MinCharges".Translate(remainingChargesForMin, Props.totalChargesForMin));
                    hasBlock = true;
                }

                // ─── 块3：运行时状态（大冷却 / 小冷却 / 渐进恢复；就绪不显示） ───
                if (InBigCooldown)
                {
                    if (hasBlock) sb.AppendLine();
                    int remainTick = cooldownUntilTick - GenTicks.TicksGame;
                    sb.AppendLine("QING_DamageLimiter_Tip_Status_BigCooldown".Translate());
                    sb.AppendLine("QING_DamageLimiter_Tip_Status_Cooldown_Remaining".Translate(TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(remainTick)));
                    hasBlock = true;
                }
                else if (InPerTriggerCooldown)
                {
                    if (hasBlock) sb.AppendLine();
                    int remainTick = perTriggerCooldownUntil - GenTicks.TicksGame;
                    sb.AppendLine("QING_DamageLimiter_Tip_Status_SmallCooldown".Translate());
                    sb.AppendLine("QING_DamageLimiter_Tip_Status_Cooldown_Remaining".Translate(TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(remainTick)));
                    hasBlock = true;
                }
                else
                {
                    // 渐进恢复：主次数池
                    bool recovering = false;
                    if (mainPoolUsed
                        && Props.chargeRecoveryIntervalTicks > 0
                        && Props.totalCharges != -1
                        && remainingCharges < Props.totalCharges)
                    {
                        if (hasBlock) sb.AppendLine();
                        sb.AppendLine("QING_DamageLimiter_Tip_Status_Recovering".Translate());
                        int remain = Props.chargeRecoveryIntervalTicks
                                     - (GenTicks.TicksGame - lastChargeRecoveryTick);
                        if (remain < 0) remain = 0;
                        sb.AppendLine("QING_DamageLimiter_Tip_Status_Recovering_MaxNext".Translate(TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(remain)));
                        sb.AppendLine("QING_DamageLimiter_Tip_Status_Recovering_MaxEvery".Translate(TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(Props.chargeRecoveryIntervalTicks)));
                        hasBlock = true;
                        recovering = true;
                    }
                    // 渐进恢复：最小限伤独立池
                    if (Props.minDamagePerHit > 0f
                        && Props.separateChargesForMinLimit
                        && Props.chargeRecoveryIntervalTicksForMin > 0
                        && Props.totalChargesForMin != -1
                        && remainingChargesForMin < Props.totalChargesForMin)
                    {
                        if (!recovering)
                        {
                            if (hasBlock) sb.AppendLine();
                            sb.AppendLine("QING_DamageLimiter_Tip_Status_Recovering".Translate());
                            hasBlock = true;
                        }
                        int remain = Props.chargeRecoveryIntervalTicksForMin
                                     - (GenTicks.TicksGame - lastChargeRecoveryTickForMin);
                        if (remain < 0) remain = 0;
                        sb.AppendLine("QING_DamageLimiter_Tip_Status_Recovering_MinNext".Translate(TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(remain)));
                        sb.AppendLine("QING_DamageLimiter_Tip_Status_Recovering_MinEvery".Translate(TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(Props.chargeRecoveryIntervalTicksForMin)));
                    }
                }

                // ─── 块4：伤害过滤（已配置才显示） ───
                bool hasFilter = false;
                if (Props.onlyWorkForDamageDefs != null && Props.onlyWorkForDamageDefs.Count > 0)
                {
                    if (hasBlock) sb.AppendLine();
                    sb.AppendLine("QING_DamageLimiter_Tip_Filter_Title".Translate());
                    sb.AppendLine("QING_DamageLimiter_Tip_Filter_Whitelist".Translate(string.Join(" / ", Props.onlyWorkForDamageDefs)));
                    hasFilter = true;
                    hasBlock = true;
                }
                if (Props.excludeDamageDefs != null && Props.excludeDamageDefs.Count > 0)
                {
                    if (!hasFilter)
                    {
                        if (hasBlock) sb.AppendLine();
                        sb.AppendLine("QING_DamageLimiter_Tip_Filter_Title".Translate());
                    }
                    sb.AppendLine("QING_DamageLimiter_Tip_Filter_Blacklist".Translate(string.Join(" / ", Props.excludeDamageDefs)));
                    hasBlock = true;
                }

                // ─── 块5：到期行为（已配置才显示） ───
                if (Props.expireAction != LimitExpireAction.DoNothing
                    || Props.removeParentHediffOnExpire
                    || Props.removeThisCompOnlyOnExpire
                    || Props.cooldownTicks > 0)
                {
                    if (hasBlock) sb.AppendLine();
                    sb.Append("QING_DamageLimiter_Tip_Expire_Title".Translate() + " ");
                    List<string> parts = [];
                    if (Props.cooldownTicks > 0)
                        parts.Add("QING_DamageLimiter_Tip_Expire_CooldownDays".Translate(TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(Props.cooldownTicks)));

                    switch (Props.expireAction)
                    {
                        case LimitExpireAction.RemoveTraits:
                            if (Props.traitDefNamesToRemove != null && Props.traitDefNamesToRemove.Count > 0)
                                parts.Add("QING_DamageLimiter_Tip_Expire_RemoveTraits".Translate(string.Join(",", Props.traitDefNamesToRemove)));
                            break;
                        case LimitExpireAction.GiveHediffsAndCleanup:
                            parts.Add("QING_DamageLimiter_Tip_Expire_GiveAndCleanup".Translate());
                            break;
                        case LimitExpireAction.RemoveParentHediff:
                            parts.Add("QING_DamageLimiter_Tip_Expire_RemoveSelf".Translate());
                            break;
                    }
                    if (Props.removeParentHediffOnExpire
                        && Props.expireAction != LimitExpireAction.RemoveParentHediff)
                        parts.Add("QING_DamageLimiter_Tip_Expire_FinalRemoveSelf".Translate());
                    if (Props.hediffDefNamesToGiveOnExpire != null && Props.hediffDefNamesToGiveOnExpire.Count > 0)
                        parts.Add("QING_DamageLimiter_Tip_Expire_GiveHediffs".Translate(string.Join(",", Props.hediffDefNamesToGiveOnExpire)));

                    if (parts.Count == 0)
                        sb.Append("QING_DamageLimiter_Tip_Expire_None".Translate());
                    else
                        sb.Append(string.Join(" → ", parts));
                    sb.AppendLine();
                    hasBlock = true;
                }

                return sb.Length == 0 ? null : sb.ToString().TrimEndNewlines();
            }
        }

        #endregion

        // 只读面板接口，复用现有状态。
        internal int PanelCharges => remainingCharges;
        internal int PanelCooldown => cooldownUntilTick - GenTicks.TicksGame;
    }

    /// <summary>
    /// 限伤组件查找缓存 —— 把 Patch_限伤系统 每次受击的
    /// O(hediff 数 × comp 数) 全量扫描 + List 分配，降为按 Pawn 的缓存查找。
    ///
    /// 【为什么需要】
    /// Pawn.PreApplyDamage 在战斗中调用极其频繁（每次伤害实例都会触发），
    /// 而绝大多数 Pawn 身上根本没有限伤组件。原实现每次都遍历整份 hediffs、
    /// 命中时还要 new List。
    ///
    /// 【三层保险（与 Qing_EventCounterCache 同一套设计）】
    ///   第一层 · 主动失效：组件的 CompPostPostAdd / CompPostPostRemoved 调用 Invalidate。
    ///   第二层 · 引用校验：缓存条目记住构建时的 HediffSet 引用与 hediff 数量
    ///            （读档时 Scribe 直接填 hediffs 列表，绕过 PostAdd，靠这一层兜住）。
    ///   第三层 · 抽查校验：确认缓存里每个 comp 仍挂在这个 Pawn 身上。
    ///
    /// 【零分配】
    /// 没有限伤组件的 Pawn 共享同一个静态空列表；命中时直接返回缓存列表。
    /// 调用方只读遍历，不得修改返回的列表。
    /// </summary>
    internal static class Qing_DamageLimiterCache
    {
        /// <summary>共享空列表（无组件时返回，避免每次分配）</summary>
        private static readonly List<HediffComp_DamageLimiter> Empty = [];

        /// <summary>缓存条目近似计数（供缓存统计面板显示）</summary>
        private static int entryCount;

        /// <summary>全局纪元号：Clear 时 +1，使既有缓存条目立即逻辑失效</summary>
        private static int cacheEpoch;

        /// <summary>Pawn → 缓存条目（键为弱引用，Pawn 被回收后自动消失）</summary>
        private static readonly object syncRoot = new();
        private static readonly ConditionalWeakTable<Pawn, CacheEntry> cache = new();

        /// <summary>
        /// 接入 CacheRegistry 的统一清理生命周期
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "Qing_DamageLimiterCache";

            public override int ItemCount
            {
                get { lock (syncRoot) return entryCount; }
            }

            /// <summary>作用域：GameState —— 缓存跟随角色的 hediff 集合，读档会换成新的 HediffSet</summary>
            public override CacheScope Scope => CacheScope.GameState;

            /// <summary>清理优先级：106 —— 角色级轻量缓存，紧随 Qing_EventCounterCache(105)</summary>
            public override int ClearPriority => 106;

            public override void Clear()
            {
                lock (syncRoot)
                {
                    cache.Clear();
                    cacheEpoch++;
                    entryCount = 0;
                }
            }

            public override void Refresh()
            {
                Clear();
            }
        }

        /// <summary>
        /// 取指定 Pawn 身上的全部限伤组件。
        /// 返回值是缓存内部持有的列表实例，调用方只读遍历，不得增删或排序。
        /// </summary>
        internal static List<HediffComp_DamageLimiter> GetLimiters(Pawn pawn)
        {
            lock (syncRoot)
            {
                if (pawn?.health?.hediffSet == null)
                    return Empty;

                HediffSet set = pawn.health.hediffSet;

                if (cache.TryGetValue(pawn, out CacheEntry entry) && entry.IsStillValid(pawn, set))
                {
                    CacheManagerImpl.Instance.RecordHit();
                    return entry.Comps;
                }

                CacheManagerImpl.Instance.RecordMiss();
                List<HediffComp_DamageLimiter> built = Build(set);

                // 更新与失效、清空在同一把锁内，替换现有条目不增加计数。
                cache.AddOrUpdate(pawn, new CacheEntry(set, built, cacheEpoch));
                if (entry == null)
                    entryCount++;

                return built;
            }
        }

        /// <summary>
        /// 让指定 Pawn 的缓存失效，下次受击重新扫描
        /// </summary>
        internal static void Invalidate(Pawn pawn)
        {
            lock (syncRoot)
            {
                if (pawn != null && cache.Remove(pawn))
                    entryCount--;
            }
        }

        /// <summary>
        /// 扫描一个 Pawn 身上全部限伤组件（与原 Prefix 的收集条件逐条一致）
        /// </summary>
        private static List<HediffComp_DamageLimiter> Build(HediffSet set)
        {
            List<HediffComp_DamageLimiter> result = [];

            List<Hediff> hediffs = set?.hediffs;
            if (hediffs == null)
                return result;

            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff h = hediffs[i];
                if (h is not HediffWithComps hwc || hwc.comps == null)
                    continue;

                for (int j = 0; j < hwc.comps.Count; j++)
                {
                    if (hwc.comps[j] is HediffComp_DamageLimiter comp)
                        result.Add(comp);
                }
            }

            return result;
        }

        /// <summary>
        /// 缓存条目：组件列表 + 构建时的现场快照
        /// </summary>
        private sealed class CacheEntry
        {
            internal readonly List<HediffComp_DamageLimiter> Comps;

            private readonly HediffSet ownerSet;

            private readonly int hediffCountAtBuild;

            private readonly int epochAtBuild;

            internal CacheEntry(HediffSet set, List<HediffComp_DamageLimiter> comps, int epoch)
            {
                ownerSet = set;
                hediffCountAtBuild = set?.hediffs?.Count ?? 0;
                epochAtBuild = epoch;
                Comps = comps;
            }

            internal bool IsStillValid(Pawn pawn, HediffSet set)
            {
                // 第零层（软清空）：全局纪元变化说明缓存被整体清理过
                if (epochAtBuild != cacheEpoch)
                    return false;

                // 第二层：HediffSet 被替换（读档）或 hediff 数量变化
                if (!ReferenceEquals(ownerSet, set))
                    return false;

                if (hediffCountAtBuild != (set?.hediffs?.Count ?? 0))
                    return false;

                // 第三层：抽查每个组件是否仍挂在这个 Pawn 身上
                for (int i = 0; i < Comps.Count; i++)
                {
                    HediffComp_DamageLimiter comp = Comps[i];
                    if (comp == null || comp.parent == null || !ReferenceEquals(comp.parent.pawn, pawn))
                        return false;
                }

                return true;
            }
        }
    }
}
