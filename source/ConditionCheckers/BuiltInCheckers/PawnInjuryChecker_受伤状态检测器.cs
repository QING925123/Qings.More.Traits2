using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn受伤状态检测器
    /// 检测Pawn是否有伤口、流血等受伤状态
    /// 学习自Geneva Checklist的思路
    /// </summary>
    public class PawnInjuryChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 受伤检测模式
        /// </summary>
        public InjuryCheckMode CheckMode { get; set; } = InjuryCheckMode.AnyInjury;

        /// <summary>
        /// 最小受伤数量（默认1）
        /// </summary>
        public int MinInjuryCount { get; set; } = 1;

        /// <summary>
        /// 是否检测已击倒但仍受伤的角色（学习自Geneva Checklist）
        /// </summary>
        public bool CheckDownedAndInjured { get; set; } = false;

        public override string CheckerId => "PawnInjury_" + CheckMode.ToString();

        public override string Label => $"受伤检测: {CheckMode}";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.health?.hediffSet == null)
                return false;

            if (CheckDownedAndInjured)
            {
                // 检测是否击倒且受伤
                if (!context.Pawn.Downed)
                    return false;

                return HasAnyInjury(context);
            }

            switch (CheckMode)
            {
                case InjuryCheckMode.AnyInjury:
                    return HasAnyInjury(context);

                case InjuryCheckMode.Bleeding:
                    return HasBleeding(context);

                case InjuryCheckMode.MissingBodyPart:
                    return HasMissingBodyPart(context);

                case InjuryCheckMode.PermanentInjury:
                    return HasPermanentInjury(context);

                default:
                    return false;
            }
        }

        /// <summary>
        /// 检查是否有任何受伤
        /// </summary>
        private bool HasAnyInjury(ConditionCheckContext context)
        {
            List<string> injuries = [];

            foreach (Hediff hediff in context.Pawn.health.hediffSet.hediffs)
            {
                if (hediff == null || hediff.def == null)
                    continue;

                if (IsInjuryType(hediff))
                {
                    injuries.Add(hediff.def.label);
                }
            }

            if (injuries.Count >= MinInjuryCount)
            {
                context.ResultDetail = $"受伤: {string.Join(", ", injuries.Take(3))} (共{injuries.Count}处)";
                return true;
            }

            return false;
        }

        /// <summary>
        /// 检查是否有流血
        /// </summary>
        private bool HasBleeding(ConditionCheckContext context)
        {
            foreach (Hediff hediff in context.Pawn.health.hediffSet.hediffs)
            {
                if (hediff == null)
                    continue;

                if (hediff.Bleeding)
                {
                    context.ResultDetail = $"流血中: {hediff.def?.label ?? "未知"}";
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 检查是否有身体部位缺失
        /// </summary>
        private bool HasMissingBodyPart(ConditionCheckContext context)
        {
            List<string> missingParts = [];

            // 检查是否有身体部位缺失
            foreach (Hediff_MissingPart missingPart in context.Pawn.health.hediffSet.GetMissingPartsCommonAncestors())
            {
                if (missingPart?.Part?.def != null)
                {
                    missingParts.Add(missingPart.Part.def.label);
                }
            }

            if (missingParts.Count >= MinInjuryCount)
            {
                context.ResultDetail = $"缺失身体部位: {string.Join(", ", missingParts.Take(3))} (共{missingParts.Count}处)";
                return true;
            }

            return false;
        }

        /// <summary>
        /// 检查是否有永久伤
        /// </summary>
        private bool HasPermanentInjury(ConditionCheckContext context)
        {
            List<string> permanentInjuries = [];

            foreach (Hediff hediff in context.Pawn.health.hediffSet.hediffs)
            {
                if (hediff == null || hediff.def == null)
                    continue;

                if (hediff.def.isBad && hediff.def.defName.Contains("Permanent"))
                {
                    permanentInjuries.Add(hediff.def.label);
                }
                else if (hediff is Hediff_Injury injury && injury.def.isBad)
                {
                    permanentInjuries.Add(hediff.def.label);
                }
            }

            if (permanentInjuries.Count >= MinInjuryCount)
            {
                context.ResultDetail = $"永久伤: {string.Join(", ", permanentInjuries.Take(3))} (共{permanentInjuries.Count}处)";
                return true;
            }

            return false;
        }

        /// <summary>
        /// 判断是否为受伤类型的Hediff
        /// </summary>
        private bool IsInjuryType(Hediff hediff)
        {
            if (hediff.def == null)
                return false;

            // 检查是否为坏的Hediff
            if (!hediff.def.isBad)
                return false;

            // 检查是否为伤害相关
            if (hediff.def.hediffClass == typeof(Hediff_Injury) ||
                hediff.def.hediffClass == typeof(Hediff_MissingPart))
                return true;

            // 检查是否为伤口相关
            if (hediff.def.defName.Contains("Injury") ||
                hediff.def.defName.Contains("Wound") ||
                hediff.def.defName.Contains("Cut") ||
                hediff.def.defName.Contains("Bruise"))
                return true;

            return false;
        }
    }

    /// <summary>
    /// 受伤检测模式
    /// </summary>
    public enum InjuryCheckMode
    {
        /// <summary>
        /// 任何受伤
        /// </summary>
        AnyInjury,

        /// <summary>
        /// 流血
        /// </summary>
        Bleeding,

        /// <summary>
        /// 身体部位缺失
        /// </summary>
        MissingBodyPart,

        /// <summary>
        /// 永久伤
        /// </summary>
        PermanentInjury
    }
}
