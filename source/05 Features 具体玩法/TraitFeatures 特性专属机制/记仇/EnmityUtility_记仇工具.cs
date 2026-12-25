using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 「记仇」特性的共享逻辑工具
    ///
    /// 设计核心（与主人定稿一致）：
    ///   **不新建恩怨账本**，直接复用原版 Pawn.relations.OpinionOf(other)。
    ///   原版好感本身就是一本恩怨账：被善待会涨、被加害会跌，
    ///   有上下限、有自然回归，关系面板还能直接看见。
    ///   「记仇」要做的事只有两件：
    ///     ① 把账记得更狠（社交记忆的 opinionOffset 放大）
    ///     ② 把账上的数字翻译成具体行为（打得更狠、治得更敷衍、看在眼里心里不舒服）
    ///
    /// 阈值（主人拍板）：
    ///   好感 ≤ −30 → 仇人
    ///   好感 ≥ +45 → 恩人
    ///   中间地带一律中立，不产生任何效果。
    /// </summary>
    internal static class EnmityUtility
    {
        /// <summary>「记仇」特性的 defName</summary>
        public const string TraitDefName = "QING_JC";

        /// <summary>仇人阈值：好感 ≤ 此值视为仇人</summary>
        public const int HostileThreshold = -30;

        /// <summary>恩人阈值：好感 ≥ 此值视为恩人</summary>
        public const int FriendlyThreshold = 45;

        /// <summary>正面社交记忆的放大倍率（别人对自己的好，记得比常人清楚）</summary>
        public const float PositiveMemoryFactor = 1.5f;

        /// <summary>负面社交记忆的放大倍率（仇记得比恩重）</summary>
        public const float NegativeMemoryFactor = 1.8f;

        /// <summary>对仇人的伤害倍率</summary>
        public const float EnemyDamageFactor = 1.15f;

        /// <summary>对仇人的治疗质量倍率（治得敷衍，但不至于见死不救）</summary>
        public const float EnemyTendQualityFactor = 0.7f;

        /// <summary>
        /// 是否拥有「记仇」特性
        /// 走项目统一的特性缓存，避免每次遍历 allTraits
        /// </summary>
        public static bool HasEnmityTrait(Pawn pawn)
        {
            return pawn != null && QING_TraitCache.HasTrait(pawn, TraitDefName);
        }

        /// <summary>
        /// pawn 是否把 other 视为仇人（好感 ≤ −30）
        /// </summary>
        public static bool IsEnemy(Pawn pawn, Pawn other)
        {
            if (!HasEnmityTrait(pawn))
                return false;

            if (other == null || other == pawn)
                return false;

            if (pawn.relations == null || other.Dead || other.Destroyed)
                return false;

            return pawn.relations.OpinionOf(other) <= HostileThreshold;
        }

        /// <summary>
        /// pawn 是否把 other 视为恩人（好感 ≥ +45）
        /// </summary>
        public static bool IsBenefactor(Pawn pawn, Pawn other)
        {
            if (!HasEnmityTrait(pawn))
                return false;

            if (other == null || other == pawn)
                return false;

            if (pawn.relations == null || other.Dead || other.Destroyed)
                return false;

            return pawn.relations.OpinionOf(other) >= FriendlyThreshold;
        }

        /// <summary>
        /// 在自己认识的人里找出好感最极端的那一个
        ///
        /// 用途：Trait.TipString 里显示「最恨的人 / 最感激的人」，
        /// 让玩家在悬浮特性时能直接看见这条特性的当前倾向。
        ///
        /// 性能说明：只在鼠标悬浮特性说明时调用，
        /// 遍历当前地图的类人生物（通常 &lt; 50），不做额外缓存。
        /// </summary>
        /// <param name="pawn">查询者</param>
        /// <param name="wantLowest">true 找最恨的，false 找最感激的</param>
        /// <param name="target">找到的人</param>
        /// <param name="opinion">对应的好感值</param>
        /// <returns>是否找到</returns>
        public static bool TryFindExtremeOpinion(Pawn pawn, bool wantLowest, out Pawn target, out int opinion)
        {
            target = null;
            opinion = 0;

            if (!HasEnmityTrait(pawn))
                return false;

            var map = pawn.Map;
            if (map?.mapPawns == null)
                return false;

            int best = wantLowest ? int.MaxValue : int.MinValue;

            var allPawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < allPawns.Count; i++)
            {
                Pawn other = allPawns[i];
                if (other == null || other == pawn)
                    continue;

                // 只对类人生物产生人际恩怨
                if (other.RaceProps == null || !other.RaceProps.Humanlike)
                    continue;

                if (other.Dead)
                    continue;

                int value = pawn.relations.OpinionOf(other);

                if (wantLowest)
                {
                    if (value < best)
                    {
                        best = value;
                        target = other;
                    }
                }
                else
                {
                    if (value > best)
                    {
                        best = value;
                        target = other;
                    }
                }
            }

            if (target == null)
                return false;

            opinion = best;

            // 没跨过阈值的极端值不值得显示，直接当作「没有」
            if (wantLowest && opinion > HostileThreshold)
                return false;
            if (!wantLowest && opinion < FriendlyThreshold)
                return false;

            return true;
        }
    }
}
