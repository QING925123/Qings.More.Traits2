using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits;

/// <summary>
/// 增强版特性数据类，作为 XML 配置的容器
/// 存储在 Def 中，全游戏同名特性共享此数据
/// </summary>
public class TraitDegreeData_Qing : TraitDegreeData
{
    /// <summary>
    /// 健康状态（Hediff）应用配置列表
    /// </summary>
    public List<HediffApplication> hediffApplications;

    /// <summary>
    /// 单个健康状态应用的详细配置
    /// </summary>
    public class HediffApplication
    {
        [MustTranslate]
        public HediffDef hediffDef;                 // 要应用的健康状态定义
        public float mtbDays = -999f;               // 触发天数。默认-999表示未设置。-1为显式立即。
        public int checkIntervalOverride = -1;      // 检查间隔覆盖（Tick）
        public string customHediffAddedMessage;     // 获得状态时的自定义提示
        public bool showMessageOnce = true;         // 是否只提示一次
        public float effectRadius = 0f;             // 影响半径
        public bool affectWholeMap = false;         // 是否影响全图
        public bool affectSelf = true;              // 是否影响小人自身

        /// <summary>
        /// 判定该配置项是否属于"有效配置"（即是否写了至少一个触发条件）
        /// </summary>
        public bool IsConfigured =>
            mtbDays != -999f ||
            onlyWhenDrafted ||
            activateOnKill ||
            effectRadius > 0 ||
            affectWholeMap ||
            onlyDuringRain ||
            onlyDuringClearWeather ||
            requireDarkness.HasValue ||           // 新增：明暗条件
            onlyGiveToPrisoners ||                // 新增：仅给囚犯
            onlyGiveToSlaves ||                   // 新增：仅给奴隶
            dontGiveToPrisoners ||                // 新增：不给囚犯
            dontGiveToSlaves ||                   // 新增：不给奴隶
            (requiredWeathers != null && requiredWeathers.Count > 0);

        /// <summary>
        /// 适用的生长阶段列表
        /// </summary>
        public List<string> developmentalStageStrings;

        private List<DevelopmentalStage> cachedStages;
        public List<DevelopmentalStage> DevelopmentalStages
        {
            get
            {
                if (cachedStages == null && developmentalStageStrings != null)
                {
                    cachedStages = [];
                    foreach (var s in developmentalStageStrings)
                    {
                        if (Enum.TryParse<DevelopmentalStage>(s, true, out var stage))
                            cachedStages.Add(stage);
                    }
                }
                return cachedStages;
            }
        }

        // 目标过滤条件
        public bool onlyAffectMechanoids = false;   // 仅影响机械族
        public bool affectAllies = false;           // 是否影响盟友
        public bool affectEnemies = false;          // 是否影响敌人
        public bool affectAnimals = false;          // 是否影响动物
        public bool affectEveryone = false;         // 是否影响所有人
        public bool drawConnectionLines = false;     // 是否绘制连接线（仅在effectRadius > 0时生效）

        // 新增：囚犯/奴隶过滤条件
        public bool onlyGiveToPrisoners = false;    // 仅给囚犯
        public bool onlyGiveToSlaves = false;       // 仅给奴隶
        public bool dontGiveToPrisoners = false;    // 不给囚犯
        public bool dontGiveToSlaves = false;       // 不给奴隶

        // 触发条件
        public bool onlyWhenDrafted = false;        // 是否仅在征召时生效
        public bool activateOnKill = false;         // 是否在击杀时触发
        public bool killMustBeHumanlike = false;    // 击杀对象必须是人类
        public bool killMustBeAnimal = false;       // 击杀对象必须是动物
        public bool killMustBeMechanoid = false;    // 击杀对象必须是机械

        // 天气条件
        public List<string> requiredWeathers;       // 需要的特定天气
        public bool onlyDuringRain = false;         // 仅在雨天
        public bool onlyDuringClearWeather = false; // 仅在晴天

        // 新增：明暗条件
        public bool? requireDarkness = null;        // null=不限制, true=需要黑暗, false=需要明亮

        public int durationTicks = -1;              // 持续时间
        public BodyPartDef targetBodyPart;          // 指定身体部位
        public bool randomBodyPart = false;         // 是否随机身体部位
        public bool removeAfterDeath = true;        // 来源死亡后是否移除该状态

    }
}

