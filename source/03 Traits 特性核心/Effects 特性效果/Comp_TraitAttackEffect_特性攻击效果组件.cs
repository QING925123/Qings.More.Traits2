using System;
using System.Collections.Generic;
using QING_Traits.CacheSystem;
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
    public partial class CompTraitAttackEffect(CompProperties_TraitAttackEffect props)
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
            => ApplyFromTrait(target, instigator, isMeleeAttack, damageAmount, null, AttackSequence.Next());

        // 共享组件不能缓存本次来源，直接沿调用链传递特性标识。
        internal bool ApplyFromTrait(Pawn target, Pawn instigator, bool isMeleeAttack, float damageAmount, string sourceTrait, int attackSerial)
        {
            if (target == null || instigator == null || this.props == null || target.Dead)
            {
                return false;
            }

            // 顺手清理长期闲置的计数/冷却条目（内部有 2500 tick 门控，开销可忽略）
            // 修复：静态字典原本只写不删，长期存档下会持续增长
            CleanupStaleState();

            bool anyEffectApplied = false;

            for (int i = 0; i < this.props.hediffEffects.Count; i++)
            {
                HediffEffectConfig config = this.props.hediffEffects[i];
                if (target.Dead)
                {
                    break;
                }

                if (!PassesBasicFilters(target, instigator, config, isMeleeAttack))
                {
                    continue;
                }

                var roll = new AttackRoll(instigator.thingIDNumber, attackSerial, sourceTrait, i, config.chanceGroup);
                if (config.hitCountThreshold > 0)
                {
                    // ===== 阈值模式：累计命中次数，满阈值触发 =====
                    if (TryTriggerThresholdEffect(target, instigator, config, roll))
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
                                if (roll.Passes(target, config.chance))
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
                                if (roll.Passes(target, config.chance))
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
                                if (roll.Passes(target, config.chance))
                                {
                                    if (TryLifeSteal(target, instigator, config, damageAmount))
                                    {
                                        QingPassiveFxAPI.Play(sourceTrait, instigator, target);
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
                                if (roll.Passes(target, config.chance))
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
                                if (roll.Passes(target, config.chance))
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
                            if (this.ShouldApplyEffect(target, instigator, config, isMeleeAttack, roll))
                            {
                                if (this.ApplyHediffEffect(target, instigator, config, roll.EffectIndex))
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
    }
}
