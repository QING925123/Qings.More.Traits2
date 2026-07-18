using System;
using System.Collections.Generic;
using System.Linq;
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
    /// - 高性能：使用 GenRadial.RadialDistinctThingsAround 利用空间索引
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

        /// <summary>
        /// 执行条件检测（入口方法）
        /// 根据配置的 CheckMode 分发到具体的检测子方法
        /// </summary>
        protected override bool DoCheck(ConditionCheckContext context)
        {
            // 前置检查：必须在地图上
            if (context.Pawn?.Map == null)
                return false;

            // 获取检测范围内的候选目标
            var targets = GetNearbyTargets(context);

            // 根据检测模式分发
            return CheckMode switch
            {
                NearbyLivingThingCheckMode.HasTarget => CheckHasTarget(context, targets),
                NearbyLivingThingCheckMode.CountTargets => CheckCountTargets(context, targets),
                NearbyLivingThingCheckMode.HasTargetWithTrait => CheckHasTargetWithTrait(context, targets),
                NearbyLivingThingCheckMode.HasHostileTarget => CheckHasHostileTarget(context, targets),
                NearbyLivingThingCheckMode.HasFriendlyTarget => CheckHasFriendlyTarget(context, targets),
                NearbyLivingThingCheckMode.HasWildTarget => CheckHasWildTarget(context, targets),
                _ => false,
            };
        }

        #endregion

        #region 获取附近目标

        /// <summary>
        /// 获取检测范围内的所有符合条件的目标
        ///
        /// 性能优化说明：
        /// 使用 GenRadial.RadialDistinctThingsAround 进行空间范围查询，
        /// 该方法利用 RimWorld 内部的空间索引（ThingGrid），比手动遍历
        /// 地图上所有 Pawn 再计算距离的方式快数个数量级。
        ///
        /// useCenterAsIfTarget=true 参数让引擎优先使用中心点作为查询锚点，
        /// 进一步减少内部计算量。
        /// </summary>
        /// <param name="context">检测上下文</param>
        /// <returns>符合基础空间和类型过滤的目标枚举</returns>
        private IEnumerable<Pawn> GetNearbyTargets(ConditionCheckContext context)
        {
            Pawn source = context.Pawn;

            // 使用 GenRadial 进行高效的范围查询（利用内部空间索引）
            foreach (var thing in GenRadial.RadialDistinctThingsAround(
                source.PositionHeld,
                source.MapHeld,
                DetectionRadius,
                true))  // useCenterAsTargetIfPossible=true 提升性能
            {
                // 必须是 Pawn
                if (thing is not Pawn target)
                    continue;

                // === 类型过滤 ===
                if (!MatchesTargetKind(target))
                    continue;

                // === 基础过滤 ===

                // 排除自己
                if (ExcludeSelf && target == source)
                    continue;

                // 存活检查
                if (RequireAlive && target.Dead)
                    continue;

                // === 敌对关系过滤 ===
                if (!MatchesHostileFilter(target, source))
                    continue;

                // === 特殊过滤 ===

                // 工作过滤（仅对人类有意义）
                if (RequiredJobDef != null && target.CurJob?.def != RequiredJobDef)
                    continue;

                // 野生过滤（仅对动物有意义）
                if (RequireWild && !IsWildAnimal(target))
                    continue;

                yield return target;
            }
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
                HostileFilterMode.SameFactionOnly => !target.HostileTo(source) && target.Faction == source.Faction,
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

        #region 各模式的检测实现

        /// <summary>
        /// 检测是否有附近目标
        /// 只要找到至少1个即返回 true
        /// </summary>
        private bool CheckHasTarget(ConditionCheckContext context, IEnumerable<Pawn> targets)
        {
            // 使用 Any() 在找到第一个匹配项时立即返回，避免不必要的完整枚举
            bool found = targets.Any();

            if (found)
            {
                context.ResultDetail = "QING_NearbyLivingThing_HasTarget".Translate();
            }

            return found;
        }

        /// <summary>
        /// 检测附近目标数量是否在 [MinCount, MaxCount] 范围内
        /// </summary>
        private bool CheckCountTargets(ConditionCheckContext context, IEnumerable<Pawn> targets)
        {
            int count = targets.Count();

            // 数量下限检查
            if (count < MinCount)
                return false;

            // 数量上限检查（MaxCount <= 0 表示无上限）
            if (MaxCount > 0 && count > MaxCount)
                return false;

            // 将数量存入上下文，供后续效果器使用
            context.SetExtraData("targetCount", count);

            // 向后兼容：当仅检测机械体时，额外存储为 "mechanoidCount"
            // 确保 ThoughtWorker_QING_QX_NearMechanoids 等旧消费者无需修改即可继续工作
            if (TargetKinds == LivingThingKind.Mechanoid)
            {
                context.SetExtraData("mechanoidCount", count);
            }

            string maxStr = MaxCount > 0 ? MaxCount.ToString() : "∞";
            context.ResultDetail = "QING_NearbyLivingThing_CountTargets".Translate(count, MinCount, maxStr);

            return true;
        }

        /// <summary>
        /// 检测附近是否有携带指定特性的目标
        /// 遍历目标列表，检查每个目标的 story.traits
        /// </summary>
        private bool CheckHasTargetWithTrait(ConditionCheckContext context, IEnumerable<Pawn> targets)
        {
            // 前置检查：必须配置了特性列表
            if (RequiredTraitDefNames == null || RequiredTraitDefNames.Count == 0)
                return false;

            // 解析特性名称为 TraitDef（静默忽略无法解析的名称）
            var traitDefs = ResolveTraitDefs(RequiredTraitDefNames);
            if (traitDefs.Count == 0)
                return false;

            // 遍历目标，查找第一个带有任一指定特性的目标
            foreach (var target in targets)
            {
                // 只有拥有故事系统的 Pawn 才有特性（主要是人类）
                if (target.story?.traits == null)
                    continue;

                foreach (var traitDef in traitDefs)
                {
                    if (target.story.traits.HasTrait(traitDef))
                    {
                        context.ResultDetail = "QING_NearbyLivingThing_HasTargetWithTrait".Translate(traitDef.LabelCap);
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// 检测附近是否有敌对目标
        /// 此模式下会额外执行一次 HostileTo 检查（即使 HostileMode 不是 HostileOnly）
        /// 确保结果的准确性
        /// </summary>
        private bool CheckHasHostileTarget(ConditionCheckContext context, IEnumerable<Pawn> targets)
        {
            foreach (var target in targets)
            {
                if (target.HostileTo(context.Pawn))
                {
                    context.ResultDetail = "QING_NearbyLivingThing_HasHostileTarget".Translate(target.LabelShort);
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 检测附近是否有友方目标（同派系 + 非敌对）
        /// </summary>
        private bool CheckHasFriendlyTarget(ConditionCheckContext context, IEnumerable<Pawn> targets)
        {
            foreach (var target in targets)
            {
                if (!target.HostileTo(context.Pawn) && target.Faction == context.Pawn.Faction)
                {
                    context.ResultDetail = "QING_NearbyLivingThing_HasFriendlyTarget".Translate(target.LabelShort);
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 检测附近是否有野生动物
        /// 仅对 Animal 目标类型有实际意义
        /// 对其他目标类型始终返回 false（因为非动物不可能是"野生"的）
        /// </summary>
        private bool CheckHasWildTarget(ConditionCheckContext context, IEnumerable<Pawn> targets)
        {
            foreach (var target in targets)
            {
                if (IsWildAnimal(target))
                {
                    context.ResultDetail = "QING_NearbyLivingThing_HasWildTarget".Translate(target.LabelShort);
                    return true;
                }
            }

            return false;
        }

        #endregion

        #region 工具方法

        /// <summary>
        /// 将特性 Def 名称列表解析为 TraitDef 列表
        /// 静默忽略无法解析的名称，保证部分名称无效时不影响整体功能
        /// </summary>
        /// <param name="traitDefNames">特性 Def 名称列表</param>
        /// <returns>成功解析的 TraitDef 列表</returns>
        private static List<TraitDef> ResolveTraitDefs(List<string> traitDefNames)
        {
            var result = new List<TraitDef>(traitDefNames.Count);

            foreach (string name in traitDefNames)
            {
                TraitDef def = DefDatabase<TraitDef>.GetNamedSilentFail(name);
                if (def != null)
                    result.Add(def);
            }

            return result;
        }

        #endregion
    }
}