/// <summary>
/// 特性运行实例类
/// 每个 Pawn 的每个特性对应一个独立实例，解决多角色共用 Def 数据的冲突问题
/// </summary>
public class TraitRuntimeInstance(Pawn pawn, TraitDegreeData_Qing data)
{
    public Pawn p = pawn;                                  // 所属的小人
    public TraitDegreeData_Qing data = data;               // 关联的数据配置
    private readonly Dictionary<HediffDef, HashSet<Pawn>> affectedPawns = []; // 记录此实例影响的所有小人

    /// <summary>
    /// 缓存已确认的自管理组件类型，避免重复反射检查
    /// Key: 组件类型, Value: 是否实现 ISelfManagedHediffComp
    /// </summary>
    private static readonly Dictionary<Type, bool> selfManagedCompTypeCache = [];

    /// <summary>
    /// 当小人离开地图时执行的清理逻辑（用于清理光环效果，但保留实例）
    /// </summary>
    public void CleanupRadiusEffects()
    {
        if (data.hediffApplications == null) return;

        foreach (var app in data.hediffApplications)
        {
            // 只清理范围/全图效果，保留自身效果
            if (app.effectRadius > 0f || app.affectWholeMap)
            {
                // 清理该实例影响的所有其他角色的健康状态
                var set = GetAffectedPawnsSet(app.hediffDef);
                foreach (var affectedPawn in set.ToList())
                {
                    if (affectedPawn != null && affectedPawn != p)
                    {
                        RemoveHediffFromPawn(affectedPawn, app.hediffDef);
                    }
                }
                set.Clear();
            }
        }
    }

    /// <summary>
    /// 当小人死亡或失效时执行的清理逻辑
    /// </summary>
    public void OnPawnDeath()
    {
        if (data.hediffApplications == null) return;

        foreach (var app in data.hediffApplications)
        {
            // 如果配置要求死亡后移除
            if (!app.removeAfterDeath) continue;

            // 清理该小人作为"源"辐射给地图上其他人的状态
            if (p.Map != null)
            {
                // 创建副本以避免在遍历过程中集合被修改
                var allPawns = p.Map.mapPawns.AllPawnsSpawned.ToList();
                foreach (var other in allPawns)
                {
                    var h = other.health.hediffSet.GetFirstHediffOfDef(app.hediffDef);
                    if (h != null && h.TryGetComp<HediffComp_TraitSource>()?.sourcePawn == p)
                        other.health.RemoveHediff(h);
                }
            }
            // 清理自身受影响的列表
            RemoveAllHediffsForApplication(app);
        }
    }

    /// <summary>
    /// 核心逻辑：检查并赋予健康状态
    /// </summary>
    /// <param name="baseCheckInterval">基础检查间隔（Tick）</param>
    public void CheckHediffGive(int baseCheckInterval)
    {
        if (p == null || p.Dead || data.hediffApplications == null) return;

        // 1. 先清理已失效的受影响目标
        CleanupAffectedPawns();

        // 2. 遍历配置中的每个应用项
        foreach (var app in data.hediffApplications)
        {
            // 检查是否是自管理健康状态
            bool isSelfManaged = IsSelfManagedHediff(app.hediffDef);

            // 对于自管理健康状态，框架完全不管理它们的生命周期
            // 让健康状态组件自己管理严重度和生命周期
            if (isSelfManaged)
            {
                // 只在健康状态不存在时添加一次
                if (!p.health.hediffSet.HasHediff(app.hediffDef))
                {
                    ApplyToPawn(p, app);
                }
                // 跳过后续的管理逻辑
                continue;
            }

            // 3. 检查前提环境条件（征召、天气、明暗、计时器等）
            bool conditionMet = ShouldApplyHediff(app, baseCheckInterval);

            // 4. 根据模式执行分发逻辑（互斥逻辑）
            if (app.activateOnKill)
            {
                // 击杀触发模式：必须环境达标 且 处于击杀后的活跃期
                if (conditionMet && IsKillEffectActive(app))
                {
                    ApplyKillEffect(app);
                }
                else
                {
                    RemoveAllHediffsForApplication(app);
                }
            }
            else if (app.effectRadius > 0f || app.affectWholeMap)
            {
                // 光环/范围模式：必须环境达标
                if (conditionMet)
                {
                    ApplyRadiusEffect(app);
                }
                else
                {
                    RemoveAllHediffsForApplication(app);
                }
            }
            else if (app.affectSelf)
            {
                // 常规被动/条件模式：必须环境达标
                if (conditionMet)
                {
                    ApplyToPawn(p, app);
                }
                else
                {
                    RemoveAllHediffsForApplication(app);
                }
            }
        }
    }

