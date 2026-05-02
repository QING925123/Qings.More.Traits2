using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using Verse;
using QING_Traits.ConditionCheckers;
using System;

namespace QING_Traits
{
    /// <summary>
    /// 特性健康状态运行时实例（新框架）
    /// 每个拥有 TraitHediffExtension 的角色对应一个独立实例
    /// 负责持续检查条件并管理健康状态的生命周期
    /// </summary>
    public class TraitHediffRuntimeInstance : IExposable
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
        private Dictionary<HediffDef, HashSet<Pawn>> affectedPawns = [];

        /// <summary>
        /// 击杀记录：HediffDef -> 击杀时的游戏Tick
        /// </summary>
        private Dictionary<HediffDef, int> lastKillTicks = [];

        /// <summary>
        /// 周期触发记录：HediffDef -> 上次触发的游戏Tick
        /// </summary>
        private Dictionary<HediffDef, int> lastIntervalTicks = [];

        /// <summary>
        /// 检查间隔记录：HediffDef -> 上次检查的游戏Tick
        /// 用于 applyImmediately = false 时的周期检查
        /// </summary>
        private Dictionary<HediffDef, int> lastCheckTicks = [];

        /// <summary>
        /// 已显示过消息的目标记录：HediffDef -> 已显示消息的目标集合
        /// 用于 showMessageOnce 控制
        /// </summary>
        private Dictionary<HediffDef, HashSet<Pawn>> hasShownMessage = [];

        /// <summary>
        /// 已赋予一次的健康状态记录（用于 applyOnce 配置）
        /// 记录那些配置了 applyOnce = true 且已经成功赋予过的健康状态
        /// </summary>
        private HashSet<HediffDef> appliedOnceHediffs = [];

        /// <summary>
        /// 构造函数
        /// </summary>
        public TraitHediffRuntimeInstance()
        {
        }

        public TraitHediffRuntimeInstance(Pawn pawn, TraitDef traitDef, TraitHediffExtension extension)
        {
            this.pawn = pawn;
            this.traitDef = traitDef;
            this.extension = extension;
        }

