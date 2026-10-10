using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn受伤状态检测器
    /// 检测Pawn是否有伤口、流血等物理受伤状态
    /// 学习自Geneva Checklist的思路
    /// 
    /// ✅ 优化说明：
    /// 原实现使用 isBad + defName字符串匹配，范围不准确且脆弱
    /// 现改用明确的类型判断：
    /// - 物理伤害：Hediff_Injury（割伤、擦伤、骨折等）
    /// - 缺肢：Hediff_MissingPart
    /// - 永久伤：使用 Hediff_Injury.isPermanent 属性判断
    /// 与 RimWorld 原版的受伤概念保持一致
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

            return CheckMode switch
            {
                InjuryCheckMode.AnyInjury => HasAnyInjury(context),
                InjuryCheckMode.Bleeding => HasBleeding(context),
                InjuryCheckMode.MissingBodyPart => HasMissingBodyPart(context),
                InjuryCheckMode.PermanentInjury => HasPermanentInjury(context),
                _ => false,
            };
        }

        /// <summary>
        /// 检查是否有任何物理受伤
        /// 包括：物理伤害(Hediff_Injury) + 缺肢(Hediff_MissingPart)
        /// </summary>
        private bool HasAnyInjury(ConditionCheckContext context)
        {
            // 原先是 List<string> injuries，但其内容从未被读取（只用到 .Count），
            // 其中的中文描述（如「缺失」前缀）属于死数据；改为纯计数，顺带免去每 Tick 的列表分配
            int injuryCount = 0;

            foreach (Hediff hediff in context.Pawn.health.hediffSet.hediffs)
            {
                if (hediff == null || hediff.def == null)
                    continue;

                if (IsPhysicalInjury(hediff))
                {
                    injuryCount++;
                }
            }

            // 加上缺肢
            foreach (Hediff_MissingPart missingPart in context.Pawn.health.hediffSet.GetMissingPartsCommonAncestors())
            {
                if (missingPart?.Part?.def != null)
                {
                    injuryCount++;
                }
            }

            if (injuryCount >= MinInjuryCount)
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// 检查是否有流血
        /// </summary>
        private bool HasBleeding(ConditionCheckContext context)
        {
            // 使用原版缓存属性，性能更好
            if (context.Pawn.health.hediffSet.BleedRateTotal > 0f)
            {
                return true;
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
                return true;
            }

            return false;
        }

        /// <summary>
        /// 检查是否有永久伤
        /// 使用 Hediff_Injury.isPermanent 属性判断，而不是脆弱的 defName 字符串匹配
        /// </summary>
        private bool HasPermanentInjury(ConditionCheckContext context)
        {
            List<string> permanentInjuries = [];

            foreach (Hediff hediff in context.Pawn.health.hediffSet.hediffs)
            {
                if (hediff == null || hediff.def == null)
                    continue;

                // 只检查物理伤害类型的永久伤
                if (hediff is Hediff_Injury injury && injury.IsPermanent())
                {
                    permanentInjuries.Add(hediff.def.label);
                }
            }

            if (permanentInjuries.Count >= MinInjuryCount)
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// 判断是否为物理受伤类型的Hediff
        /// 只算物理伤害(Hediff_Injury)，不算疾病、毒素、成瘾等
        /// </summary>
        private bool IsPhysicalInjury(Hediff hediff)
        {
            if (hediff.def == null)
                return false;

            // 只算物理伤害类型
            // 注意：Hediff_MissingPart 通过 GetMissingPartsCommonAncestors 单独处理
            if (hediff is Hediff_Injury)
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
        /// 任何物理受伤（伤害+缺肢）
        /// </summary>
        AnyInjury,

        /// <summary>
        /// 流血中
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