    /// <summary>
    /// 检查是否满足应用状态的前提条件
    /// </summary>
    private bool ShouldApplyHediff(TraitDegreeData_Qing.HediffApplication app, int baseCheckInterval)
    {
        bool isForced = baseCheckInterval == -1; // 强制触发模式

        // 0. 策划需求：如果什么都没写（除了状态Def），则视为无效配置，不赋予
        if (!app.IsConfigured) return false;

        // 1. 检查提供者硬性环境条件 (征召、天气、明暗)
        if (app.onlyWhenDrafted && !p.Drafted) return false;

        if (p.Map != null)
        {
            // 天气检查
            WeatherDef curWeather = p.Map.weatherManager.curWeather;
            if (app.onlyDuringRain && curWeather.rainRate < 0.01f) return false;
            if (app.onlyDuringClearWeather && (curWeather.rainRate > 0.01f || curWeather.snowRate > 0.01f)) return false;
            if (app.requiredWeathers != null && !app.requiredWeathers.Contains(curWeather.defName)) return false;

            // 明暗检查（新增） - 修正API调用
            if (app.requireDarkness.HasValue)
            {
                // 使用正确的API：GroundGlowAt
                float glow = p.Map.glowGrid.GroundGlowAt(p.Position);
                bool isDark = glow < 0.3f;
                if (app.requireDarkness.Value != isDark) return false;
            }
        }

        // 2. 处理显式立即模式 (mtbDays = -1) 或 处于强制初始化流程
        if (app.mtbDays == -1f || isForced)
        {
            return true;
        }

        // 3. 处理仅条件驱动模式 (未写 mtbDays，但环境条件已通过)
        if (app.mtbDays == -999f)
        {
            return true; // 只要能走到这一步且没写时间，说明环境已满足，直接赋予
        }

        // 4. 处理计时器模式 (mtbDays > 0)

        // 如果已经拥有该状态，必须返回 true 以维持现状
        if (p.health.hediffSet.HasHediff(app.hediffDef))
        {
            Current.Game.GetComponent<GameComponent_QingTraits>().ClearRemainingTicks(p, app.hediffDef);
            return true;
        }

        // 正常计时逻辑
        int interval = app.checkIntervalOverride > 0 ? app.checkIntervalOverride : baseCheckInterval;
        if (interval != -1 && !GenTicks.IsTickInterval(interval)) return false;

        var manager = Current.Game.GetComponent<GameComponent_QingTraits>();
        int remaining = manager.GetRemainingTicks(p, app.hediffDef);

        if (remaining < 0)
        {
            remaining = Rand.Range(0, (int)(app.mtbDays * 60000));
            manager.SetRemainingTicks(p, app.hediffDef, remaining);
        }

        remaining -= interval;

        if (remaining <= 0)
        {
            manager.ClearRemainingTicks(p, app.hediffDef);
            return true;
        }

        manager.SetRemainingTicks(p, app.hediffDef, remaining);

        if (interval >= 180 && Qing_Mod.Settings.ShowDebugLog)
        {
            LogUtil.Message($"[特性计时] {p.LabelShort}: 还剩 {(float)remaining / 60000f:F2}天 获得 {app.hediffDef.defName}");
        }
        return false;
    }

