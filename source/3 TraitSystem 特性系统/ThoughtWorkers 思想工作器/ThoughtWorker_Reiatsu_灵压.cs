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

            int enemyReiatsuCount = 0;
            int allyReiatsuCount = 0;

            // ✅ 性能优化1：使用缓存系统替代反射调用
            // 原问题：每次都调用TraitDef.Named()进行字典查找（反射开销）
            // 优化后：使用QING_TraitCache.HasTrait()（带缓存的特性检查）
            //
            // ⚠️ 重要：必须遍历 AllPawnsSpawned 而非仅限玩家派系
            // 因为灵压的设计意图是检测周围"所有"拥有灵压特性的单位（包括敌人）
            // 如果只检测友方，会导致敌方灵压拥有者无法触发心情效果
            var mapPawns = p.MapHeld.mapPawns.AllPawnsSpawned;

            for (int i = 0; i < mapPawns.Count; i++)
            {
                var other = mapPawns[i];

                // 跳过自己和无效目标
                if (other == p || other.Dead || !other.RaceProps.Humanlike)
                    continue;

                // 使用缓存系统进行特性检查
                bool hasReiatsu = QING_TraitCache.HasTrait(other, "QING_LY");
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
