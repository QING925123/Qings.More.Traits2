using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace QING_Traits
{
    /// <summary>
    /// 自定义落雷天气事件 —— 原版 <see cref="WeatherEvent_LightningStrike"/> 的「可配置版」。
    ///
    /// 为什么继承 WeatherEvent_LightningFlash 而不是直接 new 原版 WeatherEvent_LightningStrike：
    /// 1. 原版的 strikeLoc / boltMesh 都是 private，子类拿不到落点、也无法让父类画雷柱；
    /// 2. 原版 FireEvent 固定只做「1.9 格火焰爆炸」，没有自定义伤害、没有可配置半径、没有施法者归属；
    /// 3. 继承 WeatherEvent_LightningFlash 可以白拿整套「天空闪光 + 环境光衰减 + 阴影偏移」，
    ///    这些是原版天气事件系统在 1.7 的 Vulkan 栈上唯一可靠的「全局光照」表现手段（见 AGENTS.md §2.5 ④）。
    ///
    /// 于是我们只接管两件事：
    /// - FireEvent：落雷瞬间的音效、爆炸、粒子、自定义伤害；
    /// - WeatherEventDraw：提交落点与分叉雷柱，绘制器不可用时回退到原版雷柱。
    ///
    /// 性能前提：本类实例只活在天气事件的短生命周期里（duration = 15~60 tick，由父类随机），
    /// 事件过期后由 WeatherManager 自动回收，不进入任何静态容器，因此不存在泄漏。
    /// </summary>
    [StaticConstructorOnStartup]
    public class WeatherEvent_QING_BoltStrike : WeatherEvent_LightningFlash
    {
        /// <summary>落点。传 IntVec3.Invalid 时会在 FireEvent 里随机挑一个露天可站立格（与原版一致）。</summary>
        public IntVec3 strikeCell = IntVec3.Invalid;

        /// <summary>本事件的雷柱 Mesh。每次 FireEvent 重新从原版池里取，避免连续落雷复用同一根导致叠影。</summary>
        private Mesh boltMesh;
        private int strikeTick;
        private bool submitted;

        /// <summary>
        /// 雷柱材质。与原版 WeatherEvent_LightningStrike 同源（Weather/LightningBolt），
        /// 这样在 1.7 的 Vulkan 渲染栈里不需要任何自定义 Shader 就能正常发光。
        /// </summary>
        private static readonly Material BoltMaterial = MatLoader.LoadMat("Weather/LightningBolt");

        // ==================== 可配置参数（由调用方 new 出来之后直接赋值） ====================

        /// <summary>落雷伴生的火焰爆炸半径（格）。原版写死 1.9f，这里保留同值作为默认。</summary>
        public float explosionRadius = 1.9f;

        /// <summary>额外的自定义伤害类型。null = 只做原版的火焰爆炸，不追加伤害。</summary>
        public DamageDef damageDef;

        /// <summary>额外伤害量（每命中一个 Pawn 结算一次）。&lt;= 0 = 不追加伤害。</summary>
        public float damageAmount = 0f;

        /// <summary>额外伤害的护甲穿透。</summary>
        public float armorPenetration = 1f;

        /// <summary>额外伤害的作用半径（格）。0 = 只打落点那一格上的 Pawn。</summary>
        public float damageRadius = 0f;

        /// <summary>伤害归属者（用于击杀归属、心情、敌对判定）。可以为 null。</summary>
        public Thing instigator;

        /// <summary>是否跳过对 instigator 本人的伤害（落雷多半是自己召唤的，默认不劈自己）。</summary>
        public bool spareInstigator = true;

        #region 构造

        public WeatherEvent_QING_BoltStrike(Map map)
            : base(map)
        {
        }

        public WeatherEvent_QING_BoltStrike(Map map, IntVec3 forcedStrikeCell)
            : base(map)
        {
            strikeCell = forcedStrikeCell;
        }

        #endregion

        #region 落雷瞬间

        /// <summary>
        /// 落雷瞬间：先远景雷声，再落点兜底、取雷柱、爆炸 + 伤害 + 粒子，最后近景雷声。
        /// 顺序照抄原版，保证听感与原版雷击完全一致。
        /// </summary>
        public override void FireEvent()
        {
            // 1. 远景雷声：让玩家在看见雷柱之前先听到雷在远处滚过来（原版同款）
            SoundDefOf.Thunder_OffMap.PlayOneShotOnCamera(map);

            // 2. 落点兜底：调用方给了无效格，就随机挑一个「可站立且头顶露天」的格子
            if (!strikeCell.IsValid)
            {
                strikeCell = CellFinderLoose.RandomCellWith(
                    (IntVec3 sq) => sq.Standable(map) && !map.roofGrid.Roofed(sq), map);
            }

            // 兜底之后仍然无效（极端情况：整张图没有露天格），直接放弃，不刷日志
            if (!strikeCell.IsValid || !strikeCell.InBounds(map))
            {
                return;
            }

            // 3. 取一根雷柱 mesh（原版池化，最多缓存 20 根后循环复用）
            boltMesh = LightningBoltMeshPool.RandomBoltMesh;
            strikeTick = Find.TickManager.TicksGame;
            submitted = false;

            // 4. 雾下的格子不产生爆炸与粒子（原版行为：看不到的地方不演特效）
            if (!strikeCell.Fogged(map))
            {
                // 4.1 原版同款火焰爆炸：负责视觉冲击 + 点燃 + 那一下「轰」
                GenExplosion.DoExplosion(strikeCell, map, explosionRadius, DamageDefOf.Flame, null);

                // 4.2 追加的自定义伤害（可关闭）
                ApplyCustomDamage();

                // 4.3 原版同款粒子：烟雾 / 微型火花 / 闪电辉光，各 4 次
                Vector3 loc = strikeCell.ToVector3Shifted();
                int bursts = QingAbilityFxAPI.Active("QING_Ability_LightningStrike") ? 4 : 0;
                for (int i = 0; i < bursts; i++)
                {
                    FleckMaker.ThrowSmoke(loc, map, 1.5f);
                    FleckMaker.ThrowMicroSparks(loc, map);
                    FleckMaker.ThrowLightningGlow(loc, map, 1.5f);
                }
            }

            // 5. 落点处的近景雷声（与远景雷声区分，负责「炸在耳边」的那一层）
            SoundDefOf.Thunder_OnMap.PlayOneShot(SoundInfo.InMap(new TargetInfo(strikeCell, map)));
        }

        /// <summary>
        /// 把自定义伤害结算到落点（或落点半径内）的所有 Pawn 身上。
        /// 直接逐个 Pawn 施加 DamageInfo，而不是再开一次 GenExplosion —— 因为调用方通常已经指定了
        /// 精确的伤害类型与数值，走爆炸会引入二次衰减、误伤墙体、触发额外爆炸链，副作用不可控。
        /// </summary>
        private void ApplyCustomDamage()
        {
            if (damageDef == null || damageAmount <= 0f)
            {
                return;
            }

            // 半径为 0：只打落点那一格
            if (damageRadius <= 0f)
            {
                DamagePawnsInCell(strikeCell);
                return;
            }

            // 有半径：扫描圆形范围内的每一格
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(strikeCell, damageRadius, true))
            {
                if (!cell.InBounds(map))
                {
                    continue;
                }
                DamagePawnsInCell(cell);
            }
        }

        /// <summary>对单格上的所有 Pawn 施加一次伤害。GetThingList 返回的是地图内部列表，不产生 GC 分配。</summary>
        private void DamagePawnsInCell(IntVec3 cell)
        {
            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                if (!(things[i] is Pawn pawn) || pawn.Dead || pawn.Destroyed)
                {
                    continue;
                }

                // 不劈自己：instigator 通常就是召唤落雷的施法者
                if (spareInstigator && instigator != null && pawn == instigator)
                {
                    continue;
                }

                pawn.TakeDamage(new DamageInfo(
                    damageDef,
                    damageAmount,
                    armorPenetration: armorPenetration,
                    angle: -1f,
                    instigator: instigator));
            }
        }

        #endregion

        #region 雷柱绘制

        /// <summary>
        /// 绘制雷柱。亮度由父类的 LightningBrightness 驱动（前 3 tick 淡入，之后随 duration 淡出），
        /// 所以这里不需要自己算任何时间曲线。
        /// </summary>
        public override void WeatherEventDraw()
        {
            if (boltMesh == null || !QingAbilityFxAPI.Active("QING_Ability_LightningStrike"))
            {
                return;
            }

            // 保留原绘制入口：重置包跳过 WeatherEventDraw 时不会登记第二道雷。
            // 每个天气事件只提交一次，年龄以真实落雷时刻为准，切图不会补播旧雷。
            if (submitted || strikeCell.Fogged(map)) return;
            if (Find.CurrentMap == map)
            {
                var visuals = map.GetComponent<TraitDraftVisualDrawer>()?.EnsureAbilityEffects();
                if (visuals?.QueueStrike(strikeCell, strikeTick, explosionRadius) == true)
                {
                    submitted = true;
                    return;
                }
            }

            Graphics.DrawMesh(
                boltMesh,
                strikeCell.ToVector3ShiftedWithAltitude(AltitudeLayer.Weather),
                Quaternion.identity,
                FadedMaterialPool.FadedVersionOf(BoltMaterial, LightningBrightness),
                0);
        }

        #endregion
    }
}