    /// <summary>
    /// 将状态应用到指定 Pawn
    /// </summary>
    private void ApplyToPawn(Pawn target, TraitDegreeData_Qing.HediffApplication app)
    {
        if (app.hediffDef == null || !IsValidTarget(target, app)) return;

        BodyPartRecord part = null;
        if (app.targetBodyPart != null)
        {
            part = target.RaceProps.body.AllParts.FirstOrDefault(x => x.def == app.targetBodyPart);
        }
        else if (app.randomBodyPart)
        {
            part = target.RaceProps.body.AllParts.RandomElement();
        }

        // 检查是否是自管理健康状态
        bool isSelfManaged = IsSelfManagedHediff(app.hediffDef);

        // 重复性检查：只检查本mod添加的Hediff，避免误删其他mod的Hediff
        if (app.targetBodyPart == null && !app.randomBodyPart)
        {
            // 非部位应用：检查是否已有本mod添加的同名Hediff
            var existingHediff = target.health.hediffSet.hediffs.FirstOrDefault(h => h.def == app.hediffDef);
            if (existingHediff != null)
            {
                // 对于自管理健康状态，只要存在就跳过
                if (isSelfManaged)
                {
                    return;
                }

                var sourceComp = existingHediff.TryGetComp<HediffComp_TraitSource>();
                if (sourceComp != null && sourceComp.sourcePawn != null)
                {
                    // 已有本mod添加的Hediff，跳过以避免重复赋予
                    // 这样可以让健康状态组件自行管理严重度，避免因框架重复赋予导致的严重度重置
                    return;
                }
            }
        }
        else if (part != null)
        {
            // 部位应用：检查该部位是否已有本mod添加的同名Hediff
            var existingHediff = target.health.hediffSet.hediffs.FirstOrDefault(h => h.def == app.hediffDef && h.Part == part);
            if (existingHediff != null)
            {
                // 对于自管理健康状态，只要存在就跳过
                if (isSelfManaged)
                {
                    return;
                }

                var sourceComp = existingHediff.TryGetComp<HediffComp_TraitSource>();
                if (sourceComp != null && sourceComp.sourcePawn != null)
                {
                    // 已有本mod添加的Hediff，跳过以避免重复赋予
                    // 这样可以让健康状态组件自行管理严重度，避免因框架重复赋予导致的严重度重置
                    return;
                }
            }
        }

        // 创建并应用 Hediff
        var hediff = HediffMaker.MakeHediff(app.hediffDef, target, part);
        if (hediff is HediffWithComps hwc)
        {
            // 确保 comps 列表已初始化
            hwc.comps ??= [];

            var sourceComp = hwc.TryGetComp<HediffComp_TraitSource>();
            if (sourceComp == null)
            {
                sourceComp = new HediffComp_TraitSource { parent = hwc };
                hwc.comps.Add(sourceComp);
            }
            sourceComp.sourcePawn = p;

            // 如果配置了效果半径或影响盟友/敌人，添加视觉效果组件
            if (app.effectRadius > 0f || app.affectAllies || app.affectEnemies || app.affectEveryone)
            {
                var visualComp = hwc.TryGetComp<HediffComp_TraitDraftVisualEffect>();
                if (visualComp == null)
                {
                    var visualProps = new HediffCompProperties_TraitDraftVisualEffect
                    {
                        effectRadius = app.effectRadius,
                        affectAllies = app.affectAllies,
                        affectEnemies = app.affectEnemies,
                        affectEveryone = app.affectEveryone,
                        affectAnimals = app.affectAnimals,
                        onlyWhenDrafted = app.onlyWhenDrafted,
                        drawConnectionLines = app.drawConnectionLines
                    };
                    visualComp = new HediffComp_TraitDraftVisualEffect { parent = hwc, props = visualProps };
                    hwc.comps.Add(visualComp);
                }

                // 初始化地图组件（用于绘制范围圈）
                if (target.Map != null)
                {
                    TraitDraftVisualDrawer.GetOrCreate(target.Map);
                }
            }
        }
        target.health.AddHediff(hediff);

        if (Qing_Mod.Settings.ShowDebugLog)
            LogUtil.Message($"[状态应用] {target.LabelShort} 获得了 {app.hediffDef.defName}");

        // 消息提示 (仅在当前玩家地图且首次获得时，且通知开启时)
        if (!app.customHediffAddedMessage.NullOrEmpty() && target.Map != null && target.Map == Find.CurrentMap && Qing_Mod.Settings.ShowTraitNotifications)
        {
            if (!app.showMessageOnce || !IsPawnAffected(target, app.hediffDef))
            {
                Messages.Message(app.customHediffAddedMessage.Translate(target.Named("PAWN")), target, MessageTypeDefOf.NeutralEvent);
            }
        }
    }

