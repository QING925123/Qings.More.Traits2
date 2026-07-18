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
        /// 要施加的Hediff的defName
        /// 可以是自定义的Hediff（如QING_AcidErosion）或原版Hediff（如Burn、ToxicBuildup）
        /// </summary>
        public string hediffDefName;

        /// <summary>
        /// 施加概率（0-1）
        /// 1.0 = 100%概率，0.5 = 50%概率，0.1 = 10%概率
        /// </summary>
        public float chance = 1.0f;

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
    }

    /// <summary>
    /// 文化过滤器模式枚举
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
}
