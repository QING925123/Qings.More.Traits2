using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 年龄曲线工具 —— 把「生物年龄」换算成跨种族可比的 0~1 生命进度。
    /// <para>
    /// 为什么需要它：不同 mod 的种族寿命差好几个数量级（原版人类 80 岁，
    /// Monolyn Race 的 lifeExpectancy 直接写 10000），直接用「年龄 ÷ lifeExpectancy」
    /// 会让长寿命种族永远停在 0 附近，任何「越老越强」的判定都会静默失效。
    /// </para>
    /// <para>
    /// 本工具的自适应逻辑（与原版 1.7 行为对齐，实测依据见 AGENTS.md §7）：
    /// 1. 种族自带 ageGenerationCurve 时，曲线最右端 x 就是该种族实际活到多少岁的官方口径
    ///    （PawnGenerator.GenerateRandomAge 走 Rand.ByCurve 时 x 直接当绝对年龄用，不乘寿命）；
    /// 2. 老式 mod 的曲线是「寿命比例」（末点 1.0），此时最大 x 极小，退回 x × lifeExpectancy；
    /// 3. 机械体与 AgeInjuryUtility 一致，按 2500 处理（它们没有成长史，一般也不该参与分档）。
    /// </para>
    /// </summary>
    internal static class QING_AgeCurveUtility
    {
        /// <summary>拿不到任何种族数据时的兜底寿命，按原版人类算</summary>
        private const float FallbackLifeSpan = 80f;

        /// <summary>原版 AgeInjuryUtility.GenerateRandomOldAgeInjuries 对机械体硬编码的寿命口径</summary>
        private const float MechanoidLifeSpan = 2500f;

        /// <summary>曲线末点 x 小于该值时，认为它是「寿命比例」而不是「绝对年龄」</summary>
        private const float AbsoluteAgeThreshold = 5f;

        /// <summary>
        /// 取该种族的「有效寿命」——即年龄谱系实际覆盖到的最大岁数。
        /// </summary>
        /// <param name="race">种族属性，null 时返回人类兜底值</param>
        public static float EffectiveLifeSpan(RaceProperties race)
        {
            if (race == null)
            {
                return FallbackLifeSpan;
            }

            SimpleCurve curve = race.ageGenerationCurve;
            if (curve != null && curve.PointsCount >= 2)
            {
                float maxX = curve[curve.PointsCount - 1].x;

                // 绝对年龄风格：曲线末端就是寿终年龄（Monolyn Race = 100、人类无曲线不走这里）
                if (maxX >= AbsoluteAgeThreshold)
                {
                    return maxX;
                }

                // 比例风格：曲线末点 0~1，乘寿命还原
                if (race.lifeExpectancy > maxX * 10f)
                {
                    return maxX * race.lifeExpectancy;
                }
            }

            if (race.IsMechanoid)
            {
                return MechanoidLifeSpan;
            }

            return race.lifeExpectancy > 0f ? race.lifeExpectancy : FallbackLifeSpan;
        }

        /// <summary>
        /// 该小人的「成年年龄」。这是分档的锚点，比寿命重要：
        /// 寿命只决定老年病何时出现，成年年龄才决定「什么时候算长成了」。
        /// </summary>
        /// <param name="pawn">目标小人，null 时返回 16（原版人类成年年龄）</param>
        public static float AdultAge(Pawn pawn)
        {
            float adult = pawn?.ageTracker?.AdultMinAge ?? 16f;
            return adult > 0f ? adult : 16f;
        }

        /// <summary>
        /// 生命进度：0 = 刚成年，1 = 走到寿命尽头。
        /// 未成年一律返回 0（后续由 DevelopmentalStage 单独判定，不靠这个比例）。
        /// </summary>
        /// <param name="pawn">目标小人</param>
        public static float LifeProgress(Pawn pawn)
        {
            if (pawn?.ageTracker == null)
            {
                return 0f;
            }

            float adult = AdultAge(pawn);
            float span = EffectiveLifeSpan(pawn.RaceProps) - adult;

            // 寿命不比成年年龄长（或数据异常）时无法分档，按刚成年处理
            if (span <= 1f)
            {
                return 0f;
            }

            float age = pawn.ageTracker.AgeBiologicalYearsFloat;

            // 用生物年龄而非编年史：冷冻休眠、成长舱、年龄逆转都只影响生物年龄
            return Mathf.Clamp01((age - adult) / span);
        }
    }
}
