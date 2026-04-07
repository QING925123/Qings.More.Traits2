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

            // 计算殖民地中所有拥有群体意识特性的殖民者（包括自己）
            int totalCount = p.Map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer)
                .Count(pawn =>
                    pawn.IsColonist &&
                    !pawn.Dead &&
                    QING_TraitCache.HasTrait(pawn, "QING_QTYS"));

            // 计算其他拥有该特性的殖民者数量（排除自己）
            int otherCount = p.Map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer)
                .Count(pawn =>
                    pawn != p &&
                    pawn.IsColonist &&
                    !pawn.Dead &&
                    QING_TraitCache.HasTrait(pawn, "QING_QTYS"));

            // 计算心情等级（需要至少2个特性拥有者才开始计算等级）
            int moodLevel = otherCount > 0 ? Mathf.Min(otherCount, 10) : 0; // 最大10级

            // 返回Active状态，并附带参数
            return totalCount > 1 ?
                ThoughtState.ActiveAtStage(Mathf.Min(moodLevel - 1, 9)) :
                ThoughtState.Inactive;
        }

        /// <summary>
        /// 获取显示在心情描述中的额外信息
        /// </summary>
        public override string PostProcessDescription(Pawn p, string description)
        {
            // 获取基础描述
            string baseDesc = base.PostProcessDescription(p, description);

            // 计算统计数据
            if (p?.Map == null || !p.IsColonist || p.story?.traits == null)
                return baseDesc;

            // 快速检查：使用缓存系统优化
            if (!QING_TraitCache.HasTraitInColony("QING_QTYS"))
                return baseDesc;

            // 检查当前Pawn是否拥有此特性
            if (!QING_TraitCache.HasTrait(p, "QING_QTYS"))
                return baseDesc;

            // 计算殖民地中所有拥有群体意识特性的殖民者数量
            int totalCount = p.Map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer)
                .Count(pawn =>
                    pawn.IsColonist &&
                    !pawn.Dead &&
                    QING_TraitCache.HasTrait(pawn, "QING_QTYS"));

            // 计算其他拥有该特性的殖民者数量（排除自己）
            int otherCount = p.Map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer)
                .Count(pawn =>
                    pawn != p &&
                    pawn.IsColonist &&
                    !pawn.Dead &&
                    QING_TraitCache.HasTrait(pawn, "QING_QTYS"));

            // 计算心情等级（2个特性拥有者=1级，3个=2级，以此类推）
            int moodLevel = otherCount > 0 ? Mathf.Min(otherCount, 10) : 0;

            // 添加统计数据到描述
            string statsText = "\n\n" + "QING.GroupConsciousness.Stats".Translate(totalCount, moodLevel);


            return baseDesc + statsText;
        }
    }
}
