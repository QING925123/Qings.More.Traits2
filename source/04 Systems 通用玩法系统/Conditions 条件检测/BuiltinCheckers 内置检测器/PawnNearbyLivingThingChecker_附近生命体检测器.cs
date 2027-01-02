using System;
using System.Collections.Generic;
using QING_Traits.Utilities;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    #region 枚举定义

    /// <summary>
    /// 附近生命体检测模式
    /// 统一支持所有生命体类型的检测逻辑
    /// </summary>
    public enum NearbyLivingThingCheckMode
    {
        /// <summary>
        /// 检测附近是否有符合条件的生命体
        /// </summary>
        HasTarget,

        /// <summary>
        /// 检测附近符合条件的生命体数量是否在范围内
        /// </summary>
        CountTargets,

        /// <summary>
        /// 检测附近是否有特定特性的生命体
        /// </summary>
        HasTargetWithTrait,

        /// <summary>
        /// 检测附近是否有敌对生命体
        /// </summary>
        HasHostileTarget,

        /// <summary>
        /// 检测附近是否有友方生命体（同派系且非敌对）
        /// </summary>
        HasFriendlyTarget,

        /// <summary>
        /// 检测附近是否有野生动物（仅对Animal目标类型有效）
        /// </summary>
        HasWildTarget
    }

    /// <summary>
    /// 目标生命体类型
    /// 使用 [Flags] 支持组合，例如 Animal | Mechanoid 可同时检测动物和机械体
    /// </summary>
    [Flags]
    public enum LivingThingKind
    {
        /// <summary>
        /// 无（无效值，不应单独使用）
        /// </summary>
        None = 0,

        /// <summary>
        /// 人类类角色（RaceProps.Humanlike == true）
        /// </summary>
        Humanlike = 1 << 0,

        /// <summary>
        /// 动物（RaceProps.Animal == true）
        /// </summary>
        Animal = 1 << 1,

        /// <summary>
        /// 机械体（RaceProps.IsMechanoid == true）
        /// </summary>
        Mechanoid = 1 << 2,

        /// <summary>
        /// 异象DLC实体（RaceProps.IsAnomalyEntity == true）
        /// 需要Anomaly DLC激活才能正常工作，包括金属怪形、蹒跚者、嵌合兽等
        /// </summary>
        Entity = 1 << 3,

        /// <summary>
        /// 所有生命体（Humanlike | Animal | Mechanoid | Entity）
        /// </summary>
        All = Humanlike | Animal | Mechanoid | Entity
    }

    /// <summary>
    /// 敌对性过滤模式
    /// 控制检测结果按敌对关系筛选
    /// </summary>
    public enum HostileFilterMode
    {
        /// <summary>
        /// 不限制敌对关系，返回所有符合其他条件的生命体
        /// </summary>
        Any,

        /// <summary>
        /// 只返回对检测者敌对的生命体
        /// </summary>
        HostileOnly,

        /// <summary>
        /// 只返回非敌对的生命体（友方+中立）
        /// </summary>
        NonHostile,

        /// <summary>
        /// 只返回同派系的友方生命体
        /// </summary>
        SameFactionOnly
    }

    #endregion

    /// <summary>
    /// 附近生命体检测器（统一版）
    /// 将原来分散的 PawnNearbyPawnChecker / PawnNearbyAnimalChecker / PawnNearbyMechanoidChecker
    /// 合并为一个统一的检测器，通过配置参数控制目标类型和检测行为。
    ///
    /// 设计原则：
    /// - 单一入口：所有"附近有什么"的检测都走这里
    /// - 可扩展：新增目标类型只需扩展 LivingThingKind 枚举
    /// - 按 GenRadial.RadialPattern 扫描，仅对多格角色去重
    /// - 向后兼容：原有三个检测器通过桥接层委托到此检测器
    /// </summary>
    public class PawnNearbyLivingThingChecker : ConditionCheckerBase
    {
        #region 基础属性

        /// <summary>
        /// 检测器唯一标识符
        /// </summary>
        public override string CheckerId => "PawnNearbyLivingThingChecker";

        #endregion

        #region 配置参数 —— 目标类型

        /// <summary>
        /// 目标生命体类型（可多选组合）
        /// 默认检测所有生命体
        /// </summary>
        public LivingThingKind TargetKinds { get; set; } = LivingThingKind.All;

        #endregion

        #region 配置参数 —— 检测模式

        /// <summary>
        /// 检测模式
        /// 决定检测成功条件和结果解读方式
        /// </summary>
        public NearbyLivingThingCheckMode CheckMode { get; set; } = NearbyLivingThingCheckMode.HasTarget;

        #endregion

        #region 配置参数 —— 空间范围

        /// <summary>
        /// 检测半径（格）
        /// </summary>
        public float DetectionRadius { get; set; } = 10f;

        #endregion

        #region 配置参数 —— 基础过滤

        /// <summary>
        /// 是否排除自己
        /// 默认 true，避免检测到自己
        /// </summary>
        public bool ExcludeSelf { get; set; } = true;

        /// <summary>
        /// 是否要求存活
        /// 默认 true，跳过已死亡的单位
        /// </summary>
        public bool RequireAlive { get; set; } = true;

        /// <summary>
        /// 敌对性过滤模式
        /// 默认 Any，不限制敌对关系
        /// </summary>
        public HostileFilterMode HostileMode { get; set; } = HostileFilterMode.Any;

        #endregion

        #region 配置参数 —— 数量过滤

        /// <summary>
        /// 最小数量（用于 CountTargets 模式）
        /// 默认 1，至少需要找到1个目标
        /// </summary>
        public int MinCount { get; set; } = 1;

        /// <summary>
        /// 最大数量（-1 表示无限制）
        /// 用于 CountTargets 模式的上限判断
        /// </summary>
        public int MaxCount { get; set; } = -1;

        #endregion

        #region 配置参数 —— 特性过滤

        /// <summary>
        /// 需要的特性 Def 名称列表
        /// 用于 HasTargetWithTrait 模式
        /// 注意：只有拥有 story.traits 的 Pawn 才能被特性匹配（通常只对 Humanlike 有效）
        /// </summary>
        public List<string> RequiredTraitDefNames { get; set; } = [];

        #endregion

        #region 配置参数 —— 特殊过滤

        /// <summary>
        /// 要求正在执行的工作定义
        /// 仅对 Humanlike 类型有意义（动物和机械体的工作系统不同）
        /// 设置后只返回正在执行该工作的目标
        /// </summary>
        public JobDef RequiredJobDef { get; set; } = null;

        /// <summary>
        /// 是否要求野生动物
        /// 仅对 Animal 目标类型有效
        /// 设置为 true 时，只返回无派系或处于狂暴状态的动物
        /// </summary>
        public bool RequireWild { get; set; } = false;

        #endregion

        #region 核心检测逻辑

        // 布尔缓存不能恢复目标数量，计数模式必须填充当前调用的上下文。
        protected override bool UseTickCache => CheckMode != NearbyLivingThingCheckMode.CountTargets;

        [ThreadStatic] private static List<Pawn> nearbyBuffer;

        private bool Eligible(Pawn source, Pawn target) =>
            !(ExcludeSelf && source == target) && !(RequireAlive && target.Dead) &&
            (RequiredJobDef == null || target.CurJob?.def == RequiredJobDef) &&
            MatchesTargetKind(target) && (!RequireWild || IsWildAnimal(target)) &&
            MatchesHostileFilter(target, source);

        protected override bool DoCheck(ConditionCheckContext context)
        {
            Pawn source = context.Pawn;
            if (source?.Map == null) return false;
            Map map = source.MapHeld;
            IntVec3 center = source.PositionHeld;
            int cells = GenRadial.NumCellsInRadius(DetectionRadius);
            int count = 0;
            // 保留有顺序要求的详情查询和小范围早退。大范围无详情查询按原版最后一格确定边界。
            if (!context.IncludeDetail &&
                cells >= 128 && DetectionRadius <= 64f && DetectionRadius >= 0f)
            {
                var roster = map.mapPawns.AllPawnsSpawned;
                if (roster.Count > 0 && cells > roster.Count * 2)
                {
                    var edge = GenRadial.RadialPattern[cells - 1];
                    int limit = edge.x * edge.x + edge.z * edge.z;
                    // 无详情的存在性查询只需一个确定命中。计数必须等多格检查完成后才写入上下文。
                    bool? result = CheckMode == NearbyLivingThingCheckMode.CountTargets
                        ? CountNearby(context, source, map, roster, center, limit)
                        : AnyNearby(context, source, map, roster, center, limit);
                    if (result.HasValue) return result.Value;
                    PerfMonitor.Add(PerfCounter.NearbyLarge);
                }
            }
            using var radial = PerfMonitor.Measure(PerfModule.NearbyCells);
            PerfMonitor.Add(PerfCounter.NearbyRadial);
            HashSet<Pawn> large = null;

            // 保持原版径向顺序与边界，只有多格角色才需要去重。
            for (int i = 0; i < cells; i++)
            {
                IntVec3 cell = center + GenRadial.RadialPattern[i];
                if (!cell.InBounds(map)) continue;
                var things = cell.GetThingList(map);
                for (int j = 0; j < things.Count; j++)
                {
                    if (things[j] is not Pawn target) continue;
                    if ((target.def.size.x > 1 || target.def.size.z > 1) &&
                        !(large ??= new HashSet<Pawn>()).Add(target)) continue;
                    PerfMonitor.Candidate();
                    if (!Eligible(source, target)) continue;
                    if (CheckMode == NearbyLivingThingCheckMode.CountTargets)
                    {
                        if (++count > MaxCount && MaxCount > 0) return false;
                    }
                    else if (MatchesMode(context, target)) return true;
                }
            }
            return CheckMode == NearbyLivingThingCheckMode.CountTargets && FinishCount(context, count);
        }

        // null 表示遇到多格角色，需要按占用格检测。先前命中的单格角色本身已足以证明存在。
        private bool? AnyNearby(ConditionCheckContext context, Pawn source, Map map,
            IReadOnlyList<Pawn> roster, IntVec3 center, int limit)
        {
            using var sample = PerfMonitor.Measure(PerfModule.NearbyAny);
            PerfMonitor.Add(PerfCounter.NearbyDirect);
            for (int i = 0; i < roster.Count; i++)
            {
                Pawn target = roster[i];
                if (target == null) continue;
                var size = target.def.size;
                if (size.x > 1 || size.z > 1) return null;
                if (!WithinLimit(target.Position, center, limit) || !target.Spawned || target.Map != map) continue;
                PerfMonitor.Candidate();
                if (Eligible(source, target) && MatchesMode(context, target)) return true;
            }
            return false;
        }

        private bool? CountNearby(ConditionCheckContext context, Pawn source, Map map,
            IReadOnlyList<Pawn> roster, IntVec3 center, int limit)
        {
            // 冷网格没有复用收益，直接扫描还可省去排序和第二次精确距离检查。
            bool direct = roster.Count <= 1024 || !RadiusGrid.IsWarm(map, roster.Count);
            using var sample = PerfMonitor.Measure(direct ? PerfModule.NearbyScan : PerfModule.NearbyGrid);
            PerfMonitor.Add(direct ? PerfCounter.NearbyDirect : PerfCounter.NearbyGridCalls);
            var buffer = nearbyBuffer ?? new List<Pawn>();
            nearbyBuffer = null;
            try
            {
                bool ready = direct ? CollectNearby(roster, center, limit, buffer)
                    : RadiusGrid.Collect(map, roster, center, (float)Math.Ceiling(DetectionRadius), buffer, true);
                if (!ready) return null;
                int count = 0;
                foreach (var target in buffer)
                {
                    if (target == null || !target.Spawned || target.Map != map) continue;
                    if (!direct && !WithinLimit(target.Position, center, limit)) continue;
                    PerfMonitor.Candidate();
                    if (!Eligible(source, target)) continue;
                    if (++count > MaxCount && MaxCount > 0) return false;
                }
                return FinishCount(context, count);
            }
            finally { buffer.Clear(); nearbyBuffer = buffer; }
        }

        // 单次查询直接按名单顺序收集，避免建桶和排序。全名单确认无多格角色后才调用条件判定。
        private static bool CollectNearby(IReadOnlyList<Pawn> roster, IntVec3 center, int limit, List<Pawn> buffer)
        {
            for (int i = 0; i < roster.Count; i++)
            {
                var target = roster[i];
                if (target == null) continue;
                var size = target.def.size;
                if (size.x > 1 || size.z > 1) return false;
                if (WithinLimit(target.Position, center, limit)) buffer.Add(target);
            }
            return true;
        }

        private static bool WithinLimit(IntVec3 pos, IntVec3 center, int limit)
        {
            int dx = pos.x - center.x, dz = pos.z - center.z;
            return dx * dx + dz * dz <= limit;
        }

        private bool FinishCount(ConditionCheckContext context, int count)
        {
            if (count < MinCount) return false;
            context.SetExtraData("targetCount", count);
            if (TargetKinds == LivingThingKind.Mechanoid) context.SetExtraData("mechanoidCount", count);
            if (context.IncludeDetail)
            {
                string max = MaxCount > 0 ? MaxCount.ToString() : "∞";
                context.ResultDetail = "QING_NearbyLivingThing_CountTargets".Translate(count, MinCount, max);
            }
            return true;
        }

        private bool MatchesMode(ConditionCheckContext context, Pawn target)
        {
            string key;
            switch (CheckMode)
            {
                case NearbyLivingThingCheckMode.HasTarget:
                    if (context.IncludeDetail) context.ResultDetail = "QING_NearbyLivingThing_HasTarget".Translate();
                    return true;
                case NearbyLivingThingCheckMode.HasTargetWithTrait:
                    if (RequiredTraitDefNames == null || target.story?.traits == null) return false;
                    foreach (string name in RequiredTraitDefNames)
                    {
                        var trait = DefDatabase<TraitDef>.GetNamedSilentFail(name);
                        if (trait == null || !target.story.traits.HasTrait(trait)) continue;
                        if (context.IncludeDetail)
                            context.ResultDetail = "QING_NearbyLivingThing_HasTargetWithTrait".Translate(trait.LabelCap);
                        return true;
                    }
                    return false;
                case NearbyLivingThingCheckMode.HasHostileTarget when HostileMode == HostileFilterMode.HostileOnly || target.HostileTo(context.Pawn):
                    key = "QING_NearbyLivingThing_HasHostileTarget";
                    break;
                case NearbyLivingThingCheckMode.HasFriendlyTarget when target.Faction == context.Pawn.Faction &&
                    (HostileMode is HostileFilterMode.NonHostile or HostileFilterMode.SameFactionOnly || !target.HostileTo(context.Pawn)):
                    key = "QING_NearbyLivingThing_HasFriendlyTarget";
                    break;
                case NearbyLivingThingCheckMode.HasWildTarget when IsWildAnimal(target):
                    key = "QING_NearbyLivingThing_HasWildTarget";
                    break;
                default:
                    return false;
            }
            if (context.IncludeDetail) context.ResultDetail = key.Translate(target.LabelShort);
            return true;
        }

        /// <summary>
        /// 检查 Pawn 是否匹配配置的目标类型
        /// </summary>
        /// <param name="pawn">待检查的 Pawn</param>
        /// <returns>是否属于目标类型</returns>
        private bool MatchesTargetKind(Pawn pawn)
        {
            // 使用位运算检查是否匹配任一选中的目标类型
            if ((TargetKinds & LivingThingKind.Humanlike) != 0 && pawn.RaceProps.Humanlike)
                return true;

            if ((TargetKinds & LivingThingKind.Animal) != 0 && pawn.RaceProps.Animal)
                return true;

            if ((TargetKinds & LivingThingKind.Mechanoid) != 0 && pawn.RaceProps.IsMechanoid)
                return true;

            // 异象DLC实体检测（需要DLC激活）
            // IsAnomalyEntity 是 RimWorld Anomaly DLC 新增的 RaceProps 属性
            // 用于标识金属怪形、蹒跚者、嵌合兽等异象实体
            if ((TargetKinds & LivingThingKind.Entity) != 0
                && ModDetectionUtility.IsAnomalyActive
                && pawn.RaceProps.IsAnomalyEntity)
                return true;

            return false;
        }

        /// <summary>
        /// 检查 Pawn 是否匹配敌对性过滤条件
        /// </summary>
        /// <param name="target">待检查的目标</param>
        /// <param name="source">检测源（用于判断敌对关系）</param>
        /// <returns>是否通过敌对性过滤</returns>
        private bool MatchesHostileFilter(Pawn target, Pawn source)
        {
            return HostileMode switch
            {
                HostileFilterMode.Any => true,
                HostileFilterMode.HostileOnly => target.HostileTo(source),
                HostileFilterMode.NonHostile => !target.HostileTo(source),
                HostileFilterMode.SameFactionOnly => target.Faction == source.Faction && !target.HostileTo(source),
                _ => true,
            };
        }

        /// <summary>
        /// 判断动物是否为野生动物
        /// 野生动物定义：无派系 或 处于狂暴精神状态
        /// </summary>
        /// <param name="pawn">待检查的动物 Pawn</param>
        /// <returns>是否为野生动物</returns>
        private static bool IsWildAnimal(Pawn pawn)
        {
            // 无派系 → 野生动物
            if (pawn.Faction == null)
                return true;

            // 狂暴状态 → 视为野生动物
            if (pawn.InAggroMentalState)
                return true;

            return false;
        }

        #endregion
    }
}
