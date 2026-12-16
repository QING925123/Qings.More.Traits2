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
    /// <summary>
    /// 通用特性攻击效果处理器
    /// 用于特性在攻击时对目标施加Hediff效果
    /// 支持命中计数累计 → 达到阈值后触发特殊效果（如落雷）
    /// </summary>
    /// <remarks>
    /// 实例生命周期说明：
    /// 旧实现由 PatchManager_Combat / Qing_EventManager 在每次攻击时 new 一个新实例，
    /// 因此计数器和冷却字典必须使用 static 才能在多次攻击之间共享状态。
    /// V2.2 起外部调用点统一通过 GetFor(props) 复用实例（组件本身无状态，只有只读 props），
    /// 但静态字典的设计依然保留——它承担的是"跨角色、跨战斗的计数/冷却状态"，
    /// 并新增了时间戳清理与切存档重置，避免长期存档中字典无限增长与跨存档串味。
    /// </remarks>
    /// <param name="props">配置属性</param>
    public class CompTraitAttackEffect(CompProperties_TraitAttackEffect props)
    {
        #region ICacheManager 桥接实现

        /// <summary>
        /// ICacheManager 桥接（1.7 新增，S3 修复）
        ///
        /// globalHitCounters / globalCooldowns 的键都含 (attackerId, targetId, effectKey)，
        /// 而 thingIDNumber 在新存档中会被重用 —— 不清理就会「串味」（新档第一刀打出本该
        /// 第五刀才触发的效果）。它们此前完全在缓存体系之外，只靠 GameComponent_HediffExtension
        /// 里两处手工调用 ResetRuntimeState() 兜底，漏调无任何提示。
        /// 登记进体系后随 ClearAllCaches 执行，且在设置面板可见。
        /// 注：instanceCache 是「CompProperties 实例 → 无状态处理器」的 Def 级复用缓存，
        /// 与存档无关，因此不纳入清理范围，ItemCount 也不计入。
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "TraitAttackEffectRuntime";

            public override int ItemCount => globalHitCounters.Count + globalCooldowns.Count;

            /// <summary>
            /// 作用域：GameState —— 键含 thingIDNumber，跨档必须清空
            /// </summary>
            public override CacheScope Scope => CacheScope.GameState;

            public override int ClearPriority => 112;

            /// <summary>
            /// 不统计命中率：这是运行时战斗状态，没有「命中/未命中」语义
            /// </summary>
            public override bool TracksStatistics => false;

            public override void Clear() => ResetRuntimeState();
        }

        #endregion

        #region 静态计数器（跨实例共享）

        /// <summary>
        /// 计数器条目：命中次数 + 最后更新时间
        /// 
        /// 为什么要记录时间戳？
        /// 旧实现只有 count，条目一旦写入就永远不会被回收；
        /// key 里含 thingIDNumber，长期存档下字典会随战斗次数持续增长。
        /// 记录时间戳后即可定期清理长期不活跃的条目。
        /// </summary>
        private struct CounterEntry
        {
            public int count;
            public int tick;
        }

        /// <summary>
        /// 冷却条目：上次触发 tick + 冷却时长
        /// 
        /// 记录冷却时长是为了在清理时判断"何时可以安全丢弃"，
        /// 避免清理掉一个仍在生效的长冷却记录导致冷却提前失效。
        /// </summary>
        private struct CooldownEntry
        {
            public int lastTick;
            public int cooldown;
        }

        /// <summary>
        /// 全局命中计数器
        /// Key: (攻击者ID, 目标ID, 效果标识)
        /// Value: 当前累计命中次数 + 最后更新 tick
        ///
        /// 使用静态字典确保跨实例的计数持续累加
        /// （外部调用点通过 GetFor 复用同一实例，但状态依然设计为静态共享）
        /// </summary>
        private static readonly Dictionary<(int attackerId, int targetId, string effectKey), CounterEntry> globalHitCounters = [];

        /// <summary>
        /// 全局冷却记录
        /// Key: (攻击者ID, 目标ID, 效果标识)
        /// Value: 上次施加效果的tick + 冷却时长
        /// 同样使用 static 解决实例不持久的问题
        /// </summary>
        private static readonly Dictionary<(int attackerId, int targetId, string effectKey), CooldownEntry> globalCooldowns = [];

        /// <summary>
        /// 闲置条目清理阈值（tick）
        /// 2500 tick ≈ 游戏内 1 小时；超过该时间未更新的计数/冷却条目视为可回收
        /// </summary>
        private const int STALE_ENTRY_TICKS = 2500;

        /// <summary>
        /// 上次执行清理的 tick（-1 表示尚未清理过）
        /// </summary>
        private static int lastCleanupTick = -1;

        /// <summary>
        /// 清理用的临时键缓冲（静态复用，避免每次清理都分配 List）
        /// </summary>
        private static readonly List<(int attackerId, int targetId, string effectKey)> staleKeyBuffer = [];

        /// <summary>
        /// 组件实例缓存
        /// 
        /// 优化说明：
        /// 原实现每次攻击都会 new 一个 CompTraitAttackEffect（战斗中每秒可能数十次），
        /// 而本组件是无状态处理器（只有只读的 props 字段），
        /// 因此按 Def 上的 CompProperties 单例对象缓存并复用实例，消除这部分战斗期 GC 压力。
        /// </summary>
        /// 说明：键按对象身份比较。直接使用 BCL 的 System.Collections.Generic.ReferenceEqualityComparer，
        /// 其内部实现即 ReferenceEquals + RuntimeHelpers.GetHashCode，与 net472 时代的自研比较器逐字等价。
        /// 1.7 程序集内不存在同名类型（DecompilerServer search_types 已核实），无命名冲突。
        private static readonly Dictionary<CompProperties_TraitAttackEffect, CompTraitAttackEffect> instanceCache
            = new Dictionary<CompProperties_TraitAttackEffect, CompTraitAttackEffect>(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// 获取（或创建）指定配置对应的处理器实例
        /// 供 PatchManager_Combat / Qing_EventManager 等外部调用点复用
        /// </summary>
        /// <param name="props">特性上的攻击效果配置（Def 级单例对象）</param>
        /// <returns>可复用的处理器实例；props 为 null 时返回 null</returns>
        public static CompTraitAttackEffect GetFor(CompProperties_TraitAttackEffect props)
        {
            if (props == null)
                return null;

            if (!instanceCache.TryGetValue(props, out CompTraitAttackEffect comp))
            {
                comp = new CompTraitAttackEffect(props);
                instanceCache[props] = comp;
            }

            return comp;
        }

        /// <summary>
        /// 获取或递增命中计数器
        /// </summary>
        private int GetAndIncrementHitCounter(int attackerId, int targetId, string effectKey)
        {
            var key = (attackerId, targetId, effectKey);
            globalHitCounters.TryGetValue(key, out CounterEntry entry);
            entry.count++;
            entry.tick = Find.TickManager.TicksGame;
            globalHitCounters[key] = entry;
            return entry.count;
        }

        /// <summary>
        /// 重置指定组合的命中计数器
        /// </summary>
        private void ResetHitCounter(int attackerId, int targetId, string effectKey)
        {
            globalHitCounters.Remove((attackerId, targetId, effectKey));
        }

        /// <summary>
        /// 检查并更新冷却
        /// </summary>
        private bool CheckCooldown(int attackerId, int targetId, string effectKey, int cooldownTicks)
        {
            if (cooldownTicks <= 0) return true; // 无冷却

            int now = Find.TickManager.TicksGame;
            var key = (attackerId, targetId, effectKey);

            if (globalCooldowns.TryGetValue(key, out CooldownEntry entry))
            {
                if (now - entry.lastTick < cooldownTicks)
                    return false; // 冷却中
            }

            globalCooldowns[key] = new CooldownEntry { lastTick = now, cooldown = cooldownTicks };
            return true;
        }

        /// <summary>
        /// 清理长期闲置的计数/冷却条目
        /// 
        /// 门控：每 STALE_ENTRY_TICKS 最多真正执行一次，因此可以放心地在每次攻击时调用。
        /// 这是修复"静态字典只写不删、长期存档持续增长"问题的核心。
        /// </summary>
        public static void CleanupStaleState()
        {
            // 【1.7】Find.TickManager 是 `=> Current.Game.tickManager`，`?.` 保护不到 Current.Game；
            // GenTicks.TicksGame 内部已做完整判空（无游戏时返回 0），是 1.7 的安全取刻写法。
            int now = GenTicks.TicksGame;

            // 门控：避免每次攻击都遍历字典
            if (lastCleanupTick >= 0 && now - lastCleanupTick < STALE_ENTRY_TICKS)
                return;

            lastCleanupTick = now;

            // 1. 清理闲置的命中计数
            if (globalHitCounters.Count > 0)
            {
                staleKeyBuffer.Clear();
                foreach (var kvp in globalHitCounters)
                {
                    if (now - kvp.Value.tick >= STALE_ENTRY_TICKS)
                        staleKeyBuffer.Add(kvp.Key);
                }

                for (int i = 0; i < staleKeyBuffer.Count; i++)
                    globalHitCounters.Remove(staleKeyBuffer[i]);
            }

            // 2. 清理已经失效的冷却记录
            if (globalCooldowns.Count > 0)
            {
                staleKeyBuffer.Clear();
                foreach (var kvp in globalCooldowns)
                {
                    // 冷却时长可能远大于闲置阈值（例如整天的技能冷却），
                    // 取两者较大值作为"可安全丢弃"的门槛，确保清理不会让冷却提前失效
                    int keepTicks = kvp.Value.cooldown > STALE_ENTRY_TICKS
                        ? kvp.Value.cooldown
                        : STALE_ENTRY_TICKS;

                    if (now - kvp.Value.lastTick >= keepTicks)
                        staleKeyBuffer.Add(kvp.Key);
                }

                for (int i = 0; i < staleKeyBuffer.Count; i++)
                    globalCooldowns.Remove(staleKeyBuffer[i]);
            }
        }

        /// <summary>
        /// 重置全部运行时静态状态
        /// 
        /// 由 GameComponent_HediffExtension 在 新游戏 / 读档 时调用：
        /// thingIDNumber 在新存档中会被重用，若不清理，
        /// 旧存档残留的命中计数与冷却会"串味"到新存档的同 ID 角色身上。
        /// </summary>
        public static void ResetRuntimeState()
        {
            globalHitCounters.Clear();
            globalCooldowns.Clear();
            staleKeyBuffer.Clear();
            lastCleanupTick = -1;
            // 同步清空战斗管理模块的特性攻击效果表，防止跨存档持有旧 TraitDef
            PatchSystem.Combat.PatchManager_Combat_战斗管理.ClearAttackEffectMap();
        }

        #endregion

        /// <summary>
        /// 配置属性
        /// </summary>
        private readonly CompProperties_TraitAttackEffect props = props;

        /// <summary>
        /// 尝试对目标施加Hediff效果
        /// 支持两种模式：
        /// 1. 传统模式（hitCountThreshold == 0）：每次命中应用Hediff
        /// 2. 阈值模式（hitCountThreshold > 0）：累计命中次数，达到阈值后触发特殊效果
        /// </summary>
        /// <param name="target">目标Pawn</param>
        /// <param name="instigator">攻击者</param>
        /// <param name="isMeleeAttack">是否为近战攻击</param>
        /// <returns>是否成功施加了至少一个效果</returns>
        public bool TryApplyEffects(Pawn target, Pawn instigator, bool isMeleeAttack, float damageAmount = 0f)
        {
            if (target == null || instigator == null || this.props == null || target.Dead)
            {
                return false;
            }

            // 顺手清理长期闲置的计数/冷却条目（内部有 2500 tick 门控，开销可忽略）
            // 修复：静态字典原本只写不删，长期存档下会持续增长
            CleanupStaleState();

            bool anyEffectApplied = false;

            foreach (HediffEffectConfig config in this.props.hediffEffects)
            {
                if (target.Dead)
                {
                    break;
                }

                if (!PassesBasicFilters(target, instigator, config, isMeleeAttack))
                {
                    continue;
                }

                if (config.hitCountThreshold > 0)
                {
                    // ===== 阈值模式：累计命中次数，满阈值触发 =====
                    if (TryTriggerThresholdEffect(target, instigator, config))
                    {
                        anyEffectApplied = true;
                    }
                }
                else
                {
                    switch (config.effectType)
                    {
                        case TraitAttackEffectType.DropEquipment:
                            // ===== 打落武器模式：直接概率判定 =====
                            // 不涉及Hediff，仅判断概率和目标是否有武器
                            try
                            {
                                if (MPSafeRandom.Value(target, "DropEquipment") <= config.chance)
                                {
                                    if (TryDropTargetEquipment(target, instigator))
                                    {
                                        anyEffectApplied = true;
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                LogUtil.WarningOnce($"打落武器随机判定异常: {ex}", 694207);
                            }
                            break;

                        case TraitAttackEffectType.DropRandomEquipment:
                            // ===== 随机打落武器或护甲模式 =====
                            try
                            {
                                if (MPSafeRandom.Value(target, "DropRandomEquipment") <= config.chance)
                                {
                                    if (TryDropRandomEquipment(target, instigator))
                                    {
                                        anyEffectApplied = true;
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                LogUtil.WarningOnce($"随机缴械异常: {ex}", 694208);
                            }
                            break;

                        case TraitAttackEffectType.LifeSteal:
                            // ===== 吸血模式：造成伤害后回复自身生命值 =====
                            try
                            {
                                if (MPSafeRandom.Value(instigator, "LifeSteal") <= config.chance)
                                {
                                    if (TryLifeSteal(target, instigator, config, damageAmount))
                                    {
                                        anyEffectApplied = true;
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                LogUtil.WarningOnce($"吸血效果异常: {ex}", 694209);
                            }
                            break;

                        case TraitAttackEffectType.Knockback:
                            // ===== 击退模式：将目标推开并附加眩晕 =====
                            try
                            {
                                if (MPSafeRandom.Value(target, "Knockback") <= config.chance)
                                {
                                    if (TryKnockback(target, instigator, config))
                                    {
                                        anyEffectApplied = true;
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                LogUtil.WarningOnce($"击退效果异常: {ex}", 694210);
                            }
                            break;

                        case TraitAttackEffectType.IgniteFire:
                            // ===== 点火模式：让目标着火（原版火焰机制） =====
                            try
                            {
                                if (MPSafeRandom.Value(target, "IgniteFire") <= config.chance)
                                {
                                    if (TryIgniteFire(target, instigator, config))
                                    {
                                        anyEffectApplied = true;
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                LogUtil.WarningOnce($"点火效果异常: {ex}", 694211);
                            }
                            break;

                        default:
                            // ===== Hediff模式（默认）：每次命中按概率触发 =====
                            if (this.ShouldApplyEffect(target, instigator, config, isMeleeAttack))
                            {
                                if (this.ApplyHediffEffect(target, instigator, config))
                                {
                                    anyEffectApplied = true;
                                }
                            }
                            break;
                    }
                }
            }

            return anyEffectApplied;
        }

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

            // 冷却记录已由 CheckCooldown 统一管理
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
                // 联机兼容：替换 RandomElement（context 与上面的概率判定区分开，避免同 tick 同种子）
                return MPSafeRandom.SelectFromList(importantParts, target, "ImportantPartPick");
            }

            // 联机兼容：替换 RandomElement
            return MPSafeRandom.SelectFromList(availableParts, target, "AvailablePartPick");
        }

        /// <summary>
        /// 尝试打落目标的主武器
        /// 使用原版 pawn.equipment.TryDropEquipment API
        /// </summary>
        /// <param name="target">目标Pawn</param>
        /// <param name="instigator">攻击者</param>
        /// <returns>是否成功打落武器</returns>
        private bool TryDropTargetEquipment(Pawn target, Pawn instigator)
        {
            // 目标必须有装备追踪器且必须有主武器
            if (target.equipment == null || target.equipment.Primary == null)
            {
                return false;
            }

            ThingWithComps weapon = target.equipment.Primary;

            // 尝试掉落武器到目标当前位置
            if (target.equipment.TryDropEquipment(weapon, out ThingWithComps droppedWeapon, target.Position))
            {
                // 掉落成功，发送通知消息
                Messages.Message(
                    "QING_DisarmedByAttacker".Translate(
                        instigator.Named("PAWN"),
                        target.Named("VICTIM"),
                        droppedWeapon.Named("WEAPON")
                    ),
                    target,
                    MessageTypeDefOf.NeutralEvent
                );
                return true;
            }

            return false;
        }

        /// <summary>
        /// 尝试随机打落目标一件装备（武器或护甲）
        /// 优先收集所有可掉落装备（武器 + 非绑定护甲），随机选择一件进行掉落
        /// 绑定状态（Locked）的护甲不会被选中
        /// </summary>
        /// <param name="target">目标Pawn</param>
        /// <param name="instigator">攻击者</param>
        /// <returns>是否成功打落装备</returns>
        private bool TryDropRandomEquipment(Pawn target, Pawn instigator)
        {
            // 构建可掉落装备列表
            List<Thing> droppableItems = [];

            // 1. 主武器（如果有）
            if (target.equipment?.Primary != null)
            {
                droppableItems.Add(target.equipment.Primary);
            }

            // 2. 所有非绑定的护甲
            if (target.apparel != null)
            {
                foreach (Apparel ap in target.apparel.WornApparel)
                {
                    if (!target.apparel.IsLocked(ap))
                    {
                        droppableItems.Add(ap);
                    }
                }
            }

            // 没有可掉落的装备
            if (droppableItems.Count == 0)
            {
                return false;
            }

            // 随机选择一件（联机兼容：替换 RandomElement）
            Thing selected = MPSafeRandom.SelectFromList(droppableItems, target, "DropRandomEquipmentPick");

            bool dropped = false;
            Thing droppedThing = null;

            // ⚠️ 注意：Apparel 继承自 ThingWithComps，必须先检查 Apparel
            if (selected is Apparel apparel)
            {
                // 打落护甲
                if (target.apparel.TryDrop(apparel, out Apparel droppedApparel, target.Position))
                {
                    dropped = true;
                    droppedThing = droppedApparel;
                }
            }
            else if (selected is ThingWithComps weapon)
            {
                // 打落武器
                if (target.equipment.TryDropEquipment(weapon, out ThingWithComps droppedWeapon, target.Position))
                {
                    dropped = true;
                    droppedThing = droppedWeapon;
                }
            }

            if (dropped && droppedThing != null)
            {
                Messages.Message(
                    "QING_DisarmedByAttacker".Translate(
                        instigator.Named("PAWN"),
                        target.Named("VICTIM"),
                        droppedThing.Named("WEAPON")
                    ),
                    target,
                    MessageTypeDefOf.NeutralEvent
                );
            }

            return dropped;
        }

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

        /// <summary>
        /// 击退效果：将目标推开一定距离并附加眩晕
        /// 
        /// 实现参考 VEF 的 DamageWorker_PushBackAttackMelee
        /// 核心逻辑：
        /// 1. 收集目标周围指定距离的所有格子
        /// 2. 过滤掉不可行走、无视线、朝向不对的格子
        /// 3. 随机选一个合法格子传送目标
        /// 4. 中断目标的寻路和任务
        /// 5. 可选附加眩晕
        /// </summary>
        /// <param name="target">被击退的目标</param>
        /// <param name="instigator">攻击者</param>
        /// <param name="config">效果配置</param>
        /// <returns>是否成功击退</returns>
        private bool TryKnockback(Pawn target, Pawn instigator, HediffEffectConfig config)
        {
            // ========== 基础防御性检查 ==========
            if (target == null || target.Dead || target.Downed)
            {
                return false;
            }

            if (instigator == null || instigator.Dead)
            {
                return false;
            }

            if (target.Map == null || !target.Spawned)
            {
                return false;
            }

            // 击退距离必须大于0
            if (config.knockbackDistance <= 0)
            {
                return false;
            }

            // ========== 收集并筛选可击退的格子 ==========
            float knockDist = config.knockbackDistance;

            // 如果当前距离小于击退距离，用当前距离（避免推得比攻击距离还远导致方向错乱）
            float currentDist = instigator.Position.DistanceTo(target.Position);
            if (currentDist < knockDist)
            {
            }

            // 构建合法格子列表
            List<IntVec3> validCells = [];

            // 遍历目标周围的格子（半径 = 击退距离 + 1，容错）
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(target.Position, knockDist + 1f, true))
            {
                // 必须在目标一定距离外（避免退到原地或太近）
                float distToTarget = cell.DistanceTo(target.Position);
                if (distToTarget < knockDist - 0.5f)
                {
                    continue;
                }

                // 必须可行走
                if (!cell.Walkable(target.Map))
                {
                    continue;
                }

                // 必须有视线（避免穿墙击退）
                if (!GenSight.LineOfSight(target.Position, cell, target.Map))
                {
                    continue;
                }

                // 如果配置为"远离攻击者方向"，做方向检查
                if (config.knockbackAwayFromAttacker)
                {
                    float distFromAttackerToTarget = instigator.Position.DistanceTo(target.Position);
                    float distFromAttackerToCell = instigator.Position.DistanceTo(cell);

                    // 候选格子到攻击者的距离必须 >= 目标到攻击者的距离
                    // 即：被推得离攻击者更远
                    if (distFromAttackerToCell < distFromAttackerToTarget - 0.1f)
                    {
                        continue;
                    }
                }

                // 通过所有检查，加入合法列表
                validCells.Add(cell);
            }

            // 没有合法格子，无法击退
            if (validCells.Count == 0)
            {
                return false;
            }

            // ========== 执行击退 ==========
            // 随机选一个格子（使用确定性随机，联机兼容）
            IntVec3 destination = MPSafeRandom.SelectFromList(validCells, target, "KnockbackCellPick");

            // 记录旧位置用于特效
            _ = target.Position;

            // 直接设置位置（真正的位移）
            target.Position = destination;

            // 中断寻路
            target.pather?.StopDead();

            // 中断所有任务
            target.jobs?.StopAll(false, true);

            // 附加眩晕
            if (config.knockbackStunTicks > 0 && target.stances?.stunner != null)
            {
                target.stances.stunner.StunFor(config.knockbackStunTicks, instigator, false, true);
            }

            // ========== 视觉特效 ==========
            if (config.knockbackShowFleck && target.Spawned)
            {
                // 气浪特效
                FleckMaker.ThrowAirPuffUp(target.DrawPos, target.Map);
            }

            return true;
        }

        /// <summary>
        /// 点火效果：让目标着火（原版火焰机制）
        ///
        /// 调用原版 FireUtility.TryAttachFire：
        /// - 给目标挂上一个 Fire 附着物（ThingDefOf.Fire），火焰大小由 fireSize 控制
        /// - 原版 API 内部已自动处理：
        ///   1. CanEverAttachFire 检查（不可燃目标自动跳过）
        ///   2. 已着火检查（目标已着火时不会重复叠加）
        ///   3. 对 Pawn 会中断其当前任务并计入"着火次数"记录
        /// - 参考实用特性模组"炎噬"（PP_FlameTouch）的实现方式
        /// </summary>
        /// <param name="target">被点火的目标</param>
        /// <param name="instigator">攻击者（点火者）</param>
        /// <param name="config">效果配置</param>
        /// <returns>是否成功触发点火</returns>
        private bool TryIgniteFire(Pawn target, Pawn instigator, HediffEffectConfig config)
        {
            // ========== 基础防御性检查 ==========
            if (target == null || target.Dead)
            {
                return false;
            }

            // 目标必须已生成且在地图上（否则无法附着 Fire）
            if (!target.Spawned || target.Map == null)
            {
                return false;
            }

            // ========== 执行点火 ==========
            // 原版 API 内部已检查可燃性和是否已着火，这里直接调用
            FireUtility.TryAttachFire(target, config.fireSize, instigator);
            return true;
        }
    }
}
