using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性健康状态运行时实例（新框架）
    /// 每个拥有 TraitHediffExtension 的角色对应一个独立实例
    /// 负责持续检查条件并管理健康状态的生命周期
    /// </summary>
    public class TraitHediffRuntimeInstance
    {
        /// <summary>
        /// 拥有特性的角色
        /// </summary>
        public Pawn pawn;

        /// <summary>
        /// 特性定义
        /// </summary>
        public TraitDef traitDef;

        /// <summary>
        /// 健康状态扩展配置
        /// </summary>
        public TraitHediffExtension extension;

        /// <summary>
        /// 记录此实例影响的所有角色（用于范围效果）
        /// Key: HediffDef, Value: 受影响的角色集合
        /// </summary>
        private readonly Dictionary<HediffDef, HashSet<Pawn>> affectedPawns = [];

        /// <summary>
        /// 击杀记录：HediffDef -> 击杀时的游戏Tick
        /// </summary>
        private readonly Dictionary<HediffDef, int> lastKillTicks = [];

        /// <summary>
        /// 周期触发记录：HediffDef -> 上次触发的游戏Tick
        /// </summary>
        private readonly Dictionary<HediffDef, int> lastIntervalTicks = [];

        /// <summary>
        /// 构造函数
        /// </summary>
        public TraitHediffRuntimeInstance(Pawn pawn, TraitDef traitDef, TraitHediffExtension extension)
        {
            this.pawn = pawn;
            this.traitDef = traitDef;
            this.extension = extension;
        }

        /// <summary>
        /// 核心逻辑：检查并应用健康状态
        /// </summary>
        /// <param name="isForced">是否强制检查（特性刚添加时）</param>
        public void Tick(bool isForced = false)
        {
            if (pawn == null || pawn.Dead || extension?.hediffApplications == null) return;

            // 1. 清理已失效的受影响目标
            CleanupAffectedPawns();

            // 2. 遍历每个健康状态配置
            foreach (var config in extension.hediffApplications)
            {
                if (config?.hediffDef == null) continue;

                // 检查是否是自管理健康状态
                bool isSelfManaged = IsSelfManagedHediff(config.hediffDef);

                // 对于自管理健康状态，框架不管理生命周期
                if (isSelfManaged)
                {
                    if (!pawn.health.hediffSet.HasHediff(config.hediffDef))
                    {
                        ApplyToPawn(pawn, config);
                    }
                    continue;
                }

                // 3. 根据配置类型执行不同逻辑
                if (config.IsIntervalMode)
                {
                    // 周期触发模式
                    HandleIntervalTrigger(config);
                }
                else if (config.activateOnKill)
                {
                    // 击杀触发模式
                    HandleKillTrigger(config, isForced);
                }
                else if (config.IsRadiusEffect)
                {
                    // 光环/范围模式
                    HandleRadiusEffect(config, isForced);
                }
                else if (config.affectSelf)
                {
                    // 常规模式（自身效果）
                    HandleSelfEffect(config, isForced);
                }
            }
        }

        #region 效果处理

        /// <summary>
        /// 处理周期触发效果
        /// </summary>
        private void HandleIntervalTrigger(HediffApplicationConfig config)
        {
            int currentTick = GenTicks.TicksGame;

            // 获取上次触发时间，如果没有则初始化为当前时间
            if (!lastIntervalTicks.TryGetValue(config.hediffDef, out int lastTick))
            {
                lastIntervalTicks[config.hediffDef] = currentTick;
                return;
            }

            // 检查是否到达触发间隔
            if (currentTick - lastTick < config.intervalTicks) return;

            // 更新触发时间
            lastIntervalTicks[config.hediffDef] = currentTick;

            // 检查条件（如果有）
            if (config.NeedsContinuousCheck && !CheckConditions(config)) return;

            // 应用效果
            if (config.affectSelf)
            {
                ApplyToPawn(pawn, config);
            }

            if (config.IsRadiusEffect)
            {
                ApplyRadiusEffect(config);
            }
        }

        /// <summary>
        /// 处理自身效果
        /// </summary>
        private void HandleSelfEffect(HediffApplicationConfig config, bool isForced)
        {
            bool shouldApply = false;
            bool shouldRemove = false;

            // 立即赋予模式
            if (config.applyImmediately)
            {
                if (config.NeedsContinuousCheck)
                {
                    // 有条件限制，需要检查条件
                    if (CheckConditions(config))
                    {
                        shouldApply = true;
                    }
                    else
                    {
                        shouldRemove = true;
                    }
                }
                else
                {
                    // 无条件限制，直接应用
                    shouldApply = true;
                }
            }
            else
            {
                // 不立即赋予模式：需要条件触发
                if (config.NeedsContinuousCheck && CheckConditions(config))
                {
                    shouldApply = true;
                }
                else
                {
                    shouldRemove = true;
                }
            }

            if (shouldApply)
            {
                ApplyToPawn(pawn, config);
            }
            else if (shouldRemove)
            {
                RemoveHediffFromPawn(pawn, config.hediffDef);
            }
        }

        /// <summary>
        /// 处理范围效果
        /// </summary>
        private void HandleRadiusEffect(HediffApplicationConfig config, bool isForced)
        {
            if (pawn.Map == null) return;

            bool shouldApply = false;

            // 立即赋予模式：默认生效，除非有条件限制且条件不满足
            if (config.applyImmediately)
            {
                if (config.NeedsContinuousCheck)
                {
                    // 有条件限制（如征召、天气等），需要检查
                    shouldApply = CheckConditions(config);
                }
                else
                {
                    // 无条件限制，范围效果始终生效
                    shouldApply = true;
                }
            }
            else
            {
                // 不立即赋予模式：需要条件触发
                shouldApply = config.NeedsContinuousCheck && CheckConditions(config);
            }

            if (shouldApply)
            {
                ApplyRadiusEffect(config);
            }
            else
            {
                RemoveAllHediffsForApplication(config);
            }
        }

        /// <summary>
        /// 处理击杀触发效果
        /// </summary>
        private void HandleKillTrigger(HediffApplicationConfig config, bool isForced)
        {
            bool isActive = IsKillEffectActive(config);

            if (isActive)
            {
                // 击杀效果处于活跃期
                if (config.affectSelf)
                {
                    ApplyToPawn(pawn, config);
                }

                if (config.IsRadiusEffect)
                {
                    ApplyRadiusEffect(config);
                }
            }
            else
            {
                // 击杀效果已过期
                RemoveAllHediffsForApplication(config);
            }
        }

        #endregion

        #region 条件检查

        /// <summary>
        /// 检查是否满足应用状态的前提条件
        /// </summary>
        private bool CheckConditions(HediffApplicationConfig config)
        {
            // 1. 征召检查
            if (config.onlyWhenDrafted && !pawn.Drafted) return false;

            // 2. 地图相关检查
            if (pawn.Map != null)
            {
                // 天气检查
                WeatherDef curWeather = pawn.Map.weatherManager.curWeather;
                if (config.onlyDuringRain && curWeather.rainRate < 0.01f) return false;
                if (config.onlyDuringClearWeather && (curWeather.rainRate > 0.01f || curWeather.snowRate > 0.01f)) return false;
                if (config.requiredWeathers != null && !config.requiredWeathers.Contains(curWeather.defName)) return false;

                // 明暗检查
                if (config.requireDarkness.HasValue)
                {
                    float glow = pawn.Map.glowGrid.GroundGlowAt(pawn.Position);
                    bool isDark = glow < 0.3f;
                    if (config.requireDarkness.Value != isDark) return false;
                }
            }

            return true;
        }

        /// <summary>
        /// 检查击杀效果是否处于活跃期
        /// </summary>
        private bool IsKillEffectActive(HediffApplicationConfig config)
        {
            if (!lastKillTicks.TryGetValue(config.hediffDef, out int lastTick))
                return false;

            // 击杀效果持续一定时间后消失
            int durationTicks = config.durationTicks > 0 ? config.durationTicks : 60000; // 默认1天
            return GenTicks.TicksGame - lastTick < durationTicks;
        }

        /// <summary>
        /// 检查健康状态是否是自管理类型
        /// </summary>
        private bool IsSelfManagedHediff(HediffDef hediffDef)
        {
            if (hediffDef?.comps == null) return false;

            foreach (var comp in hediffDef.comps)
            {
                if (comp != null && SelfManagedHediffConfigManager.IsSelfManagedComp(comp.GetType()))
                    return true;
            }

            return false;
        }

        #endregion

        #region 健康状态应用

        /// <summary>
        /// 将状态应用到指定角色
        /// </summary>
        private void ApplyToPawn(Pawn target, HediffApplicationConfig config)
        {
            if (config.hediffDef == null || !IsValidTarget(target, config)) return;

            // 确定身体部位
            BodyPartRecord part = GetTargetBodyPart(target, config);

            // 检查是否已存在
            if (target.health.hediffSet.HasHediff(config.hediffDef))
            {
                var existing = target.health.hediffSet.GetFirstHediffOfDef(config.hediffDef);
                if (existing?.TryGetComp<HediffComp_TraitSource>() != null)
                    return; // 已存在且由本系统管理
            }

            // 创建并应用健康状态
            var hediff = HediffMaker.MakeHediff(config.hediffDef, target, part);
            if (hediff == null) return;

            // 添加来源标记
            if (hediff is HediffWithComps hwc)
            {
                hwc.comps ??= [];

                var sourceComp = hwc.TryGetComp<HediffComp_TraitSource>();
                if (sourceComp == null)
                {
                    sourceComp = new HediffComp_TraitSource { parent = hwc };
                    hwc.comps.Add(sourceComp);
                }
                sourceComp.sourcePawn = pawn;
                sourceComp.sourceTraitDef = traitDef;

                // 设置持续时间
                if (config.durationTicks > 0)
                {
                    var disappearsComp = hwc.TryGetComp<HediffComp_Disappears>();
                    if (disappearsComp != null)
                    {
                        disappearsComp.ticksToDisappear = config.durationTicks;
                    }
                }
            }

            target.health.AddHediff(hediff);
        }

        /// <summary>
        /// 应用范围/地图全域效果
        /// </summary>
        private void ApplyRadiusEffect(HediffApplicationConfig config)
        {
            if (pawn.Map == null) return;

            float radius = config.affectWholeMap ? 999f : config.effectRadius;
            bool isSelfManaged = IsSelfManagedHediff(config.hediffDef);

            // 先复制一份列表，避免在遍历时集合被修改
            var allPawns = pawn.Map.mapPawns.AllPawnsSpawned.ToList();

            foreach (var target in allPawns)
            {
                // 检查目标是否仍然有效（可能在之前的迭代中死亡）
                if (target.Dead || !target.Spawned || target.Map != pawn.Map) continue;

                bool inRange = target.Position.DistanceTo(pawn.Position) <= radius;
                if (inRange && IsValidTarget(target, config))
                {
                    var set = GetAffectedPawnsSet(config.hediffDef);
                    if (!set.Contains(target))
                    {
                        ApplyToPawn(target, config);
                        set.Add(target);
                    }
                }
                else if (IsPawnAffected(target, config.hediffDef) && !isSelfManaged)
                {
                    RemoveHediffFromPawn(target, config.hediffDef);
                    GetAffectedPawnsSet(config.hediffDef).Remove(target);
                }
            }
        }

        #endregion

        #region 目标验证

        /// <summary>
        /// 验证目标是否有效
        /// </summary>
        private bool IsValidTarget(Pawn target, HediffApplicationConfig config)
        {
            if (target.Dead || !target.Spawned || target.Map != pawn.Map) return false;

            // 自身检查（优先处理）
            if (target == pawn) return config.affectSelf;

            // 机械族过滤
            if (config.onlyAffectMechanoids)
            {
                // 仅影响机械族时，目标是机械族就返回true
                return target.RaceProps.IsMechanoid;
            }

            // 奴隶/囚犯处理
            bool isPrisoner = target.IsPrisonerOfColony;
            bool isSlave = target.IsSlaveOfColony;

            if (config.onlyGiveToPrisoners)
            {
                // 仅给囚犯时，目标必须是囚犯
                return isPrisoner;
            }

            if (config.onlyGiveToSlaves)
            {
                // 仅给奴隶时，目标必须是奴隶
                return isSlave;
            }

            if (config.dontGiveToPrisoners && isPrisoner) return false;
            if (config.dontGiveToSlaves && isSlave) return false;

            // 动物过滤
            if (!config.affectAnimals && target.RaceProps.Animal) return false;

            // 全局影响
            if (config.affectEveryone) return true;

            // 派系过滤
            if (config.affectAllies && (target.Faction == pawn.Faction || (pawn.Faction != null && !target.HostileTo(pawn.Faction)))) return true;
            if (config.affectEnemies && pawn.Faction != null && target.HostileTo(pawn.Faction)) return true;

            return false;
        }

        /// <summary>
        /// 获取目标身体部位
        /// </summary>
        private BodyPartRecord GetTargetBodyPart(Pawn target, HediffApplicationConfig config)
        {
            if (config.targetBodyPart != null)
            {
                return target.RaceProps.body.AllParts.FirstOrDefault(x => x.def == config.targetBodyPart);
            }
            else if (config.randomBodyPart)
            {
                return target.RaceProps.body.AllParts.RandomElement();
            }
            return null;
        }

        #endregion

        #region 健康状态移除

        /// <summary>
        /// 移除指定角色的健康状态
        /// </summary>
        private void RemoveHediffFromPawn(Pawn target, HediffDef hediffDef)
        {
            if (target?.health?.hediffSet == null || hediffDef == null) return;

            var hediffsToRemove = new List<Hediff>();

            foreach (var h in target.health.hediffSet.hediffs)
            {
                if (h.def == hediffDef)
                {
                    var sourceComp = h.TryGetComp<HediffComp_TraitSource>();
                    if (sourceComp != null && sourceComp.sourcePawn == pawn)
                    {
                        hediffsToRemove.Add(h);
                    }
                }
            }

            foreach (var h in hediffsToRemove)
            {
                target.health.RemoveHediff(h);
            }
        }

        /// <summary>
        /// 移除某个配置的所有健康状态
        /// </summary>
        private void RemoveAllHediffsForApplication(HediffApplicationConfig config)
        {
            // 清理辐射出的目标
            var set = GetAffectedPawnsSet(config.hediffDef);
            foreach (var p in set.ToList())
            {
                RemoveHediffFromPawn(p, config.hediffDef);
            }
            set.Clear();

            // 清理自身
            if (config.affectSelf)
            {
                RemoveHediffFromPawn(pawn, config.hediffDef);
            }
        }

        /// <summary>
        /// 清理已失效的受影响目标
        /// </summary>
        private void CleanupAffectedPawns()
        {
            foreach (var config in extension.hediffApplications)
            {
                if (config?.hediffDef == null) continue;

                var set = GetAffectedPawnsSet(config.hediffDef);
                foreach (var p in set.ToList())
                {
                    if (p == null || p.Dead || p.Map != pawn.Map ||
                        (config.effectRadius > 0 && pawn.Map != null && p.Position.DistanceTo(pawn.Position) > config.effectRadius))
                    {
                        if (p != null && p.Dead && !config.removeAfterDeath) continue;
                        RemoveHediffFromPawn(p, config.hediffDef);
                        set.Remove(p);
                    }
                }
            }
        }

        #endregion

        #region 事件通知

        /// <summary>
        /// 通知击杀事件
        /// </summary>
        public void NotifyKilled(Pawn victim)
        {
            if (extension?.hediffApplications == null) return;

            foreach (var config in extension.hediffApplications)
            {
                if (config?.activateOnKill != true) continue;

                // 检查击杀对象类型
                if (config.killMustBeHumanlike && !victim.RaceProps.Humanlike) continue;
                if (config.killMustBeAnimal && !victim.RaceProps.Animal) continue;
                if (config.killMustBeMechanoid && !victim.RaceProps.IsMechanoid) continue;

                // 记录击杀时间
                lastKillTicks[config.hediffDef] = GenTicks.TicksGame;
            }
        }

        /// <summary>
        /// 当角色死亡时的清理逻辑
        /// </summary>
        public void OnPawnDeath()
        {
            if (extension?.hediffApplications == null) return;

            foreach (var config in extension.hediffApplications)
            {
                if (!config.removeAfterDeath) continue;

                // 清理辐射给其他人的状态
                if (pawn.Map != null)
                {
                    var allPawns = pawn.Map.mapPawns.AllPawnsSpawned.ToList();
                    foreach (var other in allPawns)
                    {
                        var h = other.health.hediffSet.GetFirstHediffOfDef(config.hediffDef);
                        if (h != null && h.TryGetComp<HediffComp_TraitSource>()?.sourcePawn == pawn)
                            other.health.RemoveHediff(h);
                    }
                }

                RemoveAllHediffsForApplication(config);
            }
        }

        /// <summary>
        /// 当角色离开地图时的清理逻辑
        /// </summary>
        public void OnLeftMap()
        {
            CleanupAffectedPawns();
        }

        /// <summary>
        /// 清理所有相关的健康状态
        /// </summary>
        public void Cleanup()
        {
            CleanupAffectedPawns();
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 获取受影响角色集合
        /// </summary>
        private HashSet<Pawn> GetAffectedPawnsSet(HediffDef def)
        {
            if (!affectedPawns.TryGetValue(def, out var set))
                affectedPawns[def] = set = [];
            return set;
        }

        /// <summary>
        /// 检查角色是否受影响
        /// </summary>
        private bool IsPawnAffected(Pawn p, HediffDef def)
        {
            return affectedPawns.TryGetValue(def, out var set) && set.Contains(p);
        }

        #endregion
    }
}
