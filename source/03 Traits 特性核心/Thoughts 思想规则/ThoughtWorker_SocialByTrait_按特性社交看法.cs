using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 通用社交心情 worker —— 按「对方身上的特性」判定
    ///
    /// ============================================================
    /// 为什么可以一条 worker 服务 N 条 ThoughtDef
    /// ============================================================
    /// RimWorld 的 ThoughtWorker 通过 public ThoughtDef def 字段拿到「自己服务的那个 Def」，
    /// 所以同一个类可以挂在任意多条 ThoughtDef 上，只要靠 def 去读各自的配置。
    /// 我们把「看对方的哪些特性」放进 DefModExtension（ThoughtExtension_ObservedTraits），
    /// 于是 20 条社交心情共用这一个类，XML 里只改配置。
    ///
    /// ============================================================
    /// 框架已经替我们处理掉的两件事（不要重复实现）
    /// ============================================================
    /// 1. 我自己要有某特性 → &lt;requiredTraits&gt;
    ///    ThoughtWorker.CurrentSocialState() 先执行 FailState(p)，
    ///    它内部走 ThoughtUtility.CanGetThought(p, def)，requiredTraits /
    ///    requiredTraitsDegree / nullifyingTraits 都在那里判完；不满足时直接返回 Inactive，
    ///    根本不会进到本方法。所以这里不用判 pawn 自己。
    /// 2. 整体反相 → &lt;invert&gt;
    ///    PostProcessedState() 里 `if (def.invert) state = state.Active ? Inactive : ActiveAtStage(0)`，
    ///    框架统一处理。
    ///
    /// ============================================================
    /// 本类只做一件事
    /// ============================================================
    /// 判断 otherPawn 是否命中配置里的特性集合（OR 关系），可选反转（invert）。
    /// 命中 → ActiveAtStage(0)；否则 Inactive。
    ///
    /// 之所以只用第 0 档：社交看法目前每条都只需要一个数值档位。
    /// 将来若要分档（比如「有点烦 / 很烦」），可以在扩展里加一个
    /// List&lt;int&gt; stageThresholds，再按对方同类特性数量决定 ActiveAtStage(i)。
    /// </summary>
    public class ThoughtWorker_SocialByTrait : ThoughtWorker
    {
        /// <summary>
        /// 社交状态判定。
        /// pawn      = 产生看法的观察者（我）
        /// otherPawn = 被观察的对象（他）
        /// </summary>
        protected override ThoughtState CurrentSocialStateInternal(Pawn pawn, Pawn otherPawn)
        {
            // 没有对象、或对象就是自己 → 不构成社交看法
            if (otherPawn == null || otherPawn == pawn)
                return ThoughtState.Inactive;

            // 取本 Def 的配置扩展；没配就当作未启用（不报错，交给 ConfigErrors 提示）
            ThoughtExtension_ObservedTraits ext = def.GetModExtension<ThoughtExtension_ObservedTraits>();
            if (ext == null || ext.traits.NullOrEmpty())
                return ThoughtState.Inactive;

            bool matched = false;
            for (int i = 0; i < ext.traits.Count; i++)
            {
                TraitDef trait = ext.traits[i];
                if (trait == null || string.IsNullOrEmpty(trait.defName))
                    continue;

                // QING_TraitCache.HasTrait 内部已做 pawn?.story?.traits 空值保护，
                // 并且最终落到原版 pawn.story.traits.HasTrait(def)，开销极低且永远即时准确
                if (QING_TraitCache.HasTrait(otherPawn, trait.defName))
                {
                    matched = true;
                    break;
                }
            }

            // 反相：配置要求「对方没有这些特性」时才触发
            if (ext.invert)
                matched = !matched;

            return matched ? ThoughtState.ActiveAtStage(0) : ThoughtState.Inactive;
        }

        // ────────────────────────────────────────────────────────────
        // 注意：这里刻意【不】重写 PostProcessLabel / PostProcessDescription
        //
        // 反编译 Thought.Description 实测（1.7）：
        //   description = (def.Worker != null)
        //       ? def.Worker.PostProcessDescription(pawn, description)   // ← 只传 pawn！
        //       : description.Formatted(pawn.Named("PAWN"), socialThought.OtherPawn().Named("OTHERPAWN"))
        //
        // 也就是说：一旦 Def 挂了 workerClass，填占位符的责任就全落在 worker 身上，
        // 而 worker 的签名拿不到 otherPawn。父类默认实现只做
        //   description.Formatted(p.Named("PAWN"))
        // 即只认识 {PAWN}，不认识 {OTHERPAWN}。
        //
        // 因此本批 20 条社交心情的 label / description 一律：
        //   1. 只用 {PAWN}（指观察者自己），或干脆不写占位符（推荐，写成泛指描述）；
        //   2. 想点名对方 → 用 <labelSocial>，因为 Thought_SituationalSocial.LabelCapSocial
        //      确实带上了 otherPawn：
        //        CurStage.LabelSocialCap.Formatted(pawn.Named("PAWN"), otherPawn.Named("OTHERPAWN"), ...)
        //
        // 反面教材：不要在 worker 里把 otherPawn 缓存到字段再填 {0}/{1}。
        // 社交心情是「一个 pawn 对全图每个人各判一次」的，实例是共享的，
        // 缓存必然串号，而且判定与显示不同步时会出现别人名字。
        // ────────────────────────────────────────────────────────────
    }
}
