using RimWorld;
using Verse;
using System.Collections.Generic;
using System.Linq;

namespace QING_Traits
{
    // 独狼特性的情境心情逻辑（强化版）
    public class ThoughtWorker_LoneWolf : ThoughtWorker
    {
        private const float IsolationRadius = 15f; // 15格检测半径

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 1. 检查特性（使用缓存系统优化）
            if (!QING_TraitCache.HasTrait(p, "QING_DL"))
                return ThoughtState.Inactive;

            // 2. 检查是否独处
            if (p.Map == null) return ThoughtState.Inactive;

            // ✅ 性能优化：消除临时List分配
            // 原问题：.Where().ToList()会创建一个临时的List<Pawn>对象，然后只检查Count
            // 优化后：使用手动循环计数或Any()，避免内存分配和GC压力
            // 预期效果：每次调用减少1次堆内存分配

            var colonists = p.Map.mapPawns.FreeColonistsSpawned;
            bool isAlone = true;  // 假设独处，直到找到反例

            for (int i = 0; i < colonists.Count; i++)
            {
                var col = colonists[i];
                if (col != p && col.Position.DistanceTo(p.Position) <= IsolationRadius)
                {
                    isAlone = false;
                    break;  // 找到一个就足够了，提前退出
                }
            }

            return ThoughtState.ActiveAtStage(isAlone ? 0 : 1);
        }
    }
}
