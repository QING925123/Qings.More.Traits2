using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.Utilities
{
    /// <summary>
    /// 关系工具类 - 提供角色关系检测的辅助方法
    /// 用于支持小心眼类特性的前任关系心情系统
    /// </summary>
    internal static class RelationHelper
    {
        /// <summary>
        /// 检测角色是否有前任伴侣
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <returns>是否有前任伴侣</returns>
        public static bool HasExPartner(Pawn pawn)
        {
            if (pawn?.relations == null) return false;

            return LovePartnerRelationUtility.HasAnyExLovePartnerOfTheOppositeGender(pawn) ||
                   LovePartnerRelationUtility.HasAnyExLovePartnerOfTheSameGender(pawn);
        }

        /// <summary>
        /// 检测角色是否有现任伴侣
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <returns>是否有现任伴侣</returns>
        public static bool HasCurrentPartner(Pawn pawn)
        {
            if (pawn?.relations == null) return false;

            return LovePartnerRelationUtility.HasAnyLovePartner(pawn, true);
        }

        /// <summary>
        /// 获取角色的前任伴侣
        /// 优先返回前任配偶，其次返回前任恋人
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <returns>前任伴侣Pawn，如果没有则返回null</returns>
        public static Pawn GetExPartner(Pawn pawn)
        {
            if (pawn?.relations == null) return null;

            // 优先检查前任配偶
            Pawn exSpouse = pawn.relations.GetFirstDirectRelationPawn(PawnRelationDefOf.ExSpouse, null);
            if (exSpouse != null) return exSpouse;

            // 其次检查前任恋人
            Pawn exLover = pawn.relations.GetFirstDirectRelationPawn(PawnRelationDefOf.ExLover, null);
            return exLover;
        }

        /// <summary>
        /// 检测前任伴侣是否有新伴侣
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <returns>前任是否有新伴侣</returns>
        public static bool ExPartnerHasNewLover(Pawn pawn)
        {
            if (pawn?.relations == null) return false;

            // 如果自己有伴侣，不触发此效果
            if (HasCurrentPartner(pawn)) return false;

            // 如果没有前任，不触发此效果
            if (!HasExPartner(pawn)) return false;

            // 获取前任
            Pawn exPartner = GetExPartner(pawn);
            if (exPartner == null) return false;

            // 检测前任是否有新伴侣
            return LovePartnerRelationUtility.HasAnyLovePartner(exPartner, true);
        }

        /// <summary>
        /// 检测自己有新伴侣而前任单身
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <returns>自己有新伴侣且前任单身</returns>
        public static bool SelfHasNewLoverButExSingle(Pawn pawn)
        {
            if (pawn?.relations == null) return false;

            // 如果自己没有伴侣，不触发此效果
            if (!HasCurrentPartner(pawn)) return false;

            // 如果没有前任，不触发此效果
            if (!HasExPartner(pawn)) return false;

            // 获取前任
            Pawn exPartner = GetExPartner(pawn);
            if (exPartner == null) return false;

            // 检测前任是否单身
            return !LovePartnerRelationUtility.HasAnyLovePartner(exPartner, true);
        }

        /// <summary>
        /// 获取角色的所有前任伴侣列表
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <returns>前任伴侣列表</returns>
        public static List<Pawn> GetAllExPartners(Pawn pawn)
        {
            var result = new List<Pawn>();
            if (pawn?.relations == null) return result;

            // 获取所有前任配偶
            var exSpouses = pawn.relations.DirectRelations
                .Where(r => r.def == PawnRelationDefOf.ExSpouse)
                .Select(r => r.otherPawn)
                .Where(p => p != null);

            // 获取所有前任恋人
            var exLovers = pawn.relations.DirectRelations
                .Where(r => r.def == PawnRelationDefOf.ExLover)
                .Select(r => r.otherPawn)
                .Where(p => p != null);

            result.AddRange(exSpouses);
            result.AddRange(exLovers);

            return result;
        }

        /// <summary>
        /// 检测两个角色是否是前任关系
        /// </summary>
        /// <param name="pawn1">角色1</param>
        /// <param name="pawn2">角色2</param>
        /// <returns>是否是前任关系</returns>
        public static bool AreExPartners(Pawn pawn1, Pawn pawn2)
        {
            if (pawn1?.relations == null || pawn2?.relations == null) return false;

            return pawn1.relations.DirectRelationExists(PawnRelationDefOf.ExSpouse, pawn2) ||
                   pawn1.relations.DirectRelationExists(PawnRelationDefOf.ExLover, pawn2);
        }

        /// <summary>
        /// 获取关系的持续时间（Tick数）
        /// </summary>
        /// <param name="pawn">角色</param>
        /// <param name="other">另一个角色</param>
        /// <param name="relationDef">关系定义</param>
        /// <returns>持续时间（Tick），如果没有关系则返回0</returns>
        public static int GetRelationDuration(Pawn pawn, Pawn other, PawnRelationDef relationDef)
        {
            if (pawn?.relations == null || other == null) return 0;

            var relation = pawn.relations.DirectRelations
                .FirstOrDefault(r => r.def == relationDef && r.otherPawn == other);

            if (relation == null) return 0;

            // 使用关系开始时间计算持续时间
            int startTick = relation.startTicks;
            int currentTick = GenTicks.TicksGame;

            return currentTick - startTick;
        }
    }
}
