using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 「特性组合」心情判定 worker（AND 语义）
    ///
    /// ============================================================
    /// 解决的问题
    /// ============================================================
    /// RimWorld 的 &lt;requiredTraits&gt; 是 OR —— 命中任意一个就放行
    /// （`ThoughtUtility.CanGetThought` 里的 for 循环 break）。
    /// 「既是建筑师又是厨师」「既嗜杀又是屠夫」这类**叠加身份**的叙事，
    /// 纯 XML 写不出来，只能自建 worker。
    ///
    /// 判定来源：ThoughtExtension_CombinedTraits.allOf（全部满足才触发）。
    ///
    /// ============================================================
    /// 性能
    /// ============================================================
    /// Thought_Situational 每 150 ticks 重算一次（原版 ThoughtHandler 的节流频率），
    /// 每次判定只做 N 次「列表引用比较」——QING_TraitCache.HasTrait 最终落到
    /// 原版 pawn.story.traits.HasTrait(TraitDef)，角色只有几个特性时开销极低。
    /// 本类不遍历地图、不分配内存，可以放心用。
    /// </summary>
    public class ThoughtWorker_CombinedTraits : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p?.story?.traits == null)
                return ThoughtState.Inactive;

            ThoughtExtension_CombinedTraits ext = def.GetModExtension<ThoughtExtension_CombinedTraits>();
            if (ext == null || ext.allOf.NullOrEmpty())
                return ThoughtState.Inactive;

            // 全部命中才算 true（AND）
            bool allMatched = true;
            for (int i = 0; i < ext.allOf.Count; i++)
            {
                TraitDef trait = ext.allOf[i];
                if (trait == null || string.IsNullOrEmpty(trait.defName))
                {
                    // 配置里出现无法解析的 defName 时，整条判定按「不满足」处理，
                    // 避免半残配置误触发；具体错误由 ConfigErrors 在加载期报出
                    allMatched = false;
                    break;
                }

                if (!QING_TraitCache.HasTrait(p, trait.defName))
                {
                    allMatched = false;
                    break;
                }
            }

            if (ext.invert)
                allMatched = !allMatched;

            return allMatched ? ThoughtState.ActiveAtStage(0) : ThoughtState.Inactive;
        }
    }
}
