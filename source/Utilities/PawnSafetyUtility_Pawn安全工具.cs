using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// Pawn 安全访问工具类
    /// 提供统一的防御性编程接口，避免 health/hediffSet/capacities 链式调用导致的 NullReferenceException
    /// 
    /// 设计原则：
    /// 1. 所有方法都接受可能为 null 的 Pawn 参数
    /// 2. 返回安全的默认值（null/empty/false）而非抛异常
    /// 3. 使用扩展方法保持调用简洁性
    /// 
    /// 参考来源：Wolfein Race GFI Expand 模组的防御性编程模式
    /// </summary>
    public static class PawnSafetyUtility
    {
        #region HediffSet 安全访问

        /// <summary>
        /// 安全获取 Pawn 的 hediff 列表
        /// 如果 Pawn/Health/HediffSet 任一为 null，返回空列表
        /// </summary>
        public static IReadOnlyList<Hediff> SafeGetHediffs(this Pawn pawn)
        {
            return pawn?.health?.hediffSet?.hediffs ?? [];
        }

        /// <summary>
        /// 安全检查 Pawn 是否拥有指定类型的 hediff
        /// </summary>
        public static bool SafeHasHediff(this Pawn pawn, HediffDef def)
        {
            if (pawn?.health?.hediffSet == null || def == null) return false;
            return pawn.health.hediffSet.HasHediff(def);
        }

        /// <summary>
        /// 安全获取 Pawn 的第一个指定类型 hediff
        /// 未找到返回 null
        /// </summary>
        public static Hediff SafeGetFirstHediffOfDef(this Pawn pawn, HediffDef def)
        {
            if (pawn?.health?.hediffSet == null || def == null) return null;
            return pawn.health.hediffSet.GetFirstHediffOfDef(def);
        }

        /// <summary>
        /// 安全获取 Pawn 未缺失的身体部位列表
        /// </summary>
        public static IReadOnlyList<BodyPartRecord> SafeGetNotMissingParts(
            this Pawn pawn,
            BodyPartHeight height = BodyPartHeight.Undefined,
            BodyPartDepth depth = BodyPartDepth.Undefined,
            BodyPartTagDef tag = null,
            BodyPartRecord part = null)
        {
            if (pawn?.health?.hediffSet == null) return [];
            return [.. pawn.health.hediffSet.GetNotMissingParts(height, depth, tag, part)];
        }

        /// <summary>
        /// 安全获取 Pawn 的大脑部位
        /// </summary>
        public static BodyPartRecord SafeGetBrain(this Pawn pawn)
        {
            return pawn?.health?.hediffSet?.GetBrain();
        }

        /// <summary>
        /// 安全获取指定身体部位的健康值
        /// 部位不存在时返回 -1（表示无效）
        /// </summary>
        public static float SafeGetPartHealth(this Pawn pawn, BodyPartRecord part)
        {
            if (pawn?.health?.hediffSet == null || part == null) return -1f;
            return pawn.health.hediffSet.GetPartHealth(part);
        }

        #endregion

        #region Capacities 安全访问

        /// <summary>
        /// 安全检查 Pawn 是否具备指定能力
        /// 当 Pawn/Health/Capacities 任一为 null 时返回 false
        /// </summary>
        public static bool IsCapableOf(this Pawn pawn, PawnCapacityDef capacity)
        {
            if (pawn?.health?.capacities == null || capacity == null) return false;
            return pawn.health.capacities.CapableOf(capacity);
        }

        #endregion
    }
}