    /// <summary>
    /// 应用范围/地图全域效果
    /// </summary>
    private void ApplyRadiusEffect(TraitDegreeData_Qing.HediffApplication app)
    {
        if (p.Map == null) return;
        float radius = app.affectWholeMap ? 999f : app.effectRadius;
        bool isSelfManaged = IsSelfManagedHediff(app.hediffDef);

        foreach (var target in p.Map.mapPawns.AllPawnsSpawned)
        {
            bool inRange = target.Position.DistanceTo(p.Position) <= radius;
            if (inRange && IsValidTarget(target, app))
            {
                var set = GetAffectedPawnsSet(app.hediffDef);
                if (!set.Contains(target))
                {
                    ApplyToPawn(target, app);
                    set.Add(target);
                }
            }
            else if (IsPawnAffected(target, app.hediffDef) && !isSelfManaged)
            {
                // 对于自管理健康状态，不要移除
                RemoveHediffFromPawn(target, app.hediffDef);
                GetAffectedPawnsSet(app.hediffDef).Remove(target);
            }
        }
    }

    private bool IsValidTarget(Pawn target, TraitDegreeData_Qing.HediffApplication app)
    {
        if (target.Dead || !target.Spawned || target.Map != p.Map) return false;

        // 1. 生命阶段过滤
        var stages = app.DevelopmentalStages;
        if (stages != null && !stages.Contains(target.DevelopmentalStage)) return false;

        // 2. 机械族过滤
        if (app.onlyAffectMechanoids && !target.RaceProps.IsMechanoid) return false;

        // 3. 奴隶/囚犯特殊处理
        bool isPrisoner = target.IsPrisonerOfColony;
        bool isSlave = target.IsSlaveOfColony;

        // "仅给"条件优先
        if (app.onlyGiveToPrisoners && !isPrisoner) return false;
        if (app.onlyGiveToSlaves && !isSlave) return false;

        // "不给"条件
        if (app.dontGiveToPrisoners && isPrisoner) return false;
        if (app.dontGiveToSlaves && isSlave) return false;

        // 4. 如果是"仅给囚犯/奴隶"模式，跳过动物和派系过滤
        if (app.onlyGiveToPrisoners || app.onlyGiveToSlaves)
        {
            if (target == p) return app.affectSelf;
            return true;  // 直接通过，因为已经通过了onlyGiveTo检查
        }

        // 5. 动物过滤（只在非"仅给"模式下生效）
        if (!app.affectAnimals && target.RaceProps.Animal) return false;

        if (target == p) return app.affectSelf;
        if (app.affectEveryone) return true;

        // 6. 派系过滤
        if (app.affectAllies && (target.Faction == p.Faction || (p.Faction != null && !target.HostileTo(p.Faction)))) return true;
        if (app.affectEnemies && p.Faction != null && target.HostileTo(p.Faction)) return true;

        return false;
    }

    private void CleanupAffectedPawns()
    {
        foreach (var app in data.hediffApplications)
        {
            var set = GetAffectedPawnsSet(app.hediffDef);
            foreach (var pawn in set.ToList())
            {
                if (pawn == null || pawn.Dead || pawn.Map != p.Map || (app.effectRadius > 0 && p.Map != null && pawn.Position.DistanceTo(p.Position) > app.effectRadius))
                {
                    if (pawn != null && pawn.Dead && !app.removeAfterDeath) continue;
                    RemoveHediffFromPawn(pawn, app.hediffDef);
                    set.Remove(pawn);
                }
            }
        }
    }

    private HashSet<Pawn> GetAffectedPawnsSet(HediffDef def)
    {
        if (!affectedPawns.TryGetValue(def, out var set)) affectedPawns[def] = set = [];
        return set;
    }

    private bool IsPawnAffected(Pawn pawn, HediffDef def) => affectedPawns.TryGetValue(def, out var set) && set.Contains(pawn);

