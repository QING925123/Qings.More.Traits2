using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 通用特性攻击效果配置类
    /// 用于配置特性在攻击时对目标施加的Hediff效果
    /// 继承自DefModExtension以便在TraitDef中使用modExtensions
    /// </summary>
    public class CompProperties_TraitAttackEffect : DefModExtension
    {
        /// <summary>
        /// 要施加的Hediff效果配置列表
        /// 可以配置多个效果，每个都会独立计算概率
        /// </summary>
        public List<HediffEffectConfig> hediffEffects = [];
    }

    /// <summary>
    /// Hediff效果配置
    /// 定义单个Hediff效果的施加规则
    /// </summary>
    public class HediffEffectConfig
    {
        /// <summary>
        /// 效果类型
        /// HediffEffect = 施加Hediff（默认，兼容旧配置）
        /// DropEquipment = 打落敌人武器
        /// </summary>
        public TraitAttackEffectType effectType = TraitAttackEffectType.HediffEffect;

        /// <summary>
        /// 要施加的Hediff的defName
        /// 可以是自定义的Hediff（如QING_AcidErosion）或原版Hediff（如Burn、ToxicBuildup）
        /// 仅 effectType == HediffEffect 时有效
        /// </summary>
        public string hediffDefName;

        /// <summary>
        /// 施加概率（0-1）
        /// 1.0 = 100%概率，0.5 = 50%概率，0.1 = 10%概率
        /// </summary>
        public float chance = 1.0f;

        // 同一特性同一次命中内，同名组共享概率抽样。留空按配置位置独立判定。
        public string chanceGroup;

        /// <summary>
        /// 初始严重程度
        /// 如果为0或负数，则使用HediffDef的默认初始严重程度
        /// </summary>
        public float initialSeverity = 0f;

        /// <summary>
        /// 是否仅近战攻击生效
        /// 如果为true，则只有近战攻击才会触发此效果
        /// </summary>
        public bool meleeOnly = false;

        /// <summary>
        /// 是否仅远程攻击生效
        /// 如果为true，则只有远程攻击才会触发此效果
        /// </summary>
        public bool rangedOnly = false;

        /// <summary>
        /// 是否仅对敌人生效
        /// 如果为true，则只有对敌对目标的攻击才会触发此效果
        /// </summary>
        public bool enemiesOnly = false;

        /// <summary>
        /// 目标种族限制
        /// 如果设置了，则只有对指定种族的目标才会触发此效果
        /// 留空则不限制种族
        /// </summary>
        public List<string> targetRaceDefs;

        /// <summary>
        /// 目标体型限制
        /// 如果设置了，则只有对指定体型的目标才会触发此效果
        /// null = 不限制，否则只对匹配的体型生效
        /// </summary>
        public float? targetBodySize;

        /// <summary>
        /// 是否忽略已存在的Hediff
        /// 如果为true，则当目标已有此Hediff时不会再次施加
        /// 如果为false，则可以叠加多个相同Hediff
        /// </summary>
        public bool ignoreExisting = false;

        /// <summary>
        /// 冷却时间（tick）
        /// 0 = 无冷却
        /// 60 = 1秒
        /// 600 = 10秒
        /// 3600 = 1分钟
        /// </summary>
        public int cooldownTicks = 0;

        /// <summary>
        /// 是否随机添加到身体部位
        /// 如果为true，则随机选择一个身体部位添加Hediff
        /// 如果为false，则添加到全身（默认行为）
        /// </summary>
        public bool randomBodyPart = false;

        /// <summary>
        /// 是否检查目标免疫
        /// 如果为true，则会检查目标是否对该Hediff免疫（基因、药物、仿生器官等）
        /// 如果为false，则无视免疫直接施加
        /// 对于疾病类Hediff（瘟疫、疟疾等），建议设为true
        /// </summary>
        public bool checkImmunity = false;

        /// <summary>
        /// 是否跳过机械体
        /// 如果为true，则不会对机械体施加此效果
        /// 对于生物疾病，建议设为true
        /// </summary>
        public bool skipMechanoid = false;

        /// <summary>
        /// 是否为疾病类型
        /// 如果为true，会自动检查：
        /// 1. 机械体免疫
        /// 2. 基因免疫（如PerfectImmunity）
        /// 3. 药物免疫（如Penoxycyline）
        /// 4. 仿生器官免疫
        /// 5. 种族免疫（isImmuneToInfections）
        /// </summary>
        public bool isDisease = false;

        // ========== 文化过滤器 ==========

        /// <summary>
        /// 文化过滤器模式
        /// 控制是否根据目标的文化(Ideo)来决定是否施加效果
        /// None = 不检查（默认，兼容旧配置）
        /// Different = 仅对文化不同的目标施加效果（攻击异教徒）
        /// Same = 仅对文化相同的目标施加效果（攻击同信仰者）
        ///
        /// 注意：此过滤器会自然排除非人类、无文化的目标（如动物、野人等）
        /// </summary>
        public IdeoFilterMode ideoFilter = IdeoFilterMode.None;

        // ========== 命中计数器阈值触发 ==========

        /// <summary>
        /// 命中次数阈值
        /// 0 = 每次命中都触发（旧行为）
        /// N > 0 = 累计命中 N 次后触发一次效果，然后重置计数器
        /// 计数器按 (攻击者, 目标, hediffDefName) 三元组独立跟踪
        /// </summary>
        public int hitCountThreshold = 0;

        /// <summary>
        /// 达到阈值时对目标造成的直接伤害量
        /// 0 = 不造成额外伤害
        /// 配合 hitCountThreshold 使用，用于实现"雷霆积累→落雷"类效果
        /// </summary>
        public float triggerDamage = 0f;

        /// <summary>
        /// 达到阈值时的伤害类型defName
        /// 例如：Blunt（钝击）、Bomb（爆炸）、Burn（灼烧）、Stun（眩晕）
        /// 默认使用爆炸伤害，适合模拟落雷
        /// </summary>
        public string triggerDamageDef = "Bomb";

        /// <summary>
        /// 达到阈值时的爆炸/AoE半径
        /// 0 = 仅对目标单体生效
        /// > 0 = 对范围内所有单位造成伤害
        /// </summary>
        public float triggerExplosionRadius = 0f;

        /// <summary>
        /// 达到阈值时发送的消息翻译key（可选）
        /// 可用占位符：{PAWN}=攻击者, {TARGET}=目标, {COUNT}=累计次数
        /// </summary>
        public string triggerMessageKey;

        /// <summary>
        /// 触发后是否重置计数器
        /// true（默认）= 重置并继续累计（循环触发）
        /// false = 触发后计满不再累计（一次性）
        /// </summary>
        public bool resetHitCounter = true;

        // ========== 阈值触发视觉特效 ==========

        /// <summary>
        /// 阈值触发时的视觉特效FleckDef名称
        /// 在目标位置生成一个静态Fleck特效
        /// 常用值：ExplosionFlash（闪光）、ExplosionBlast（爆炸云）、AirPuff（气浪）
        /// 默认 ExplosionFlash 适合模拟落雷闪光
        /// 设为空字符串则不生成静态特效
        /// </summary>
        public string triggerFleckDef = "ExplosionFlash";

        /// <summary>
        /// 静态Fleck的缩放大小
        /// 默认8f，越大特效范围越广
        /// </summary>
        public float triggerFleckScale = 8f;

        /// <summary>
        /// 是否在触发时撒出火花（MicroSparks）
        /// true = 产生细小火花四溅效果，适合闪电/爆炸
        /// false = 不产生火花
        /// </summary>
        public bool triggerSparks = true;

        /// <summary>
        /// 是否在触发时产生烟雾（Smoke）
        /// true = 产生烟雾效果，适合爆炸/火焰
        /// false = 不产生烟雾
        /// </summary>
        public bool triggerSmoke = false;

        /// <summary>
        /// 是否触发一次真正的"从天而降"的闪电（带光束+闪光+音效）
        /// true = 在目标位置生成一道落雷（使用原版 WeatherEvent_LightningStrike）
        /// false = 不生成落雷
        /// 建议与 Bomb 伤害类型配合使用，视觉效果最佳
        /// </summary>
        public bool triggerLightningStrike = false;

        // ========== 吸血效果配置 ==========

        /// <summary>
        /// 吸血计算模式
        /// 仅 effectType == LifeSteal 时有效
        /// DamagePercent = 按造成伤害百分比
        /// FlatAmount = 固定量回复
        /// Mixed = 混合模式（基础量 + 伤害百分比）
        /// </summary>
        public LifeStealMode lifeStealMode = LifeStealMode.DamagePercent;

        /// <summary>
        /// 吸血伤害百分比（0-1）
        /// 仅 effectType == LifeSteal 且模式为 DamagePercent 或 Mixed 时有效
        /// 0.15 = 造成伤害的 15% 转化为治疗
        /// </summary>
        public float lifeStealDamagePercent = 0.15f;

        /// <summary>
        /// 固定吸血量
        /// 仅 effectType == LifeSteal 且模式为 FlatAmount 或 Mixed 时有效
        /// 每次攻击固定回复的生命值
        /// </summary>
        public float lifeStealFlatAmount = 0f;

        /// <summary>
        /// 单次吸血上限
        /// 0 = 无上限
        /// > 0 = 每次攻击最多回复的生命值
        /// </summary>
        public float lifeStealMaxPerHit = 0f;

        /// <summary>
        /// 血原质恢复百分比
        /// 数值含义：吸血量 × 该百分比 = 恢复的血原质 UI 点数
        /// 0 = 不通过百分比方式恢复血原质
        /// 例：伤害 20，percent = 0.3 → 恢复 20 × 0.3 = 6 点血原质（UI显示）
        /// 仅对拥有 Hemogenic 基因的血族生效，需要 Biotech DLC
        /// 可与 lifeStealHemogenFlatAmount 叠加
        /// </summary>
        public float lifeStealHemogenPercent = 0f;

        /// <summary>
        /// 固定血原质回复量（UI 显示点数）
        /// 0 = 不通过固定量方式恢复血原质
        /// > 0 = 每次成功吸血固定回复该数值的血原质（UI显示点数）
        /// 例：1 = 每次攻击恢复 UI 显示的 1 点血原质
        /// 仅对拥有 Hemogenic 基因的血族生效，需要 Biotech DLC
        /// 可与 lifeStealHemogenPercent 叠加
        /// </summary>
        public float lifeStealHemogenFlatAmount = 0f;

        /// <summary>
        /// 是否仅血族（有 Hemogenic 基因）才能吸血
        /// true = 非血族角色即使有该特性也不会触发吸血
        /// false = 所有角色都可以吸血（默认）
        /// </summary>
        public bool lifeStealRequireHemogenic = false;

        // ========== 击退效果配置 ==========

        /// <summary>
        /// 击退距离（格数）
        /// 仅 effectType == Knockback 时有效
        /// 默认 1 格
        /// </summary>
        public int knockbackDistance = 1;

        /// <summary>
        /// 击退附加眩晕时间（tick）
        /// 仅 effectType == Knockback 时有效
        /// 0 = 不附加眩晕
        /// 60 = 1秒
        /// 默认 60 tick（1秒）
        /// </summary>
        public int knockbackStunTicks = 60;

        /// <summary>
        /// 是否必须击退到远离攻击者的方向
        /// 仅 effectType == Knockback 时有效
        /// true = 只能向远离攻击者的方向击退（更真实）
        /// false = 周围任意方向随机击退
        /// 默认 true
        /// </summary>
        public bool knockbackAwayFromAttacker = true;

        /// <summary>
        /// 击退时是否显示气浪特效
        /// 仅 effectType == Knockback 时有效
        /// </summary>
        public bool knockbackShowFleck = true;

        // ========== 点火效果配置 ==========

        /// <summary>
        /// 火焰大小
        /// 仅 effectType == IgniteFire 时有效
        /// 参考实用特性模组"炎噬"的 FlameFireSize = 0.6
        /// 数值越大火焰越旺，伤害和蔓延速度越快
        /// </summary>
        public float fireSize = 0.6f;
    }

    /// <summary>
    /// 用于控制攻击效果是否基于文化差异来过滤目标
    /// </summary>
    public enum IdeoFilterMode
    {
        /// <summary>不检查文化（默认）</summary>
        None,
        /// <summary>仅对文化不同的目标生效</summary>
        Different,
        /// <summary>仅对文化相同的目标生效</summary>
        Same
    }

    /// <summary>
    /// 特性攻击效果类型枚举
    /// 用于控制 HediffEffectConfig 中每种配置的具体行为
    /// </summary>
    public enum TraitAttackEffectType
    {
        /// <summary>施加Hediff效果（默认，兼容旧配置）</summary>
        HediffEffect,

        /// <summary>打落敌人主武器</summary>
        DropEquipment,

        /// <summary>随机打落敌人武器或一件护甲（跳过绑定装备）</summary>
        DropRandomEquipment,

        /// <summary>吸血：造成伤害后回复自身生命值</summary>
        LifeSteal,

        /// <summary>击退：将目标推开一定距离并附加眩晕</summary>
        Knockback,

        /// <summary>点火：让目标着火（原版 Fire 附着物机制，参考实用特性模组"炎噬"）</summary>
        IgniteFire,
    }

    /// <summary>
    /// 吸血计算模式
    /// </summary>
    public enum LifeStealMode
    {
        /// <summary>按造成伤害百分比吸血</summary>
        DamagePercent,

        /// <summary>固定量回复</summary>
        FlatAmount,

        /// <summary>混合模式：基础量 + 伤害百分比</summary>
        Mixed,
    }
}
