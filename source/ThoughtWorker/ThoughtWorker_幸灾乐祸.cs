using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 幸灾乐祸心情工作器
    /// 根据殖民地中正在精神崩溃的小人数量触发分阶段心情效果：
    /// - 0人崩溃: -10 心情（索然无味）
    /// - 1人崩溃: +10 心情（暗自发笑）
    /// - 2人崩溃: +20 心情（幸灾乐祸）
    /// - 3人崩溃: +30 心情（心花怒放）
    /// - 4人崩溃: +40 心情（狂欢盛宴）
    /// - 5人及以上崩溃: +50 心情（人间天堂）
    ///
    /// 性能注意：只在玩家派系的小人上生效，敌对/野生等不计算
    /// </summary>
    public class ThoughtWorker_FollowingOtherMisfortune : ThoughtWorker
    {
        /// <summary>
        /// 检测当前状态，返回对应阶段的心情效果
        /// 阶段索引 = 殖民地崩溃人数（0~5，5封顶）
        /// </summary>
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 防御性空值检查
            if (p?.needs?.mood == null)
                return ThoughtState.Inactive;

            // 性能过滤：只对玩家派系生效，敌对方不浪费计算
            if (p.Faction != Faction.OfPlayer)
                return ThoughtState.Inactive;

            // 必须有幸灾乐祸特性
            if (p.story?.traits == null || !QING_TraitCache.HasTrait(p, "QING_XZLH"))
                return ThoughtState.Inactive;

            // 统计殖民地中正在精神崩溃的人数
            int count = CountMentalBreakPawns(p);

            // 返回对应阶段（0~5）
            return ThoughtState.ActiveAtStage(count);
        }

        /// <summary>
        /// 统计指定小人殖民地/远征队中正在精神崩溃的其他小人数量
        /// 不统计自身，上限5人
        /// </summary>
        /// <param name="self">要查询的小人</param>
        /// <returns>崩溃人数（0~5）</returns>
        private static int CountMentalBreakPawns(Pawn self)
        {
            int count = 0;

            // 地图场景：扫描地图上的自由殖民者
            if (self.Map != null)
            {
                List<Pawn> colonists = self.Map.mapPawns.FreeColonists;
                for (int i = 0; i < colonists.Count; i++)
                {
                    Pawn pawn = colonists[i];
                    if (pawn != self && pawn.InMentalState)
                    {
                        count++;
                        if (count >= 5) return 5;
                    }
                }
            }
            // 远征队场景：扫描商队成员
            else if (self.IsCaravanMember())
            {
                Caravan caravan = self.GetCaravan();
                if (caravan != null)
                {
                    List<Pawn> pawns = caravan.PawnsListForReading;
                    for (int i = 0; i < pawns.Count; i++)
                    {
                        Pawn pawn = pawns[i];
                        if (pawn.IsFreeColonist && pawn != self && pawn.InMentalState)
                        {
                            count++;
                            if (count >= 5) return 5;
                        }
                    }
                }
            }

            return count;
        }
    }
}