    private void RemoveHediffFromPawn(Pawn pawn, HediffDef def)
    {
        if (pawn?.health?.hediffSet == null || def == null) return;

        // 收集所有需要移除的Hediff
        var hediffsToRemove = new List<Hediff>();

        foreach (var h in pawn.health.hediffSet.hediffs)
        {
            if (h.def == def)
            {
                // 检查是否是本mod添加的Hediff
                var sourceComp = h.TryGetComp<HediffComp_TraitSource>();
                if (sourceComp != null && sourceComp.sourcePawn != null)
                {
                    // 关键修复：不仅清理由当前特性实例添加的Hediff，还清理所有由本mod添加的Hediff
                    // 这样可以防止特性被挤掉后Hediff残留的问题
                    if (sourceComp.sourcePawn == this.p)
                    {
                        // 由当前特性实例添加的Hediff，直接移除
                        hediffsToRemove.Add(h);
                    }
                    else if (Qing_Mod.Settings.ShowDebugLog)
                    {
                        // 记录其他来源的Hediff，便于调试
                        LogUtil.Message($"[Hediff清理] 检测到 {pawn.LabelShort} 有来自 {sourceComp.sourcePawn.LabelShort} 的 {def.defName}，但当前特性实例是 {this.p.LabelShort}");
                    }
                }
            }
        }

        // 移除所有由当前特性实例添加的Hediff
        foreach (var h in hediffsToRemove)
        {
            pawn.health.RemoveHediff(h);
        }

        // 关键修复：如果当前pawn就是特性持有者，尝试清理所有可能残留的Hediff
        if (pawn == this.p)
        {
            CleanupAllOrphanedHediffs(pawn, def);
        }
    }

    /// <summary>
    /// 清理所有孤儿Hediff：没有对应特性但由本mod添加的Hediff
    /// </summary>
    private void CleanupAllOrphanedHediffs(Pawn pawn, HediffDef targetDef = null)
    {
        if (pawn?.health?.hediffSet == null) return;

        // 获取当前所有特性
        var currentTraits = pawn.story?.traits?.allTraits;
        if (currentTraits == null) return;

        // 收集所有需要移除的Hediff
        var hediffsToRemove = new List<Hediff>();

        foreach (var h in pawn.health.hediffSet.hediffs)
        {
            // 如果指定了目标Def，只处理该Def的Hediff
            if (targetDef != null && h.def != targetDef) continue;

            // 检查是否是本mod添加的Hediff
            var sourceComp = h.TryGetComp<HediffComp_TraitSource>();
            if (sourceComp != null && sourceComp.sourcePawn != null && sourceComp.sourcePawn == pawn)
            {
                // 检查这个Hediff是否还有对应的特性
                bool hasCorrespondingTrait = false;
                
                // 遍历当前所有特性，检查是否有特性会添加这个Hediff
                foreach (var trait in currentTraits)
                {
                    if (trait.CurrentData is TraitDegreeData_Qing qingData && qingData.hediffApplications != null)
                    {
                        foreach (var app in qingData.hediffApplications)
                        {
                            if (app.hediffDef == h.def)
                            {
                                hasCorrespondingTrait = true;
                                break;
                            }
                        }
                    }
                    if (hasCorrespondingTrait) break;
                }

                // 如果没有对应的特性，标记为需要移除
                if (!hasCorrespondingTrait)
                {
                    hediffsToRemove.Add(h);
                }
            }
        }

        // 移除所有孤儿Hediff
        foreach (var h in hediffsToRemove)
        {
            pawn.health.RemoveHediff(h);
        }

        // 记录清理日志
        if (hediffsToRemove.Count > 0 && Qing_Mod.Settings.ShowDebugLog)
        {
            LogUtil.Message($"[孤儿Hediff清理] 清理了 {pawn.LabelShort} 的 {hediffsToRemove.Count} 个孤儿Hediff");
        }
    }

    public void RemoveAllHediffsForApplication(TraitDegreeData_Qing.HediffApplication app)
    {
        // 1. 清理辐射出的目标
        var set = GetAffectedPawnsSet(app.hediffDef);
        foreach (var pawn in set.ToList())
        {
            RemoveHediffFromPawn(pawn, app.hediffDef);
            set.Remove(pawn);
        }

        // 2. 关键修复：清理小人自身的状态
        // 默认总是清理自身状态，除非明确指定 affectSelf 为 false
        // 这是因为旧框架的配置通常不包含 affectSelf 字段，默认为 false
        if (app.affectSelf || app.effectRadius <= 0f)
        {
            RemoveHediffFromPawn(p, app.hediffDef);
        }
    }

