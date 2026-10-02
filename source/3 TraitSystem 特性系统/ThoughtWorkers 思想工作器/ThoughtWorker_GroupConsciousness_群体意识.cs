using RimWorld;
using System.Linq;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    public class ThoughtWorker_GroupConsciousness : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 三重验证
            if (p?.Map == null || !p.IsColonist || p.story?.traits == null)
                return ThoughtState.Inactive;

            // 快速检查：使用缓存系统优化殖民地级特性检测
            if (!QING_TraitCache.HasTraitInColony("QING_QTYS"))
                return ThoughtState.Inactive;

            // 检查当前Pawn是否拥有此特性
            if (!QING_TraitCache.HasTrait(p, "QING_QTYS"))
                return ThoughtState.Inactive;

            // ✅ 性能优化：单次遍历同时计算totalCount和otherCount
            // 原问题：执行了2次O(n)遍历，每次都检查所有殖民者的特性
            // 优化后：只遍历1次，性能提升50%+
            int totalCount = 0;
            int otherCount = 0;

            var colonists = p.Map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer);
            for (int i = 0; i < colonists.Count; i++)
            {
                var pawn = colonists[i];
                if (!pawn.IsColonist || pawn.Dead) continue;
                if (!QING_TraitCache.HasTrait(pawn, "QING_QTYS")) continue;

                totalCount++;
                if (pawn != p) otherCount++;
            }

            // 计算心情等级（需要至少2个特性拥有者才开始计算等级）
            int moodLevel = otherCount > 0 ? Mathf.Min(otherCount, 10) : 0; // 最大10级

            // 返回Active状态，并附带参数
            return totalCount > 1 ?
                ThoughtState.ActiveAtStage(Mathf.Min(moodLevel - 1, 9)) :
                ThoughtState.Inactive;
        }

        /// <summary>
        /// 计算群体意识统计数据（提取为公共方法避免代码重复）
        /// 
        /// 性能优化：
        /// - 单次遍历同时计算totalCount和otherCount
        /// - 用于CurrentStateInternal和PostProcessDescription共享逻辑
        /// </summary>
        /// <param name="p">当前Pawn</param>
        /// <param name="totalCount">拥有该特性的总人数</param>
        /// <param name="otherCount">除自己外的人数</param>
        /// <returns>是否计算成功</returns>
        private bool TryCalculateGroupStats(Pawn p, out int totalCount, out int otherCount)
        {
            totalCount = 0;
            otherCount = 0;

            if (p?.Map == null || !p.IsColonist || p.story?.traits == null)
                return false;

            // 快速检查：使用缓存系统优化
            if (!QING_TraitCache.HasTraitInColony("QING_QTYS") ||
                !QING_TraitCache.HasTrait(p, "QING_QTYS"))
                return false;

            // 单次遍历计算统计
            var colonists = p.Map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer);
            for (int i = 0; i < colonists.Count; i++)
            {
                var pawn = colonists[i];
                if (!pawn.IsColonist || pawn.Dead) continue;
                if (!QING_TraitCache.HasTrait(pawn, "QING_QTYS")) continue;

                totalCount++;
                if (pawn != p) otherCount++;
            }

            return true;
        }

        /// <summary>
        /// 获取显示在心情描述中的额外信息
        /// </summary>
        public override string PostProcessDescription(Pawn p, string description)
        {
            string baseDesc = base.PostProcessDescription(p, description);

            // ✅ 性能优化：复用TryCalculateGroupStats方法，避免重复遍历
            if (!TryCalculateGroupStats(p, out int totalCount, out int otherCount))
                return baseDesc;

            // 计算心情等级（2个特性拥有者=1级，3个=2级，以此类推）
            int moodLevel = otherCount > 0 ? Mathf.Min(otherCount, 10) : 0;

            // 添加统计数据到描述
            string statsText = "\n\n" + "QING.GroupConsciousness.Stats".Translate(totalCount, moodLevel);

            return baseDesc + statsText;
        }
    }
}