        /// <summary>
        /// 序列化/反序列化数据（用于存档支持）
        /// 联机兼容性改进：使用双重序列化策略确保存档和联机同步都能正常工作
        /// </summary>
        public void ExposeData()
        {
            // 旧格式：直接引用Pawn（保持向后兼容）
            Scribe_References.Look(ref pawn, "pawn");

            // 新格式：使用PawnID存储（联机同步更可靠）
            int pawnID = -1;
            if (Scribe.mode == LoadSaveMode.Saving && pawn != null)
            {
                pawnID = pawn.thingIDNumber;
            }
            Scribe_Values.Look(ref pawnID, "pawnID", -1);

            Scribe_Defs.Look(ref traitDef, "traitDef");
            Scribe_Collections.Look(ref appliedOnceHediffs, "appliedOnceHediffs", LookMode.Def);

            // extension 不需要序列化，因为它可以从 traitDef 中获取
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                // 修复联机同步问题：如果引用方式读取失败，尝试通过ID查找
                // 这解决了 "Could not resolve reference to object" 的错误
                if (pawn == null && pawnID >= 0)
                {
                    pawn = FindPawnByID(pawnID);
                }

                if (traitDef != null)
                {
                    extension = traitDef.GetModExtension<TraitHediffExtension>();
                }
                else
                {
                    extension = null;
                }

                appliedOnceHediffs ??= [];
                affectedPawns ??= [];
                lastKillTicks ??= [];
                lastIntervalTicks ??= [];
                lastCheckTicks ??= [];
                hasShownMessage ??= [];
            }
        }

        /// <summary>
        /// 通过PawnID查找Pawn对象
        /// 用于在联机同步或引用解析失败时恢复Pawn引用
        /// </summary>
        /// <param name="pawnID">Pawn的唯一标识ID</param>
        /// <returns>找到的Pawn对象，未找到返回null</returns>
        private static Pawn FindPawnByID(int pawnID)
        {
            if (pawnID < 0) return null;

            // 首先在世界Pawn列表中查找（包含已死亡/离开地图的Pawn）
            try
            {
                if (Find.WorldPawns != null)
                {
                    var worldPawn = Find.WorldPawns.AllPawnsAliveOrDead?.FirstOrDefault(p => p.thingIDNumber == pawnID);
                    if (worldPawn != null) return worldPawn;
                }
            }
            catch { }

            // 如果世界Pawn中找不到，尝试在所有地图中查找
            try
            {
                if (Current.Game != null && Find.Maps != null)
                {
                    foreach (var map in Find.Maps)
                    {
                        if (map?.mapPawns == null) continue;

                        var mapPawn = map.mapPawns.AllPawnsSpawned?.FirstOrDefault(p => p.thingIDNumber == pawnID);
                        if (mapPawn != null) return mapPawn;
                    }
                }
            }
            catch { }

            return null;
        }

        /// <summary>
        /// 核心逻辑：检查并应用健康状态
        /// </summary>
        /// <param name="isForced">是否强制检查（特性刚添加时）</param>
        public void Tick(bool isForced = false)
        {
            if (pawn == null || pawn.Dead || extension?.hediffApplications == null) return;

            // 在剧本编辑器场景中，完全跳过健康状态处理
            // 因为此时游戏还没有开始，角色也没有完全初始化
            if (Current.ProgramState != ProgramState.Playing)
            {
                return;
            }

            // 1. 清理已失效的受影响目标
            CleanupAffectedPawns();

            // 2. 遍历每个健康状态配置
            foreach (var config in extension.hediffApplications)
            {
                if (config?.hediffDef == null) continue;

                // 检查是否配置了只赋予一次
                if (config.applyOnce && appliedOnceHediffs.Contains(config.hediffDef))
                    continue; // 已赋予过，跳过处理

                // 检查是否是自管理健康状态
                bool isSelfManaged = IsSelfManagedHediff(config.hediffDef);

                // 3. 根据配置类型执行不同逻辑
                if (config.IsIntervalMode)
                {
                    // 周期触发模式
                    HandleIntervalTrigger(config);
                }
                else if (config.activateOnKill)
                {
                    // 击杀触发模式
                    HandleKillTrigger(config);
                }
                else if (config.IsRadiusEffect)
                {
                    // 光环/范围模式
                    // 自管理健康状态的范围效果：只负责应用，不负责移除（由组件自己管理）
                    HandleRadiusEffect(config, isForced, isSelfManaged);
                }
                else if (config.affectSelf)
                {
                    // 常规模式（自身效果）
                    // 对于自管理健康状态，框架不管理生命周期
                    if (isSelfManaged)
                    {
                        if (pawn.health != null && pawn.health.hediffSet != null && !pawn.health.hediffSet.HasHediff(config.hediffDef))
                        {
                            ApplyToPawn(pawn, config, isForced);
                        }
                    }
                    else
                    {
                        HandleSelfEffect(config, isForced);
                    }
                }
            }
        }

        #region 效果处理

        /// <summary>
        /// 处理周期触发效果
        /// </summary>
        private void HandleIntervalTrigger(HediffApplicationConfig config)
        {
            lastIntervalTicks ??= [];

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

            bool isSelfManaged = IsSelfManagedHediff(config.hediffDef);

            // 应用效果
            if (config.affectSelf)
            {
                ApplyToPawn(pawn, config);
            }

            if (config.IsRadiusEffect)
            {
                ApplyRadiusEffect(config, isSelfManaged);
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
                if (isForced)
                {
                    // 强制模式：跳过条件检查，直接应用
                    shouldApply = true;
                }
                else if (config.NeedsContinuousCheck)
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
                lastCheckTicks ??= [];

                // 不立即赋予模式：按 checkIntervalOverride 检查并赋予特性
                int checkInterval = config.checkIntervalOverride > 0 ? config.checkIntervalOverride : 60; // 默认60帧检查一次

                // 获取上次检查时间
                if (!lastCheckTicks.TryGetValue(config.hediffDef, out _))
                {
                    lastCheckTicks[config.hediffDef] = GenTicks.TicksGame;
                }

                // 检查是否到达检查间隔
                if (GenTicks.TicksGame - lastCheckTicks[config.hediffDef] >= checkInterval || isForced)
                {
                    lastCheckTicks[config.hediffDef] = GenTicks.TicksGame;

                    // 检查条件
                    if (isForced)
                    {
                        // 强制模式：跳过条件检查，直接应用
                        shouldApply = true;
                    }
                    else if (config.NeedsContinuousCheck)
                    {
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
                        // 无条件限制，按间隔应用
                        shouldApply = true;
                    }
                }
            }

            if (shouldApply)
            {
                ApplyToPawn(pawn, config, isForced);
            }
            else if (shouldRemove)
            {
                RemoveHediffFromPawn(pawn, config.hediffDef);
            }
        }

        /// <summary>
        /// 处理范围效果
        /// </summary>
        private void HandleRadiusEffect(HediffApplicationConfig config, bool isForced, bool isSelfManaged = false)
        {
            if (pawn.Map == null && !isForced) return;

            bool shouldApply = false;

            // 立即赋予模式：默认生效，除非有条件限制且条件不满足
            if (config.applyImmediately)
            {
                if (isForced)
                {
                    // 强制模式：跳过条件检查，直接应用
                    shouldApply = true;
                }
                else if (config.NeedsContinuousCheck)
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
                lastCheckTicks ??= [];

                // 不立即赋予模式：按 checkIntervalOverride 检查并赋予特性
                int checkInterval = config.checkIntervalOverride > 0 ? config.checkIntervalOverride : 60; // 默认60帧检查一次

                // 获取上次检查时间
                if (!lastCheckTicks.TryGetValue(config.hediffDef, out _))
                {
                    lastCheckTicks[config.hediffDef] = GenTicks.TicksGame;
                }

                // 检查是否到达检查间隔
                if (GenTicks.TicksGame - lastCheckTicks[config.hediffDef] >= checkInterval || isForced)
                {
                    lastCheckTicks[config.hediffDef] = GenTicks.TicksGame;

                    // 检查条件
                    if (isForced)
                    {
                        // 强制模式：跳过条件检查，直接应用
                        shouldApply = true;
                    }
                    else if (config.NeedsContinuousCheck)
                    {
                        shouldApply = CheckConditions(config);
                    }
                    else
                    {
                        // 无条件限制，按间隔应用
                        shouldApply = true;
                    }
                }
            }

            if (shouldApply)
            {
                ApplyRadiusEffect(config, isSelfManaged, isForced);
            }
            else if (!isSelfManaged)
            {
                // 只有非自管理健康状态才会被移除
                RemoveAllHediffsForApplication(config);
            }
        }

        /// <summary>
        /// 处理击杀触发效果
        /// </summary>
        private void HandleKillTrigger(HediffApplicationConfig config)
        {
            bool isActive = IsKillEffectActive(config);
            bool isSelfManaged = IsSelfManagedHediff(config.hediffDef);

            if (isActive)
            {
                // 击杀效果处于活跃期
                if (config.affectSelf)
                {
                    ApplyToPawn(pawn, config);
                }

                if (config.IsRadiusEffect)
                {
                    ApplyRadiusEffect(config, isSelfManaged);
                }
            }
            else if (!isSelfManaged)
            {
                // 击杀效果已过期，只有非自管理健康状态才会被移除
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
            // ========== 桥接：ConditionCheckerRegistry 条件检测 ==========
            if (config.conditionCheckers != null && config.conditionCheckers.Count > 0)
            {
                var context = new ConditionCheckContext(pawn);
                foreach (var checkerId in config.conditionCheckers)
                {
                    if (!ConditionCheckerRegistry.Check(checkerId, context))
                        return false;
                }
            }

            // ========== 桥接：征召状态检测 ==========
            if (!CheckDraftCondition(config)) return false;

            // 2. 地图相关检查
            if (pawn.Map != null)
            {
                // ========== 桥接：天气检测 ==========
                if (!CheckWeatherCondition(config)) return false;

                // ========== 桥接：明暗检测 ==========
                if (!CheckLightCondition(config)) return false;

                // ========== 桥接：游戏事件检测 ==========
                if (!CheckGameConditionCondition(config)) return false;

                // ========== 桥接：殖民地财富检测 ==========
                if (!CheckColonyWealthCondition(config)) return false;

                // ========== 桥接：殖民地特性检测 ==========
                if (!CheckColonyTraitCondition(config)) return false;

                // ========== 桥接：海洋检测 ==========
                if (!CheckSeaCondition(config)) return false;

                // ========== 桥接：山脉检测 ==========
                if (!CheckMountainCondition(config)) return false;
            }

            // ========== 桥接：季节检测 ==========
            if (!CheckSeasonCondition(config)) return false;

            // ========== 桥接：需求值检测 ==========
            if (!CheckNeedCondition(config)) return false;

            // ========== 桥接：生病状态检测 ==========
            if (!CheckSickCondition(config)) return false;

            // ========== 桥接：健康状态检测 ==========
            if (!CheckHediffCondition(config)) return false;

            // ========== 桥接：心情值检测 ==========
            if (!CheckMoodCondition(config)) return false;

            return true;
        }

        #region 桥接检测器方法

        /// <summary>
        /// 桥接：征召状态检测
        /// 使用 ConditionCheckers 框架的 PawnDraftChecker
        /// </summary>
        private bool CheckDraftCondition(HediffApplicationConfig config)
        {
            if (!config.onlyWhenDrafted) return true;

            var checker = new PawnDraftChecker
            {
                RequireDrafted = true
            };
            var context = new ConditionCheckContext(pawn);
            return checker.Check(context);
        }

        /// <summary>
        /// 桥接：天气条件检测
        /// 使用 ConditionCheckers 框架的 PawnWeatherChecker
        /// </summary>
        private bool CheckWeatherCondition(HediffApplicationConfig config)
        {
            if (pawn.Map == null) return true;
            if (!config.onlyDuringRain && !config.onlyDuringClearWeather && 
                (config.requiredWeathers == null || config.requiredWeathers.Count == 0))
                return true;

            var checker = new PawnWeatherChecker();
            var context = new ConditionCheckContext(pawn);

            if (config.onlyDuringRain)
            {
                checker.Mode = PawnWeatherChecker.WeatherCheckMode.Raining;
                return checker.Check(context);
            }

            if (config.onlyDuringClearWeather)
            {
                checker.Mode = PawnWeatherChecker.WeatherCheckMode.Clear;
                return checker.Check(context);
            }

            if (config.requiredWeathers != null && config.requiredWeathers.Count > 0)
            {
                checker.Mode = PawnWeatherChecker.WeatherCheckMode.SpecificWeather;
                checker.RequiredWeathers = config.requiredWeathers;
                return checker.Check(context);
            }

            return true;
        }

        /// <summary>
        /// 桥接：明暗条件检测
        /// 使用 ConditionCheckers 框架的 PawnLightChecker
        /// </summary>
        private bool CheckLightCondition(HediffApplicationConfig config)
        {
            if (pawn.Map == null) return true;
            if (!config.requireDarkness.HasValue) return true;

            var checker = new PawnLightChecker
            {
                RequireDarkness = config.requireDarkness.Value,
                DarknessThreshold = 0.3f
            };
            var context = new ConditionCheckContext(pawn);
            return checker.Check(context);
        }

        /// <summary>
        /// 桥接：游戏事件检测
        /// 使用 ConditionCheckers 框架的 PawnGameConditionChecker
        /// </summary>
        private bool CheckGameConditionCondition(HediffApplicationConfig config)
        {
            if (pawn.Map == null) return true;
            if (config.requiredGameConditions == null || config.requiredGameConditions.Count == 0)
                return true;

            var checker = new PawnGameConditionChecker
            {
                RequiredGameConditions = config.requiredGameConditions,
                RequireAll = false
            };
            var context = new ConditionCheckContext(pawn);
            return checker.Check(context);
        }

        /// <summary>
        /// 桥接：殖民地财富检测
        /// 使用 ConditionCheckers 框架的 PawnColonyWealthChecker
        /// </summary>
        private bool CheckColonyWealthCondition(HediffApplicationConfig config)
        {
            if (pawn.Map == null) return true;
            if (config.minColonyWealth < 0) return true;

            var checker = new PawnColonyWealthChecker
            {
                MinWealth = config.minColonyWealth,
                MaxWealth = -1
            };
            var context = new ConditionCheckContext(pawn);
            return checker.Check(context);
        }

        /// <summary>
        /// 桥接：殖民地特性检测
        /// 使用 ConditionCheckers 框架的 PawnColonyTraitChecker
        /// </summary>
        private bool CheckColonyTraitCondition(HediffApplicationConfig config)
        {
            if (pawn.Map == null) return true;
            if (config.requiredColonyTraits == null || config.requiredColonyTraits.Count == 0)
                return true;

            var checker = new PawnColonyTraitChecker
            {
                RequiredTraitDefNames = config.requiredColonyTraits,
                RequireAll = false
            };
            var context = new ConditionCheckContext(pawn);
            return checker.Check(context);
        }

        /// <summary>
        /// 桥接：生病状态检测
        /// 使用 ConditionCheckers 框架的 PawnSickChecker
        /// </summary>
        private bool CheckSickCondition(HediffApplicationConfig config)
        {
            if (!config.onlyWhenSick) return true;

            var checker = new PawnSickChecker
            {
                RequireSick = true,
                MinSeverity = 0f
            };
            var context = new ConditionCheckContext(pawn);
            return checker.Check(context);
        }

        /// <summary>
        /// 桥接：健康状态检测
        /// 使用 ConditionCheckers 框架的 PawnHediffChecker
        /// </summary>
        private bool CheckHediffCondition(HediffApplicationConfig config)
        {
            if (config.requiredHediffs == null || config.requiredHediffs.Count == 0)
                return true;

            var context = new ConditionCheckContext(pawn);

            foreach (var hediffDefName in config.requiredHediffs)
            {
                HediffDef hediffDef = DefDatabase<HediffDef>.GetNamed(hediffDefName, false);
                if (hediffDef == null) continue;

                var checker = new PawnHediffChecker
                {
                    TargetHediffDef = hediffDef,
                    CheckNotExists = false
                };

                if (!checker.Check(context))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// 桥接：心情值检测
        /// 使用 ConditionCheckers 框架的 PawnMoodChecker
        /// </summary>
        private bool CheckMoodCondition(HediffApplicationConfig config)
        {
            if (config.minMood <= -101f && config.maxMood >= 101f)
                return true;

            var checker = new PawnMoodChecker
            {
                MinMood = config.minMood,
                MaxMood = config.maxMood
            };
            var context = new ConditionCheckContext(pawn);
            return checker.Check(context);
        }

        /// <summary>
        /// 桥接：海洋检测
        /// 使用 ConditionCheckers 框架的 PawnSeaChecker
        /// </summary>
        private bool CheckSeaCondition(HediffApplicationConfig config)
        {
            // 由于 HediffApplicationConfig 中没有海洋相关配置
            // 这里使用默认配置，实际使用时应该通过 conditionCheckers 指定
            // 或者在 HediffApplicationConfig 中添加海洋相关配置
            return true;
        }

        /// <summary>
        /// 桥接：山脉检测
        /// 使用 ConditionCheckers 框架的 PawnMountainChecker
        /// </summary>
        private bool CheckMountainCondition(HediffApplicationConfig config)
        {
            // 由于 HediffApplicationConfig 中没有山脉相关配置
            // 这里使用默认配置，实际使用时应该通过 conditionCheckers 指定
            // 或者在 HediffApplicationConfig 中添加山脉相关配置
            return true;
        }

        /// <summary>
        /// 桥接：季节检测
        /// 使用 ConditionCheckers 框架的 PawnSeasonChecker
        /// </summary>
        private bool CheckSeasonCondition(HediffApplicationConfig config)
        {
            // 由于 HediffApplicationConfig 中没有季节相关配置
            // 这里使用默认配置，实际使用时应该通过 conditionCheckers 指定
            // 或者在 HediffApplicationConfig 中添加季节相关配置
            return true;
        }

        /// <summary>
        /// 桥接：需求值检测
        /// 使用 ConditionCheckers 框架的 PawnNeedChecker
        /// </summary>
        private bool CheckNeedCondition(HediffApplicationConfig config)
        {
            // 如果没有配置需求值条件，直接通过
            if (string.IsNullOrEmpty(config.targetNeedDef))
                return true;

            // 尝试获取需求定义
            var needDef = DefDatabase<NeedDef>.GetNamedSilentFail(config.targetNeedDef);
            if (needDef == null)
            {
                Log.Warning($"[TraitHediffRuntimeInstance] 找不到需求定义: {config.targetNeedDef}");
                return false;
            }

            // 创建并配置 PawnNeedChecker
            var checker = new PawnNeedChecker
            {
                TargetNeedDef = needDef,
                MinLevel = config.minNeedLevel,
                MaxLevel = config.maxNeedLevel,
                CheckBelowMin = config.checkBelowMin
            };

            // 执行检查
            var context = new ConditionCheckContext(pawn);
            return checker.Check(context);
        }

        #endregion

        /// <summary>
        /// 检查击杀效果是否处于活跃期
        /// </summary>
        private bool IsKillEffectActive(HediffApplicationConfig config)
        {
            if (lastKillTicks == null)
            {
                return false;
            }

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
                // 使用 comp.compClass 获取 HediffComp 的实际类型，而不是 comp.GetType()
                // comp.GetType() 返回的是 HediffCompProperties 的类型，这会导致无法正确识别自管理组件
                if (comp != null && comp.compClass != null && SelfManagedHediffConfigManager.IsSelfManagedComp(comp.compClass))
                    return true;
            }

            return false;
        }

        #endregion

        #region 健康状态应用

        /// <summary>
        /// 将状态应用到指定角色
        /// </summary>
        private void ApplyToPawn(Pawn target, HediffApplicationConfig config, bool isForced = false)
        {
            if (config.hediffDef == null || !IsValidTarget(target, config, isForced)) return;

            // 检查target.health是否为null
            if (target.health == null || target.health.hediffSet == null) return;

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

                // 范围效果自动消失（离开范围后Hediff自动消失）
                // 当配置了 hediffAutoDisappearTicks > 0 且是范围效果时，确保Hediff有消失组件
                if (config.hediffAutoDisappearTicks > 0 && config.IsRadiusEffect)
                {
                    var disappearsComp = hwc.TryGetComp<HediffComp_Disappears>();
                    if (disappearsComp == null)
                    {
                        // 如果没有现有的消失组件，创建一个新的
                        disappearsComp = new HediffComp_Disappears { parent = hwc };
                        hwc.comps.Add(disappearsComp);
                    }
                    // 设置消失时间（每次应用时重置）
                    disappearsComp.ticksToDisappear = config.hediffAutoDisappearTicks;
                }

                // 如果配置了效果半径或影响盟友/敌人，添加视觉效果组件
                // 注意：视觉效果组件应该添加到特性拥有者身上，而不是目标身上
                if (target == pawn && (config.effectRadius > 0f || config.affectAllies || config.affectEnemies || config.affectEveryone))
                {
                    var visualComp = hwc.TryGetComp<HediffComp_TraitDraftVisualEffect>();
                    if (visualComp == null)
                    {
                        var visualProps = new HediffCompProperties_TraitDraftVisualEffect
                        {
                            effectRadius = config.effectRadius,
                            affectAllies = config.affectAllies,
                            affectEnemies = config.affectEnemies,
                            affectEveryone = config.affectEveryone,
                            affectAnimals = config.affectAnimals,
                            onlyWhenDrafted = config.onlyWhenDrafted,
                            drawConnectionLines = config.drawConnectionLines
                        };
                        visualComp = new HediffComp_TraitDraftVisualEffect { parent = hwc, props = visualProps };
                        hwc.comps.Add(visualComp);
                    }

                    // 初始化地图组件（用于绘制范围圈）
                    if (pawn.Map != null)
                    {
                        TraitDraftVisualDrawer.GetOrCreate(pawn.Map);
                    }
                }
            }

            target.health.AddHediff(hediff);

            // 检查是否配置了只赋予一次
            if (config.applyOnce)
            {
                appliedOnceHediffs.Add(config.hediffDef);
            }

            // 显示自定义消息
            ShowHediffAddedMessage(target, config);
        }

        /// <summary>
        /// 显示健康状态添加消息
        /// </summary>
        private void ShowHediffAddedMessage(Pawn target, HediffApplicationConfig config)
        {
            // 检查是否配置了自定义消息
            if (string.IsNullOrEmpty(config.customHediffAddedMessage)) return;

            // 检查是否启用通知
            if (!Qing_Mod.Settings.ShowTraitNotifications) return;

            // 检查目标是否在当前地图
            if (target.Map == null || target.Map != Find.CurrentMap) return;

            // 检查是否只显示一次
            if (config.showMessageOnce)
            {
                var shownSet = GetShownMessageSet(config.hediffDef);
                if (shownSet.Contains(target)) return; // 已显示过，跳过
                shownSet.Add(target);
            }

            // 显示消息
            Messages.Message(config.customHediffAddedMessage.Translate(target.Named("PAWN")), target, MessageTypeDefOf.NeutralEvent);
        }

        /// <summary>
        /// 应用范围/地图全域效果
        /// </summary>
        private void ApplyRadiusEffect(HediffApplicationConfig config, bool isSelfManaged = false, bool isForced = false)
        {
            // 检查地图是否可用
            if (pawn.Map == null) return;

            float radius = config.affectWholeMap ? 999f : config.effectRadius;

            // 先复制一份列表，避免在遍历时集合被修改
            var allPawns = pawn.Map.mapPawns.AllPawnsSpawned.ToList();

            // 判断是否使用自动消失模式
            bool useAutoDisappear = config.hediffAutoDisappearTicks > 0;

            foreach (var target in allPawns)
            {
                // 检查目标是否仍然有效（可能在之前的迭代中死亡）
                if (target.Dead || !target.Spawned || target.Map != pawn.Map) continue;

                bool inRange = target.Position.DistanceTo(pawn.Position) <= radius;
                if (inRange && IsValidTarget(target, config, isForced))
                {
                    var set = GetAffectedPawnsSet(config.hediffDef);
                    if (!set.Contains(target))
                    {
                        ApplyToPawn(target, config, isForced);
                        set.Add(target);
                    }
                    else if (useAutoDisappear)
                    {
                        // 在自动消失模式下，如果目标仍在范围内，刷新消失时间
                        RefreshDisappearTime(target, config);
                    }
                }
                else if (IsPawnAffected(target, config.hediffDef) && !isSelfManaged && !useAutoDisappear)
                {
                    // 对于自管理健康状态或自动消失模式，不要移除（由组件自己管理）
                    // 只有在非自动消失模式下才主动移除
                    RemoveHediffFromPawn(target, config.hediffDef);
                    GetAffectedPawnsSet(config.hediffDef).Remove(target);
                }
            }
        }

        /// <summary>
        /// 刷新目标的Hediff消失时间（用于自动消失模式）
        /// </summary>
        private void RefreshDisappearTime(Pawn target, HediffApplicationConfig config)
        {
            if (target?.health?.hediffSet == null || config.hediffDef == null) return;

            var hediff = target.health.hediffSet.GetFirstHediffOfDef(config.hediffDef);
            if (hediff == null) return;

            var sourceComp = hediff.TryGetComp<HediffComp_TraitSource>();
            if (sourceComp == null || sourceComp.sourcePawn != pawn) return;

            var disappearsComp = hediff.TryGetComp<HediffComp_Disappears>();
            if (disappearsComp != null)
            {
                disappearsComp.ticksToDisappear = config.hediffAutoDisappearTicks;
            }
        }

        #endregion

        #region 目标验证

        /// <summary>
        /// 验证目标是否有效
        /// </summary>
        private bool IsValidTarget(Pawn target, HediffApplicationConfig config, bool isForced = false)
        {
            if (target.Dead || !target.Spawned) return false;
            
            // 强制模式下跳过地图检查（用于游戏初始化阶段）
            if (!isForced && target.Map != pawn.Map) return false;

            // 1. 生命阶段过滤
            var stages = config.DevelopmentalStages;
            if (stages != null && !stages.Contains(target.DevelopmentalStage)) return false;

            // 2. 机械族过滤
            if (config.onlyAffectMechanoids && !target.RaceProps.IsMechanoid) return false;

            // 3. 奴隶/囚犯特殊处理
            bool isPrisoner = target.IsPrisonerOfColony;
            bool isSlave = target.IsSlaveOfColony;

            // "仅给"条件优先
            if (config.onlyGiveToPrisoners && !isPrisoner) return false;
            if (config.onlyGiveToSlaves && !isSlave) return false;

            // "不给"条件
            if (config.dontGiveToPrisoners && isPrisoner) return false;
            if (config.dontGiveToSlaves && isSlave) return false;

            // 4. 如果是"仅给囚犯/奴隶"模式，跳过动物和派系过滤
            if (config.onlyGiveToPrisoners || config.onlyGiveToSlaves)
            {
                if (target == pawn) return config.affectSelf;
                return true;  // 直接通过，因为已经通过了onlyGiveTo检查
            }

            // 5. 动物过滤（只在非"仅给"模式下生效）
            if (!config.affectAnimals && target.RaceProps.Animal) return false;

            // 自身检查
            if (target == pawn) return config.affectSelf;

            // 全局影响
            if (config.affectEveryone) return true;

            // 6. 派系过滤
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
            if (target == null || target.health == null || target.health.hediffSet == null || hediffDef == null) return;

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
            if (extension?.hediffApplications == null) return;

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

            lastKillTicks ??= [];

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
            affectedPawns ??= [];
            if (!affectedPawns.TryGetValue(def, out var set))
                affectedPawns[def] = set = [];
            return set;
        }

        /// <summary>
        /// 检查角色是否受影响
        /// </summary>
        private bool IsPawnAffected(Pawn p, HediffDef def)
        {
            if (affectedPawns == null) return false;
            return affectedPawns.TryGetValue(def, out var set) && set.Contains(p);
        }

        /// <summary>
        /// 获取已显示消息的目标集合
        /// </summary>
        private HashSet<Pawn> GetShownMessageSet(HediffDef def)
        {
            hasShownMessage ??= [];
            if (!hasShownMessage.TryGetValue(def, out var set))
                hasShownMessage[def] = set = [];
            return set;
        }

        #endregion
    }
}