    /// <summary>
    /// 判断健康状态是否由组件自行管理严重度
    /// 对于这类健康状态，框架不应因条件不满足而移除它们
    /// 使用缓存优化避免重复反射检查
    /// </summary>
    private bool IsSelfManagedHediff(HediffDef hediffDef)
    {
        if (hediffDef == null) return false;
        if (hediffDef.hediffClass != typeof(HediffWithComps)) return false;
        if (hediffDef.comps == null) return false;

        foreach (var comp in hediffDef.comps)
        {
            if (comp.compClass == null) continue;

            // 先查本地缓存
            if (selfManagedCompTypeCache.TryGetValue(comp.compClass, out bool isSelfManaged))
            {
                if (isSelfManaged) return true;
                continue;
            }

            // 本地缓存未命中，检查全局配置管理器
            if (SelfManagedHediffConfigManager.IsSelfManagedComp(comp.compClass))
            {
                selfManagedCompTypeCache[comp.compClass] = true;
                return true;
            }

            // 最后进行接口检查并缓存结果
            bool implementsInterface = typeof(ISelfManagedHediffComp).IsAssignableFrom(comp.compClass);
            selfManagedCompTypeCache[comp.compClass] = implementsInterface;

            if (implementsInterface) return true;
        }

        return false;
    }

    private bool IsKillEffectActive(TraitDegreeData_Qing.HediffApplication app)
    {
        if (!app.activateOnKill) return false;

        var manager = Current.Game.GetComponent<GameComponent_QingTraits>();
        int lastKillTick = manager.GetLastKillTick(p, app.hediffDef);

        if (lastKillTick <= 0) return false;

        int elapsed = GenTicks.TicksGame - lastKillTick;
        bool isActive = app.durationTicks <= 0 || elapsed < app.durationTicks;

        if (Qing_Mod.Settings.ShowDebugLog)
        {
            if (isActive)
                LogUtil.Message($"[击杀状态校验] {p.LabelShort}: 特性激活中 (已过 {elapsed}/{app.durationTicks} 刻)");
            else if (elapsed >= app.durationTicks && elapsed < app.durationTicks + 200) // 刚过期时打印一次
                LogUtil.Message($"[击杀状态校验] {p.LabelShort}: 特性效果已过期");
        }

        return isActive;
    }

    private void ApplyKillEffect(TraitDegreeData_Qing.HediffApplication app)
    {
        if (app.affectSelf) ApplyToPawn(p, app);
        if (app.effectRadius > 0f) ApplyRadiusEffect(app);
    }

    public void NotifyKilled(Pawn victim)
    {
        if (data.hediffApplications == null || victim == null) return;

        if (Qing_Mod.Settings.ShowDebugLog)
            LogUtil.Message($"[击杀分发] {p.LabelShort} 正在评估对 {victim.LabelShort} 的击杀上报...");

        var manager = Current.Game.GetComponent<GameComponent_QingTraits>();

        foreach (var app in data.hediffApplications.Where(a => a.activateOnKill))
        {
            bool match = true;
            if (app.killMustBeHumanlike && !victim.RaceProps.Humanlike) match = false;
            else if (app.killMustBeAnimal && !victim.RaceProps.Animal) match = false;
            else if (app.killMustBeMechanoid && !victim.RaceProps.IsMechanoid) match = false;

            if (!match)
            {
                if (Qing_Mod.Settings.ShowDebugLog)
                    LogUtil.Message($"[击杀匹配失败] {victim.LabelShort} 不满足 {app.hediffDef.defName} 的物种过滤要求");
                continue;
            }

            manager.SetLastKillTick(p, app.hediffDef, GenTicks.TicksGame);

            if (Qing_Mod.Settings.ShowDebugLog)
                LogUtil.Message($"[击杀匹配成功] {p.LabelShort} 激活了 {app.hediffDef.defName}，记录刻: {GenTicks.TicksGame}");
        }
    }
}