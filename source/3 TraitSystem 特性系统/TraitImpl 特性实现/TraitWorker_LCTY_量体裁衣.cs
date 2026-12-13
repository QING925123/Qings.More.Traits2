using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性：量体裁衣 —— 持有者可以穿戴任何种族的服装。
    ///
    /// 本 Worker 只负责「失去特性」这一半：
    /// 原版不会在特性消失后重新校验身上已穿的服装，
    /// 所以必须主动把已经不合法的那几件脱掉，否则会出现
    /// 「特性没了却还穿着异族衣服」的漏洞。
    ///
    /// 判定直接复用 <c>ApparelProperties.PawnCanWear</c>：
    /// 此刻特性已从 TraitSet 移除（OnRemoveTrait 由 RemoveTrait 的 Postfix 分发），
    /// 该判定天然按「无特性」计算，不会与本模组的补丁互相抵消。
    /// </summary>
    internal class TraitWorker_LCTY : TraitWorkerBase
    {
        public override void OnRemoveTrait(Pawn pawn, Trait trait)
        {
            if (pawn?.apparel == null)
                return;

            List<Apparel> worn = pawn.apparel.WornApparel;
            if (worn == null || worn.Count == 0)
                return;

            // 先收集再脱：WornApparel 是 Tracker 内部列表，遍历中改动会导致索引错位
            List<Apparel> toDrop = null;
            for (int i = 0; i < worn.Count; i++)
            {
                Apparel ap = worn[i];
                if (ap?.def?.apparel == null)
                    continue;

                if (ap.def.apparel.PawnCanWear(pawn, ignoreGender: false))
                    continue;

                toDrop ??= new List<Apparel>();
                toDrop.Add(ap);
            }

            if (toDrop == null)
                return;

            for (int i = 0; i < toDrop.Count; i++)
                pawn.apparel.TryDrop(toDrop[i], out _);
        }
    }
}
