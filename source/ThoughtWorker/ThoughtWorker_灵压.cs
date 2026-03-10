using RimWorld;
using Verse;
using System.Linq;

namespace QING_Traits
{
    public class ThoughtWorker_Reiatsu : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 基础检查：确保pawn有效且有心情系统
            if (!p.Spawned || p.Dead || p.needs?.mood == null)
                return ThoughtState.Inactive;

            // 只获取当前地图的pawn，不再包含世界pawn
            if (p.MapHeld == null)
                return ThoughtState.Inactive;

            var mapPawns = p.MapHeld.mapPawns.AllPawnsSpawned;

            int enemyReiatsuCount = 0;
            int allyReiatsuCount = 0;

            foreach (Pawn other in mapPawns)
            {
                if (other == p || other.Dead || !other.RaceProps.Humanlike)
                    continue;

                bool hasReiatsu = other.story?.traits?.HasTrait(TraitDef.Named("QING_LY")) == true;
                if (!hasReiatsu) continue;

                if (other.HostileTo(p))
                    enemyReiatsuCount++;
                else if (p.HostileTo(other))
                    allyReiatsuCount++;
            }

            // 限制最大叠加层数
            enemyReiatsuCount = System.Math.Min(enemyReiatsuCount, 3);
            allyReiatsuCount = System.Math.Min(allyReiatsuCount, 3);

            // 取最大值确定最终效果阶段
            int finalStage = System.Math.Max(enemyReiatsuCount, allyReiatsuCount) - 1;
            return finalStage >= 0 ?
                ThoughtState.ActiveAtStage(finalStage) :
                ThoughtState.Inactive;
        }
    }
}
