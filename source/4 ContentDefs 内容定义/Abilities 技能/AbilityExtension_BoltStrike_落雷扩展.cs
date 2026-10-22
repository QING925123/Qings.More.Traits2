using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 落雷技能的「效果扩展」—— 挂在 AbilityDef 的 <c>&lt;modExtensions&gt;</c> 下即可生效，
    /// 不需要给每个技能写一个 CompAbilityEffect。
    ///
    /// 设计意图（对照 OP Traits 的直接 Cast 实现，我们多加了三层）：
    /// 1. **分帧落雷**：一次施法落 N 道雷，靠 <see cref="GameComponent_QINGBoltStrikeManager"/> 排队，
    ///    而不是在同一个 tick 里 for 循环调用 N 次 GenExplosion（那会卡帧 + 特效重叠）；
    /// 2. **参数全 XML 化**：雷数、间隔、散落半径、伤害类型/数值/半径、爆炸半径全部可在 XML 调，
    ///    因此同一个扩展能被多个 AbilityDef 复用（落雷、雷暴、雷电风暴只是参数不同）；
    /// 3. **视觉零成本**：伤害与特效都交给原版 WeatherEvent 体系（见 WeatherEvent_QING_BoltStrike），
    ///    本类只管「把参数翻译成任务」。
    ///
    /// XML 用法：
    /// <code>
    /// &lt;modExtensions&gt;
    ///   &lt;li Class="QING_Traits.QING_AbilityExtension_BoltStrike"&gt;
    ///     &lt;boltCount&gt;5&lt;/boltCount&gt;
    ///     &lt;intervalTicks&gt;14&lt;/intervalTicks&gt;
    ///     &lt;scatterRadius&gt;4.9&lt;/scatterRadius&gt;
    ///     &lt;damageDef&gt;Bomb&lt;/damageDef&gt;
    ///     &lt;damageAmount&gt;18&lt;/damageAmount&gt;
    ///   &lt;/li&gt;
    /// &lt;/modExtensions&gt;
    /// </code>
    /// </summary>
    public class QING_AbilityExtension_BoltStrike : QING_AbilityExtension
    {
        // ==================== 落雷节奏 ====================

        /// <summary>总雷数。1 = 只落一道（同步执行，不进队列）。</summary>
        public int boltCount = 1;

        /// <summary>两道雷之间的间隔 tick。10 tick ≈ 0.17 秒，观感上是「连着劈」；60 tick ≈ 1 秒是「一道道劈」。</summary>
        public int intervalTicks = 10;

        /// <summary>后续落雷相对目标点的随机散落半径（格）。0 = 全部精确砸同一点。</summary>
        public float scatterRadius = 0f;

        // ==================== 伤害参数 ====================

        /// <summary>
        /// 额外伤害的 DamageDef defName。留空 = 只做原版火焰爆炸，不追加伤害。
        /// 用 string 而不是 DamageDef 引用，是为了让本扩展在「DamageDef 尚未加载」的 patch 排序下也不会炸。
        /// </summary>
        public string damageDef = "Bomb";

        /// <summary>每道雷对命中的每个 Pawn 造成的伤害量。&lt;= 0 关闭额外伤害。</summary>
        public float damageAmount = 20f;

        /// <summary>额外伤害的护甲穿透。</summary>
        public float armorPenetration = 1f;

        /// <summary>额外伤害的作用半径（格）。0 = 只打落点那一格。</summary>
        public float damageRadius = 1.9f;

        /// <summary>原版火焰爆炸半径（格）。0 = 不产生火焰爆炸，只留雷柱与粒子。</summary>
        public float explosionRadius = 1.9f;

        public override void Apply(QING_Ability ability, LocalTargetInfo target, LocalTargetInfo dest)
        {
            Pawn caster = ability?.pawn;
            if (caster == null || caster.Dead || caster.Map == null)
            {
                return;
            }

            Map map = caster.Map;

            // 目标点兜底：目标无效或不在同地图时，落到施法者脚下（而不是静默失败）
            IntVec3 center = target.IsValid && target.Cell.InBounds(map) ? target.Cell : caster.Position;

            DamageDef resolvedDamage = ResolveDamageDef();

            BoltStrikeTask task = new BoltStrikeTask
            {
                map = map,
                center = center,
                remainingBolts = boltCount < 1 ? 1 : boltCount,
                intervalTicks = intervalTicks < 1 ? 1 : intervalTicks,
                scatterRadius = scatterRadius < 0f ? 0f : scatterRadius,
                damageDef = resolvedDamage,
                damageAmount = damageAmount,
                armorPenetration = armorPenetration,
                damageRadius = damageRadius < 0f ? 0f : damageRadius,
                explosionRadius = explosionRadius < 0f ? 0f : explosionRadius,
                instigator = caster,
            };

            // 统一交给排程器：单道雷会被同步执行，多道雷会先落一道再排队
            GameComponent_QINGBoltStrikeManager.Schedule(task);
        }

        /// <summary>
        /// 解析 DamageDef。解析不出来时降级为「不追加伤害」而不是抛异常——
        /// 少一个 mod 的 DamageDef 不该让整个技能哑掉，但要在日志里留痕方便排查。
        /// </summary>
        private DamageDef ResolveDamageDef()
        {
            if (string.IsNullOrEmpty(damageDef))
            {
                return null;
            }

            DamageDef def = DefDatabase<DamageDef>.GetNamedSilentFail(damageDef);
            if (def == null)
            {
                Log.ErrorOnce(
                    $"[QING_Traits] QING_AbilityExtension_BoltStrike 找不到 DamageDef \"{damageDef}\"，本次施法将不追加额外伤害。",
                    ("QING_BoltStrike_NoDamageDef_" + damageDef).GetHashCode());
            }
            return def;
        }
    }
}
