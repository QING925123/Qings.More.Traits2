using System.Collections.Generic;
using System;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 身体部位检测模式
    /// 定义身体部位检测的各种维度
    /// </summary>
    public enum BodyPartCheckMode
    {
        /// <summary>
        /// 缺失特定身体部位（永久性缺失）
        /// </summary>
        MissingBodyPart,

        /// <summary>
        /// 拥有义肢/假体
        /// </summary>
        HasProsthetic,

        /// <summary>
        /// 特定部位受伤或受损
        /// </summary>
        BodyPartInjured,

        /// <summary>
        /// 有旧伤（默认仅永久性伤害）
        /// </summary>
        HasOldInjury,

        /// <summary>
        /// 部位存在且没有伤口，不等同于所有身体能力正常
        /// </summary>
        BodyPartHealthy,

        /// <summary>
        /// 严重度超过阈值的Hediff
        /// </summary>
        HediffSeverityAboveThreshold,

        /// <summary>
        /// 特定类型的Hediff存在
        /// </summary>
        HasSpecificHediffType,
        BodyPartPresent,
        NaturalBodyPart,
        BodyPartHealthPercentage
    }

    // 配置在首次使用前完成。每个参数组合独立持有实例，绝不修改注册中心的默认实例。
    public class PawnBodyPartChecker : ConfigurableConditionChecker
    {
        public BodyPartCheckMode Mode { get; set; }
        public BodyPartDef TargetBodyPartDef { get; set; }
        public List<string> TargetBodyPartDefNames { get; set; }
        public ThingDef ProstheticDef { get; set; }
        public List<string> ProstheticDefNames { get; set; }
        public HediffDef TargetHediffType { get; set; }
        public List<string> TargetHediffTypeDefNames { get; set; }
        public float MinInjurySeverity { get; set; }
        public float MaxInjurySeverity { get; set; } = float.MaxValue;
        private bool? permanentOnly;
        public bool PermanentOnly
        {
            get => permanentOnly ?? Mode == BodyPartCheckMode.HasOldInjury;
            set => permanentOnly = value;
        }
        public bool RequireAllParts { get; set; }
        public int MinCount { get; set; } = 1;
        public int MaxCount { get; set; } = int.MaxValue;
        public float MinHealthPercentage { get; set; }
        public float MaxHealthPercentage { get; set; } = 1f;
        public bool IncludeChildParts { get; set; }
        public bool IncludeImplants { get; set; }
        public bool NaturalOnly { get; set; }
        public bool FreshOnly { get; set; }
        public bool CountDistinctParts { get; set; }
        public bool CountMissingRootsOnly { get; set; } = true;

        public override string CheckerId => def?.defName ?? ("PawnBodyPart_" + Mode);
        // 无独立 Def 的默认实例只供按需查询，避免每日为全殖民地执行所有模式。
        public override CheckFrequency Frequency => def?.frequency ?? CheckFrequency.EventDriven;
        private HashSet<BodyPartDef> targets;
        private HashSet<ThingDef> items;
        private HashSet<HediffDef> types;
        private bool? prepared;

        private static HashSet<T> Resolve<T>(T single, List<string> names) where T : Def
        {
            if (single != null) return [single];
            if (names == null) return null;
            if (names.Count == 0) throw new FormatException(typeof(T).Name);
            HashSet<T> result = [];
            foreach (var name in names)
            {
                if (string.IsNullOrWhiteSpace(name)) throw new FormatException(typeof(T).Name);
                result.Add(DefDatabase<T>.GetNamedSilentFail(name.Trim())
                    ?? throw new FormatException($"{typeof(T).Name}: {name}"));
            }
            return result;
        }

        internal bool Prepare()
        {
            if (prepared.HasValue) return prepared.Value;
            prepared = false;
            try
            {
                targets = Resolve(TargetBodyPartDef, TargetBodyPartDefNames);
                items = Resolve(ProstheticDef, ProstheticDefNames);
                types = Resolve(TargetHediffType, TargetHediffTypeDefNames);
                if (!Enum.IsDefined(Mode) || MinCount < 0 || MaxCount < MinCount ||
                    !float.IsFinite(MinInjurySeverity) || !float.IsFinite(MaxInjurySeverity) ||
                    MinInjurySeverity < 0 || MaxInjurySeverity < MinInjurySeverity ||
                    !(MinHealthPercentage >= 0 && MaxHealthPercentage <= 1 && MinHealthPercentage <= MaxHealthPercentage) ||
                    (Mode == BodyPartCheckMode.HasSpecificHediffType && types == null) ||
                    (PermanentOnly && FreshOnly) ||
                    (Mode == BodyPartCheckMode.HasProsthetic && NaturalOnly) ||
                    (items != null && Mode != BodyPartCheckMode.HasProsthetic))
                    throw new FormatException("模式、筛选条件或数值范围无效");
                prepared = true;
                return true;
            }
            catch (FormatException ex)
            {
                PawnBodyPartCheckerFactory.Warn(CheckerId, ex.Message);
                return false;
            }
        }

        [ThreadStatic] private static HashSet<BodyPartRecord> freeParts;

        // 标准旧伤档位只改变数量阈值。无部位的永久伤计入伤口数，但不计入部位数。
        private bool CheckOldInjuries(ConditionCheckContext context, HediffSet set)
        {
            int tick = GenTicks.TicksGame;
            var list = set.hediffs;
            if (context.OldInjuries is not { } stats || stats.Tick != tick || stats.Length != list.Count)
            {
                var parts = freeParts ?? new HashSet<BodyPartRecord>();
                freeParts = null;
                try
                {
                    int injuries = 0;
                    foreach (var h in list)
                    {
                        if (h is not Hediff_Injury || !MatchesHediff(h)) continue;
                        injuries++;
                        if (h.Part != null) parts.Add(h.Part);
                    }
                    stats = (tick, list.Count, injuries, parts.Count);
                    context.OldInjuries = stats;
                }
                finally
                {
                    parts.Clear();
                    freeParts = parts;
                }
            }
            int count = CountDistinctParts ? stats.Parts : stats.Injuries;
            return count >= MinCount && count <= MaxCount;
        }

        protected override bool DoCheck(ConditionCheckContext context)
        {
            var pawn = context.Pawn;
            var set = pawn?.health?.hediffSet;
            if (set == null || pawn.RaceProps?.body == null || !Prepare()) return false;
            if (Mode == BodyPartCheckMode.HasOldInjury && PermanentOnly && !FreshOnly && !NaturalOnly &&
                targets == null && types == null && MinInjurySeverity == 0 && MaxInjurySeverity == float.MaxValue)
                return CheckOldInjuries(context, set);
            var matched = RequireAllParts && targets != null ? freeMatched ?? [] : null;
            if (matched != null) freeMatched = null;
            var seen = CountDistinctParts && Mode is not (BodyPartCheckMode.MissingBodyPart
                or BodyPartCheckMode.BodyPartPresent or BodyPartCheckMode.NaturalBodyPart
                or BodyPartCheckMode.BodyPartHealthy or BodyPartCheckMode.BodyPartHealthPercentage)
                ? freeParts ?? [] : null;
            if (seen != null) freeParts = null;
            try
            {
                return CountMatches(pawn, set, matched, seen);
            }
            finally
            {
                if (matched != null)
                {
                    matched.Clear();
                    freeMatched = matched;
                }
                if (seen != null)
                {
                    seen.Clear();
                    freeParts = seen;
                }
            }
        }

        [ThreadStatic] private static HashSet<BodyPartDef> freeMatched;

        private bool CountMatches(Pawn pawn, HediffSet set, HashSet<BodyPartDef> matched, HashSet<BodyPartRecord> seen)
        {
            int count = 0;
            bool wholeBodyHealthy = Mode == BodyPartCheckMode.BodyPartHealthy && targets == null;
            bool canStopAtMinimum = MaxCount == int.MaxValue && matched == null && !wholeBodyHealthy;
            if (canStopAtMinimum && MinCount == 0) return true;
            bool structural = Mode is BodyPartCheckMode.MissingBodyPart or BodyPartCheckMode.BodyPartPresent
                or BodyPartCheckMode.NaturalBodyPart or BodyPartCheckMode.BodyPartHealthy
                or BodyPartCheckMode.BodyPartHealthPercentage;
            if (structural)
            {
                foreach (var part in pawn.RaceProps.body.AllParts)
                {
                    if (!Selected(part)) continue;
                    bool hit = MatchesStructure(pawn, set, part);
                    // 未指定部位时，健康检查要求全身无缺失、无伤口。
                    if (!hit && wholeBodyHealthy && MinCount > 0) return false;
                    if (!hit) continue;
                    Mark(part, matched);
                    if (++count > MaxCount) return false;
                    if (canStopAtMinimum && count >= MinCount) return true;
                }
            }
            else
            {
                foreach (var h in set.hediffs)
                {
                    if (!Selected(h.Part) || (types != null && !types.Contains(h.def))) continue;
                    if (NaturalOnly && (h.Part == null || set.PartOrAnyAncestorHasDirectlyAddedParts(h.Part)
                        || Missing(set, h.Part))) continue;
                    if (!MatchesHediff(h)) continue;
                    if (seen != null && (h.Part == null || !seen.Add(h.Part))) continue;
                    Mark(h.Part, matched);
                    if (++count > MaxCount) return false;
                    if (canStopAtMinimum && count >= MinCount) return true;
                }
            }
            return count >= MinCount && (matched == null || matched.Count == targets.Count);
        }

        private bool Selected(BodyPartRecord part)
        {
            if (targets == null) return true;
            for (var p = part; p != null; p = IncludeChildParts ? p.parent : null)
                if (targets.Contains(p.def)) return true;
            return false;
        }

        private void Mark(BodyPartRecord part, HashSet<BodyPartDef> matched)
        {
            if (matched == null) return;
            for (var p = part; p != null; p = IncludeChildParts ? p.parent : null)
                if (targets.Contains(p.def)) matched.Add(p.def);
        }

        private static bool Missing(HediffSet set, BodyPartRecord part)
        {
            for (var p = part; p != null; p = p.parent)
                if (set.PartIsMissing(p)) return true;
            return false;
        }

        private bool MatchesStructure(Pawn pawn, HediffSet set, BodyPartRecord part)
        {
            // 替代部件覆盖的下级 MissingPart 不构成新的残疾。
            var effective = part;
            bool artificial = false;
            for (var p = part; p != null; p = p.parent)
            {
                if (!set.HasDirectlyAddedPartFor(p)) continue;
                effective = p;
                artificial = true;
            }
            if (artificial && (NaturalOnly || Mode == BodyPartCheckMode.NaturalBodyPart)) return false;
            bool missing = Missing(set, effective);
            if (Mode == BodyPartCheckMode.MissingBodyPart)
            {
                if (!missing || artificial) return false;
                if (CountMissingRootsOnly)
                    for (var p = part.parent; p != null; p = p.parent)
                        if (Selected(p) && Missing(set, p)) return false;
                return true;
            }
            if (missing) return false;
            if (Mode == BodyPartCheckMode.BodyPartHealthy)
            {
                foreach (var h in set.hediffs)
                    if (h is Hediff_Injury && h.Part == effective && h.Severity > 0) return false;
            }
            if (Mode == BodyPartCheckMode.BodyPartHealthPercentage)
            {
                float max = effective.def.GetMaxHealth(pawn);
                if (max <= 0) return false;
                float ratio = set.GetPartHealth(effective) / max;
                return ratio >= MinHealthPercentage && ratio <= MaxHealthPercentage;
            }
            return true;
        }

        private bool MatchesHediff(Hediff h)
        {
            if (Mode == BodyPartCheckMode.HasProsthetic)
                return (h is Hediff_AddedPart || (IncludeImplants && h is Hediff_Implant))
                    && (items == null || items.Contains(h.def.spawnThingOnRemoved));
            if (h.Severity < MinInjurySeverity || h.Severity > MaxInjurySeverity) return false;
            if (Mode is BodyPartCheckMode.BodyPartInjured or BodyPartCheckMode.HasOldInjury)
            {
                if (h is not Hediff_Injury injury || injury.Severity <= 0) return false;
                if (FreshOnly) return !injury.IsPermanent();
                return !PermanentOnly || injury.IsPermanent();
            }
            return true;
        }
    }
}
