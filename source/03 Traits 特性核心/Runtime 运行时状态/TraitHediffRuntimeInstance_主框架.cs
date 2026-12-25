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
    public partial class TraitHediffRuntimeInstance : IExposable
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

        #region 性能优化：对象缓存（避免每次Tick都创建新对象）

        /// <summary>
        /// 缓存的检测上下文（复用对象，减少GC压力）
        /// 性能优化核心：从每Tick创建1个对象 → 整个生命周期只创建1次
        /// </summary>
        private ConditionCheckContext cachedContext;

        /// <summary>
        /// 缓存的上次使用的Pawn（用于检测是否需要更新上下文）
        /// </summary>
        private Pawn lastCachedPawn;

        /// <summary>
        /// 缓存的征召状态检测器
        /// </summary>
        private PawnDraftChecker cachedDraftChecker;

        /// <summary>
        /// 缓存的生病状态检测器
        /// </summary>
        private PawnSickChecker cachedSickChecker;

        #endregion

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

        private int savedPawnId = -1;

        // 旧档可能只剩特性实例，角色实体已被游戏清理。只在解析这一项可选引用时
        // 查询原版已注册的完整目录（包括离图角色）。目录结构改变时仍走原版。
        private static class PawnReferences
        {
            private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
            private static readonly FieldInfo Directory = typeof(CrossRefHandler).GetField("loadedObjectDirectory", Flags);
            private static readonly FieldInfo ByName = typeof(LoadedObjectDirectory).GetField("allObjectsByLoadID", Flags);
            private static readonly FieldInfo ByNumber = typeof(LoadedObjectDirectory).GetField("allThingsByThingID", Flags);

            internal static bool TryRead(CrossRefHandler refs, IExposable parent, string path, int savedId, out Pawn result)
            {
                result = null;
                if (Directory?.GetValue(refs) is not LoadedObjectDirectory directory ||
                    ByName?.GetValue(directory) is not Dictionary<string, ILoadReferenceable> objects ||
                    ByNumber?.GetValue(directory) is not Dictionary<int, ILoadReferenceable> things)
                    return false;

                // 与 TakeResolvedRef 一样只消费一次。仅忽略双 ID 一致且两张表都缺失的残留项。
                string id = refs.loadIDs.Take<Pawn>(path, parent);
                if (savedId >= 0 && id != null && id.StartsWith("Thing_", StringComparison.Ordinal) &&
                    !objects.ContainsKey(id) && Thing.IDNumberFromThingID(id) == savedId && !things.ContainsKey(savedId))
                    return true;

                result = directory.ObjectWithLoadID<Pawn>(id);
                return true;
            }
        }

        public void ExposeData()
        {
            if (Scribe.mode != LoadSaveMode.ResolvingCrossRefs ||
                !PawnReferences.TryRead(Scribe.loader.crossRefs, Scribe.loader.curParent,
                    Scribe.loader.curPathRelToParent + "/pawn", savedPawnId, out pawn))
                Scribe_References.Look(ref pawn, "pawn");

            // LoadingVars 与 PostLoadInit 是两次调用，回退 ID 必须跨阶段保留。
            if (Scribe.mode == LoadSaveMode.Saving)
                savedPawnId = pawn?.thingIDNumber ?? -1;
            Scribe_Values.Look(ref savedPawnId, "pawnID", -1);

            Scribe_Defs.Look(ref traitDef, "traitDef");
            Scribe_Collections.Look(ref appliedOnceHediffs, "appliedOnceHediffs", LookMode.Def);

            // extension 不需要序列化，因为它可以从 traitDef 中获取
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                // 修复联机同步问题：如果引用方式读取失败，尝试通过ID查找
                // 这解决了 "Could not resolve reference to object" 的错误
                if (pawn == null && savedPawnId >= 0)
                {
                    pawn = FindPawnByID(savedPawnId);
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
            ExposeOwned();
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
            catch (System.Exception ex) { LogUtil.ErrorOnce(ex); }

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
            catch (System.Exception ex) { LogUtil.ErrorOnce(ex); }

            return null;
        }

        /// <summary>
        /// 核心逻辑：检查并应用健康状态
        /// 
        /// 性能优化v3（事件驱动架构）：
        /// - 支持按条件类别过滤处理，避免无关配置的条件检查开销
        /// - triggerSource=null 时全量检查（兼容旧调用和强制模式）
        /// - triggerSource有值时只匹配该类别的配置
        /// </summary>
        /// <param name="isForced">是否强制检查（特性刚添加时）</param>
        /// <param name="triggerSource">触发来源分类，null表示全量检查</param>
        public void Tick(bool isForced = false, ConditionCategory? triggerSource = null)
            => TickCore(isForced, triggerSource, polling: false);

        internal static bool NeedsPolling(List<ConditionCategory> categories) =>
            categories.Contains(ConditionCategory.Continuous) ||
            categories.Contains(ConditionCategory.Radius) ||
            categories.Contains(ConditionCategory.GameCondition);

        internal void TickPolled() => TickCore(false, null, polling: true);

        private void TickCore(bool isForced, ConditionCategory? triggerSource, bool polling)
        {
            if (pawn == null || pawn.Dead || extension?.hediffApplications == null) return;

            // 奴隶主仅管理本地图玩家奴隶。阵营变更时释放已经登记的来源。
            if (traitDef?.defName == "QING_NLZ" &&
                (!pawn.Spawned || !pawn.IsFreeColonist || pawn.Faction != Faction.OfPlayer))
            {
                PerfMonitor.Add(PerfCounter.IneligibleMaster);
                if (affectedPawns != null)
                    foreach (var entry in extension.hediffApplications)
                        if (entry?.hediffDef != null && affectedPawns.TryGetValue(entry.hediffDef, out var targets)
                            && targets is { Count: > 0 }) RemoveAllHediffsForApplication(entry);
                return;
            }

            if (pawn.story?.traits?.HasTrait(traitDef) != true)
            {
                foreach (var config in extension.hediffApplications)
                {
                    if (config?.hediffDef != null && !config.applyOnce)
                        RemoveAllHediffsForApplication(config);
                }
                return;
            }

            if (!pawn.IsMountActive()) return;

            if (!isForced)
            {
                if (Current.ProgramState != ProgramState.Playing)
                    return;
            }

            // 只计入通过挂载与游戏状态门槛、实际进入检查的实例。
            using var sample = QING_Traits.PerfMonitor.Measure(QING_Traits.PerfModule.Instance);
            QING_Traits.PerfMonitor.Add(QING_Traits.PerfCounter.InstanceChecks);
            EnsureCachedContext();

            int currentTickForTick = GenTicks.TicksGame;

            foreach (var config in extension.hediffApplications)
            {
                if (config?.hediffDef == null) continue;
                if (config.applyOnce && appliedOnceHediffs.Contains(config.hediffDef))
                    continue;

                // 事件驱动过滤：如果指定了触发来源，跳过不匹配的配置
                // 修复：使用 GetAllConditionCategories() 检查所有相关类别，确保多条件配置能被正确触发
                if (polling && !NeedsPolling(config.GetAllConditionCategories())) continue;
                if (triggerSource.HasValue)
                {
                    var categories = config.GetAllConditionCategories();
                    if (!categories.Contains(triggerSource.Value)) continue;
                }

                bool isSelfManaged = IsSelfManagedHediff(config.hediffDef);

                if (config.activateOnKill)
                    HandleKillTrigger(config);
                else if (config.IsRadiusEffect)
                    HandleRadiusEffect(config, isForced, isSelfManaged, currentTickForTick);
                else if (config.affectSelf)
                {
                    if (isSelfManaged)
                    {
                        // 修复（共鸣联动）：自管理健康状态若配置了附加条件（NeedsContinuousCheck），
                        // 也必须遵守条件检查（如生体工厂 QING_STGC 的 requiredColonyTraits 共鸣联动）。
                        // 原逻辑直接 ApplyToPawn 无条件附加，导致殖民地无联动特性时也错误触发共鸣状态。
                        // 无条件配置的自管理状态保持原行为（直接附加，由组件自行管理生命周期）。
                        if (config.NeedsContinuousCheck)
                        {
                            HandleSelfEffect(config, isForced, currentTickForTick);
                        }
                        else
                        {
                            if (!pawn.SafeHasHediff(config.hediffDef))
                                ApplyToPawn(pawn, config, isForced);
                        }
                    }
                    else
                    {
                        HandleSelfEffect(config, isForced, currentTickForTick);
                    }
                }
            }
        }

        #region 性能优化：缓存管理

        /// <summary>
        /// 确保缓存上下文已初始化并更新为当前Pawn
        /// 性能优化核心：整个生命周期只创建一次 ConditionCheckContext 对象
        /// </summary>
        private void EnsureCachedContext()
        {
            // 复用同一 Pawn 的上下文时，必须让 Room/Map 的惰性缓存失效：
            // Pawn 可能在两次检查之间换房间或换地图，旧实现只更新时间戳，
            // 已解析过的 Room/Map 会一直停留在首次解析的结果上。
            if (cachedContext != null && lastCachedPawn == pawn)
            {
                // Pawn setter 会重置 Room/Map 的解析标记，且不主动触发 GetRoom()，
                // 保持惰性解析，只有真正读取 Room/Map 的检测器才付这次开销。
                cachedContext.Pawn = pawn;
                cachedContext.CurrentTick = GenTicks.TicksGame;
                return;
            }

            // Pawn发生变化或首次初始化：创建/重建缓存
            if (cachedContext == null)
            {
                cachedContext = new ConditionCheckContext(pawn);
            }
            else
            {
                // 更新现有缓存的Pawn引用；Room/Map 由 setter 失效后按需惰性解析
                cachedContext.Pawn = pawn;
                cachedContext.CurrentTick = GenTicks.TicksGame;
            }

            lastCachedPawn = pawn;

        }

        /// <summary>
        /// 获取缓存的检测上下文（供外部或内部使用）
        /// </summary>
        public ConditionCheckContext GetCachedContext()
        {
            EnsureCachedContext();
            return cachedContext;
        }

        #endregion
    }
}
