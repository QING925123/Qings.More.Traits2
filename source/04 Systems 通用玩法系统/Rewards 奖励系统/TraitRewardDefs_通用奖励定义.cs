using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using RimWorld;
using UnityEngine;

namespace QING_Traits
{
    #region ==================== 奖励类型枚举 ====================

    public enum TraitRewardType
    {
        Hediff,
        Mood,
        SpawnItem,
        Incident,
        Custom,
        DevelopmentPoints,
        SkillBoost,
        AnomalyResearch,
        PlantMatureAll,
        FactionGoodwill,
        AbilityCooldownRefresh,
        PsyfocusRestore,
        // ===== 状态类奖励 =====
        HediffRemove,        // 移除指定Hediff
        Explosion,           // 通用爆炸效果
        AbilityGive,         // 给予能力
        SoundPlay,           // 播放音效
        VisualEffect,        // 视觉效果(Effecter/Filth/Fleck)
        HediffInRadius,      // 范围内施加Hediff(带阵营筛选)
        MoodInRadius,        // 范围内施加心情(带阵营筛选)
        Heal,                // 治疗/恢复生命值
        HemogenGain,         // 获得血源质
        // ===== 特性/基因类奖励 =====
        TraitGive,           // 给予特性(Trait)
        TraitRemove,         // 移除特性(Trait)
        TraitRandom,         // 随机特性(从特性池/全库随机抽取并给予，死亡循环等场景用)
        GeneGive,            // 给予指定基因(需Biotech)
        GeneRandom,          // 随机基因(从基因池/全库随机抽取，需Biotech)
        // ===== 环境/成长类奖励 =====
        Weather,             // 切换地图天气
        WeaponUpgrade,       // 升级手中武器品质(血淬锻造)
        NextStage,           // 切换到下一阶段Hediff(工匠之路等多层计数器)
        // ===== 灵感/荣誉类奖励 =====
        Inspiration,         // 触发灵感
        Honor,               // 授予帝国荣誉(需Royalty)
        // ===== 尸体/死亡类奖励 =====
        CorpseRise,          // 尸体复苏：死亡后复活(蹒跚者/普通复活/变异体)
        Divide,              // 死亡分裂：死亡时分裂为若干角色(血肉兽或任意动物)
        TraitReplace         // 追加到末尾，保持既有奖励的枚举值
    }

    public enum TraitRewardTarget
    {
        None,
        Self,
        Organizer,
        AllParticipants,
        AllColonists,
        Slaves,
        Prisoners,
        NearbyEnemies,       // 范围内的敌人
        NearbyAllies,        // 范围内的友军
        NearbyPawns,         // 范围内所有小人
        Attacker,            // 伤害来源(攻击者) - 需调用方注入上下文
        LastAttacker         // 最近一次攻击者 - 需调用方注入上下文
    }

    public enum ItemSpawnPosition
    {
        NearOrganizer,
        NearTraitHolder,
        RandomColonyMap
    }

    /// <summary>
    /// Hediff 奖励堆叠模式（Hediff 类型用）
    /// 【旧伤害触发器迁移】Refresh/Accumulate/Reset 三态行为，兼容原版
    /// </summary>
    public enum HediffStackMode
    {
        /// <summary>刷新：如果已有该Hediff，重置严重度+重置剩余持续时间；否则新建【默认】</summary>
        Refresh,
        /// <summary>累加：如果已有该Hediff，只在严重度上叠加；否则新建</summary>
        Accumulate,
        /// <summary>重置：如果已有该Hediff，只重置剩余持续时间，不碰严重度；否则新建</summary>
        Reset
    }

    /// <summary>
    /// 武器槽位枚举（通用奖励 WeaponUpgrade 用，原 HediffCompProperties_事件计数器 中的同名枚举搬入这里）
    /// </summary>
    public enum WeaponUpgradeSlot
    {
        /// <summary>主手武器</summary>
        Primary,
        /// <summary>副手武器</summary>
        Secondary
    }

    /// <summary>
    /// 尸体复苏模式（通用奖励 CorpseRise 用）
    /// 【无 DLC 安全】Shambler / Mutant 依赖 Anomaly 的 MutantDef，
    /// 未激活时执行器会静默跳过，绝不写红字。
    /// </summary>
    public enum CorpseRiseMode
    {
        /// <summary>复苏为蹒跚者（需 Anomaly）：走原版 MutantUtility.ResurrectAsShambler，
        /// 自带 5~10 秒升起动画 + 音效 + 特效【默认】</summary>
        Shambler,
        /// <summary>普通原位复活：走原版 ResurrectionUtility.TryResurrect，不留后遗症（核心功能，任何环境可用）</summary>
        Resurrect,
        /// <summary>复活后立即整体变异为 corpseRiseMutantDefName 指定的变异体（需 Anomaly）</summary>
        Mutant
    }

    /// <summary>
    /// 尸体复苏后的阵营归属（通用奖励 CorpseRise 用）
    /// </summary>
    public enum CorpseRiseFaction
    {
        /// <summary>交给原版处理（ResurrectAsShambler 会走蹒跚者的默认阵营）【默认】</summary>
        Default,
        /// <summary>沿用死者生前阵营</summary>
        TraitHolder,
        /// <summary>归入玩家阵营</summary>
        Player,
        /// <summary>随机一个与玩家敌对的派系</summary>
        Hostile,
        /// <summary>由 corpseRiseFactionDefName 指定（填 defName 字符串）</summary>
        FactionDef
    }

    /// <summary>
    /// 死亡分裂体的阵营归属（通用奖励 Divide 用）
    /// </summary>
    public enum DivideFaction
    {
        /// <summary>与死者同阵营（原版 DeathActionWorker_Divide 的原始行为，分裂体不会立刻敌对）【默认】</summary>
        TraitHolder,
        /// <summary>实体阵营 Faction.OfEntities（血肉兽的传统归属，与所有人类派系敌对 = 不分敌我）</summary>
        Entities,
        /// <summary>归入玩家阵营</summary>
        Player,
        /// <summary>随机一个与玩家敌对的派系（如海盗），分裂体会立刻敌对</summary>
        Hostile,
        /// <summary>由 divideFactionDefName 指定（填 defName 字符串）</summary>
        FactionDef,
        /// <summary>无阵营（faction = null，等同野生生物）：分裂体不归属任何派系，也不会被打上
        /// 「某某派系的成员」标签。配合 divideAddHediffDefs + divideForceManhunter 使用，
        /// 可实现「无阵营 + 出生即狂暴」的野性分裂体。
        /// 【注意】追加在枚举末尾，保证已有 XML 的枚举值语义不变。</summary>
        None
    }

    #endregion

    #region ==================== 通用奖励配置 ====================

    public class TraitRewardConfig
    {
        public TraitRewardType rewardType;
        public TraitRewardTarget target = TraitRewardTarget.AllParticipants;

        // ===== Hediff 类型字段 =====
        public HediffDef hediffDef;
        public int hediffDuration = -1;
        public float hediffSeverity = -1f;
        /// <summary>（Hediff类型用）堆叠模式：Refresh/Accumulate/Reset，默认Refresh，兼容旧伤害触发器</summary>
        public HediffStackMode hediffStackMode = HediffStackMode.Refresh;
        /// <summary>（Hediff类型用）每点实际受伤量额外延长的持续时间（tick），默认0=关闭</summary>
        public float hediffDurationPerDamage = 0f;
        /// <summary>（Hediff类型用）用于延长持续时间的参考Hediff，默认null=关闭（伤害触发器PhaseSegregation场景用）</summary>
        public HediffDef hediffDurationBonusHediff;
        /// <summary>（Hediff类型用）参考Hediff每点严重度额外增加的tick数，默认0</summary>
        public float hediffDurationBonusPerSeverity = 0f;
        /// <summary>（Hediff类型用）目标身体部位，默认null=全身</summary>
        public BodyPartDef hediffTargetBodyPart;
        /// <summary>（Hediff类型用）是否随机身体部位，true=每个目标各自随机一个部位（优先于 hediffTargetBodyPart）。
        /// 适用于反伤类效果：尖刺不一定只扎到躯干。</summary>
        public bool hediffRandomBodyPart = false;
        /// <summary>（Hediff类型用）随机部位时是否只从外部部位选取（排除内脏/大脑等），
        /// 同时自动排除已缺失的部位 [true]</summary>
        public bool hediffRandomBodyPartOuterOnly = true;
        /// <summary>（Hediff类型用）添加前是否先移除同名Hediff（按BodyPart过滤）再新建。
        /// 【注意】默认false=走 hediffStackMode 三态复用逻辑（伤害触发器已迁移XML行为依赖此默认值，勿改）；
        /// 事件计数器原版 removeOldHediff 默认true，迁移XML时需显式设置为 true。</summary>
        public bool hediffRemoveOldHediff = false;

        public string thoughtDef;
        public float moodDurationDays = 1f;
        public float moodMultiplier = 1f;

        // ===== SpawnItem 类型字段 =====
        public ThingDef thingDef;
        public int stackCount = 1;
        public ItemSpawnPosition spawnPosition = ItemSpawnPosition.NearOrganizer;
        public float spawnRadius = 5f;
        /// <summary>（仪式系统遗留，仅对Book默认生效）默认QualityCategory.Masterwork，新代码推荐使用 spawnItemQualityOverride 显示覆盖</summary>
        public QualityCategory quality = QualityCategory.Masterwork;
        /// <summary>（SpawnItem类型用）显式覆盖物品品质，默认null=不设置</summary>
        public QualityCategory? spawnItemQualityOverride;
        /// <summary>（SpawnItem类型用）显式覆盖物品耐久度，默认null=不设置</summary>
        public int? spawnItemHitPointsOverride;

        public string customEffectId;
        public Dictionary<string, string> customParameters;

        // ===== Incident 类型字段 =====
        public string incidentDef;
        public float incidentChance = 1.0f;
        public string incidentCategory;
        /// <summary>（Incident类型用）自定义事件参数，可选；默认null=使用DefaultParmsNow(incidentCategory, map)</summary>
        public IncidentParms incidentParms;
        /// <summary>（Incident类型用）事件触发点数，-1=使用默认不覆盖；&gt;0 时覆盖parms.points</summary>
        public float incidentPoints = -1f;
        /// <summary>（Incident类型用）事件触发点数上限，-1=不限制；&gt;0 且实际点数超过该值时封顶到该值</summary>
        public float incidentPointsMax = -1f;

        public int developmentPoints = 20;

        // ===== SkillBoost 类型字段 =====
        public int skillBoostAmount = 1;
        public List<string> targetSkills;
        /// <summary>（SkillBoost类型用）true=把skillBoostAmount当作经验值调用Learn(amount,direct:true)；false=直接Level+=amount【默认false】</summary>
        public bool skillIsExperience = false;

        public float anomalyResearchAmount = 10f;
        public string knowledgeCategory = "Basic";

        public float growthAmount = 1f;
        public float radius = 0f;
        public bool centerOnSacrifice = true;

        public int factionGoodwillChange = 3;
        public bool affectAllFactions = true;
        public bool excludePermanentEnemy = true;

        // ===== HediffRemove 专用 =====
        /// <summary>要移除的HediffDef（HediffRemove类型用）</summary>
        public HediffDef hediffDefToRemove;

        // ===== Explosion 专用 =====
        /// <summary>爆炸伤害类型（Explosion类型用，默认Bomb）</summary>
        public DamageDef explosionDamageType;
        /// <summary>爆炸伤害量（Explosion类型用，默认30）</summary>
        public int explosionDamage = 30;
        /// <summary>爆炸半径（Explosion类型用，默认3格）</summary>
        public float explosionRadius = 3f;
        /// <summary>爆炸起火概率（Explosion类型用，0-1，默认0）</summary>
        public float explosionFireChance = 0f;
        /// <summary>爆炸音效（Explosion类型用，可选）</summary>
        public SoundDef explosionSoundDef;

        // ===== AbilityGive 专用 =====
        /// <summary>要给予的能力Def列表（AbilityGive类型用）</summary>
        public List<AbilityDef> abilitiesToGive;

        // ===== SoundPlay 专用 =====
        /// <summary>要播放的音效Def（SoundPlay类型用）</summary>
        public SoundDef soundDef;

        // ===== VisualEffect 专用 =====
        /// <summary>视觉效果类型：Gas/Foam/Explosion/Smoke/Custom（VisualEffect类型用）</summary>
        public string visualEffectType = "Gas";
        // Explosion、CorpseRise、Divide 成功时播放，也可独立使用 VisualEffect / Sequence。
        public string deathFx;
        /// <summary>视觉效果半径（VisualEffect类型用，默认3格）</summary>
        public float visualEffectRadius = 3f;
        /// <summary>视觉效果持续时间（秒，仅Effecter有效，VisualEffect类型用）</summary>
        public float visualEffectDuration = 5f;
        /// <summary>视觉效果强度：影响粒子/污渍数量（VisualEffect类型用）</summary>
        public float visualEffectIntensity = 1f;
        /// <summary>是否使用Filth地面污渍（VisualEffect类型用，false=用Effecter）</summary>
        public bool visualEffectUseFilth = false;
        /// <summary>自定义EffecterDef名称（VisualEffect类型为Custom时用）</summary>
        public string visualEffectEffecterDefName;
        /// <summary>自定义FilthDef名称（VisualEffect类型为Custom时用）</summary>
        public string visualEffectFilthDefName;
        /// <summary>视觉效果颜色RGBA字符串（VisualEffect类型用，如"1,0,0,0.6"）</summary>
        public string visualEffectColor = "1,1,1,1";

        // ===== HediffInRadius / MoodInRadius / NearbyXxx目标 共用 =====
        /// <summary>搜索半径格数（HediffInRadius/MoodInRadius/NearbyXxx目标用，默认5格）</summary>
        public float targetRadius = 5f;
        /// <summary>只影响敌人（范围内效果用，默认false）</summary>
        public bool affectEnemiesOnly = false;
        /// <summary>只影响友军（范围内效果用，默认false）</summary>
        public bool affectAlliesOnly = false;
        /// <summary>只影响有机生物（排除机械族，范围内效果用，默认false）</summary>
        public bool affectOrganicsOnly = false;
        /// <summary>是否包含自己（范围内效果用，默认false）</summary>
        public bool affectIncludeSelf = false;

        // ===== Heal 专用 =====
        /// <summary>治疗固定生命值（Heal类型用，与healPercentOfMax取较大者或叠加）</summary>
        public float healAmount = 0f;
        /// <summary>按最大生命百分比治疗（Heal类型用，0-1，如0.1=10%最大HP）</summary>
        public float healPercentOfMax = 0f;
        /// <summary>是否自动治疗所有伤口（Heal类型用， Tend injuries）</summary>
        public bool healTendWounds = false;

        // ===== HemogenGain 专用 =====
        /// <summary>固定血源质点数（HemogenGain类型用，UI显示点数，内部×0.01转float）</summary>
        public float hemogenAmount = 0f;
        /// <summary>按最大血源质百分比获得（HemogenGain类型用，0-1）</summary>
        public float hemogenPercentOfMax = 0f;

        // TraitReplace 只替换指定等级，目标沿用 traitDef 与 traitDegree。
        public TraitDef sourceTraitDef;
        public int sourceTraitDegree = 0;

        // ===== TraitGive / TraitRemove / TraitReplace 共用 =====
        /// <summary>（TraitGive/TraitRemove类型用）目标特性Def</summary>
        public TraitDef traitDef;
        /// <summary>（TraitGive/TraitRemove类型用）特性Degree，通常0或1【默认0】</summary>
        public int traitDegree = 0;

        // ===== TraitRandom 专用（随机特性）=====
        /// <summary>
        /// （TraitRandom类型用）【推荐】特性池的 key（QING_PoolDef 的 defName，或标签池 key 如 "QING_Pool_Tag:人格"）。
        /// 填了它就走特性池系统抽取：Def 级筛选（稀有度/标签/前缀/commonality/defName 黑白名单）全部由池 Def 决定，
        /// 角色级适配由 traitRandomFitMode 控制，commonality = 0 的特性天然不会被抽到。
        /// 池与旧字段 traitRandomFromAll / traitRandomPool 取【交集】：只要从池抽，再要求命中的特性也在旧字段范围内。
        /// </summary>
        public string traitRandomPoolKey;
        /// <summary>
        /// （TraitRandom类型用）走池抽取时的角色适配严格度【默认 Minimal】。
        /// None=不检查角色；Minimal=已拥有/特性冲突；Full=再加工作标签、背景故事、禁用工作类型等。
        /// </summary>
        public TraitPool.TraitFitMode traitRandomFitMode = TraitPool.TraitFitMode.Minimal;
        /// <summary>
        /// （TraitRandom类型用）候选特性列表；仅当未配置 traitRandomPoolKey 时作为候选来源使用（旧行为）。
        /// 若同时配置了 traitRandomPoolKey，则本列表退化为"白名单交集"：池里抽到的特性必须也在本列表中。
        /// </summary>
        [System.Obsolete("已由 traitRandomPoolKey 取代，仅为旧版 XML 兼容保留；新内容请用特性池。", false)]
        public List<TraitDef> traitRandomPool;
        /// <summary>
        /// （TraitRandom类型用）true=旧行为下忽略 traitRandomPool 从全游戏库随机。
        /// 配置了 traitRandomPoolKey 时本字段只表示"不额外限制"，实际范围仍由池决定。
        /// </summary>
        [System.Obsolete("已由 traitRandomPoolKey 取代，仅为旧版 XML 兼容保留；新内容请用特性池。", false)]
        public bool traitRandomFromAll = false;
        /// <summary>（TraitRandom类型用）随机抽取并给予的特性数量【默认1】</summary>
        public int traitRandomCount = 1;
        /// <summary>
        /// （TraitRandom类型用）需要排除的特性defName列表，常用于排除提供本奖励的特性自身（如死境循环的QING_SJXH）。
        /// 【已由池接管】配置了 traitRandomPoolKey 时本字段不生效，请在池 Def 里用 TraitPoolFilter_DefName（whitelist=false）表达。
        /// 未配置池 key 时仍按旧行为生效。
        /// </summary>
        [System.Obsolete("已由 traitRandomPoolKey + 池内 TraitPoolFilter_DefName 取代，仅为旧版 XML 兼容保留。", false)]
        public List<string> traitRandomExcludeDefNames;
        /// <summary>
        /// 旧版随机奖励默认额外过滤 QING_KB_ 前缀。关闭此前缀过滤也不会放行内部定义。
        /// 【已由池接管】配置了 traitRandomPoolKey 时本字段不生效，请在池 Def 里用 TraitPoolFilter_Prefix（invert=true）表达。
        /// </summary>
        public bool traitRandomExcludeBlankTraits = true;
        /// <summary>（TraitRandom类型用）联机同步随机的上下文标识；同一事件内多轮抽取时由执行器自动追加轮次序号【默认TraitRandom】</summary>
        public string traitRandomSalt = "TraitRandom";

        // ===== GeneGive 专用 =====
        /// <summary>（GeneGive类型用）要给予的基因Def</summary>
        public GeneDef geneDef;

        // ===== GeneRandom 专用 =====
        /// <summary>（GeneRandom类型用）候选基因池；当geneRandomFromAll=false时必填</summary>
        public List<GeneDef> genePool;
        /// <summary>（GeneRandom类型用）true=忽略genePool，从全游戏库随机；false=仅在genePool中随机【默认false】</summary>
        public bool geneRandomFromAll = false;
        /// <summary>（GeneRandom类型用）随机抽取的数量【默认1】</summary>
        public int geneRandomCount = 1;
        /// <summary>（GeneRandom类型用）true=排除外貌类基因（发色/肤色/发型/体型等 Cosmetic 分类）【默认false】</summary>
        public bool geneExcludeAppearance = false;

        // ===== Weather 专用 =====
        /// <summary>（Weather类型用）目标天气Def</summary>
        public WeatherDef weatherDef;
        /// <summary>（Weather类型用）持续时间（tick），默认60000（约25小时）。具体持续由 RimWorld 天气管理器决定。</summary>
        public int weatherDurationTicks = 60000;

        // ===== WeaponUpgrade 专用（血淬锻造）=====
        /// <summary>（WeaponUpgrade类型用）目标槽位 Primary/Secondary【默认Primary】</summary>
        public WeaponUpgradeSlot weaponSlot = WeaponUpgradeSlot.Primary;
        /// <summary>（WeaponUpgrade类型用）品质提升等级数，默认+1【默认1】</summary>
        public int weaponQualityLevels = 1;
        /// <summary>（WeaponUpgrade类型用）品质上限，默认Legendary（null=Legendary）</summary>
        public QualityCategory? weaponMaxQuality;
        /// <summary>（WeaponUpgrade类型用）成功消息，支持占位符 {PAWN}/{WEAPON}/{OLD_QUALITY}/{NEW_QUALITY}/{SLOT}；为空则使用默认</summary>
        public string weaponSuccessMessage;
        /// <summary>（WeaponUpgrade类型用）无武器提示；支持占位符 {PAWN}/{SLOT}；为空则使用默认</summary>
        public string weaponNoWeaponMessage;
        /// <summary>（WeaponUpgrade类型用）武器不可升级提示；支持占位符 {0}=武器名；为空则使用默认</summary>
        public string weaponCannotImproveMessage;
        /// <summary>（WeaponUpgrade类型用）已到品质上限提示；支持占位符 {0}=武器名 {1}=当前品质；为空则使用默认</summary>
        public string weaponMaxQualityMessage;

        // ===== NextStage 专用（多层计数器阶段切换）=====
        /// <summary>（NextStage类型用）下一阶段 HediffDef；达到计数阈值时 AddHediff</summary>
        public HediffDef nextStageHediffDef;
        /// <summary>（NextStage类型用）预留：连续触发多少次才切换阶段，默认1【当前版本始终=1】</summary>
        public int nextStageTriggerCount = 1;

        // ===== Inspiration 专用（周期性效果组件整合）=====
        /// <summary>（Inspiration类型用）要触发的灵感Def</summary>
        public InspirationDef inspirationDef;
        /// <summary>（Inspiration类型用）触发灵感概率 0~1，默认1.0</summary>
        public float inspirationChance = 1.0f;

        // ===== Honor 专用（周期性效果组件整合）=====
        /// <summary>（Honor类型用）授予的帝国荣誉点数，默认3</summary>
        public int honorPoints = 3;

        // ===== CorpseRise 专用（尸体复苏：死亡后站起来）=====
        /// <summary>（CorpseRise用）复苏模式 Shambler/Resurrect/Mutant【默认Shambler】</summary>
        public CorpseRiseMode corpseRiseMode = CorpseRiseMode.Shambler;
        /// <summary>（CorpseRise用 / Mutant模式）目标变异体 MutantDef 的 defName。
        /// 【为何用字符串】变异体属于 Anomaly，XML 里直接引用 Def 时，未装 DLC 的玩家会在
        /// Def 加载阶段直接报红字；改成 defName + GetNamedSilentFail 可静默降级。</summary>
        public string corpseRiseMutantDefName;
        /// <summary>（CorpseRise用 / Shambler模式）蹒跚者存活的 tick 数，-1=永久【默认-1】</summary>
        public int corpseRiseLifespanTicks = -1;
        /// <summary>（CorpseRise用）延时 tick：0=死亡当场复苏；&gt;0=尸体先静置该时长再复苏（60t≈1秒）【默认0】</summary>
        public int corpseRiseDelayTicks = 0;
        /// <summary>（CorpseRise用）复苏后的阵营归属【默认Default】</summary>
        public CorpseRiseFaction corpseRiseFaction = CorpseRiseFaction.Default;
        /// <summary>（CorpseRise用）corpseRiseFaction=FactionDef 时的阵营 defName（字符串，避免缺 Mod 报错）</summary>
        public string corpseRiseFactionDefName;
        /// <summary>（CorpseRise用 / Shambler模式）忽略室内限制：true=室内与门口也能复苏【默认true】</summary>
        public bool corpseRiseIgnoreIndoors = true;
        /// <summary>（CorpseRise用）复苏后附加的基因 defName（需 Biotech；字符串，缺 DLC 时静默跳过）</summary>
        public string corpseRiseExtraGeneName;
        /// <summary>（CorpseRise用）冲突规避黑名单：身上存在其中任一 Hediff 时跳过复苏。
        /// 填 defName（纯字符串比对，不产生跨 Mod 硬依赖），用于与第三方同类死亡效果互斥【默认空】</summary>
        public List<string> corpseRiseSkipIfHediff;
        /// <summary>（CorpseRise用）是否强制要求 Anomaly 处于激活状态【默认false=按模式自动判定】</summary>
        public bool corpseRiseRequireAnomaly = false;
        /// <summary>（CorpseRise用）复活成功时在角色位置播放的 EffecterDef 的 defName；留空=不播放</summary>
        public string corpseRiseEffecterDefName;

        // ===== Divide 专用（死亡分裂：死亡时炸出一群角色）=====
        /// <summary>（Divide用）候选分裂体种类 defName 列表，每次随机取一个。
        /// 【为何用字符串】填 PawnKindDef 引用时，未装 Anomaly 的玩家在 XML 里写 Fingerspike 会直接红字；
        /// defName 字符串 + GetNamedSilentFail 可让缺 DLC 的玩家静默跳过。</summary>
        public List<string> dividePawnKindOptions;
        /// <summary>（Divide用）额外必定生成的分裂体种类 defName 列表（不受随机影响，每种各生成 1 只）</summary>
        public List<string> dividePawnKindAdditionalForced;
        /// <summary>（Divide用）随机分裂体数量区间【默认1~1】</summary>
        public IntRange dividePawnCount = new IntRange(1, 1);
        /// <summary>（Divide用）分裂体阵营归属【默认TraitHolder=与死者同阵营】</summary>
        public DivideFaction divideFaction = DivideFaction.TraitHolder;
        /// <summary>（Divide用）divideFaction=FactionDef 时的阵营 defName</summary>
        public string divideFactionDefName;
        /// <summary>（Divide用）分裂体出生后附加的 Hediff defName 列表（每次每个都尝试附加一次，
        /// 身上已有同款 Hediff 则跳过）。
        /// 【为何用字符串】同 dividePawnKindOptions：未装对应 DLC/Mod 时不会在 Def 加载阶段报红字，
        /// 解析失败静默剔除。</summary>
        public List<string> divideAddHediffDefs;
        /// <summary>（Divide用）分裂体出生后是否强制进入猎杀/狂暴精神状态【默认false】。
        /// 【为何需要】1.7 的 Verse.Hediff_Scaria.TickInterval 只在
        /// 「pawn.IsAnimal && pawn.Faction != null」时才自动启动狂暴；
        /// 无阵营（DivideFaction.None）的动物即使挂了狂暴症也不会主动攻击，
        /// 因此想让无阵营分裂体就地开咬，必须由执行器显式启动精神状态。
        /// 实际使用 PawnUtility.ManhunterStateFor：身上有 Scaria 时为 ManhunterPermanent（永久），
        /// 否则为普通的 Manhunter。人类分裂体不吃本项。</summary>
        public bool divideForceManhunter = false;
        /// <summary>（Divide用）是否飞扑入场（血肉兽式跳跃出场，需 Anomaly；无 DLC 自动退化为原地生成）【默认true】</summary>
        public bool divideSpawnAsFlyer = true;
        /// <summary>（Divide用）是否播放血肉爆浆特效与污渍（无 Anomaly 时自动降级为普通血污）【默认true】</summary>
        public bool divideMeatSplatter = true;
        /// <summary>（Divide用）爆浆污渍数量区间【默认1~2】</summary>
        public IntRange divideFilthCount = new IntRange(1, 2);
        /// <summary>（Divide用）分裂后是否销毁尸体【默认true】
        /// 【重要】销毁尸体是与「尸体复苏」互斥的机制根据：谁先消耗尸体，后来者静默跳过。</summary>
        public bool divideDestroyCorpse = true;
        /// <summary>（Divide用）是否要求 Anomaly 激活：true=未装 DLC 时整条奖励跳过【默认false】</summary>
        public bool divideRequireAnomaly = false;
        /// <summary>（Divide用）敌对阵营时是否自动组建袭击 Lord 主动进攻【默认false】。
        /// 【说明】死亡触发点已过 Pawn.Kill 的 Notify_PawnLost，GetLord() 恒为 null，
        /// 原版 Divide 依赖的 prevLord 在此场景不可得，故开启本项时由执行器新建 LordJob_AssaultColony。</summary>
        public bool divideJoinAssaultLord = false;

        // ===== Custom: QING_GenerateRandomQuest 专用 =====
        /// <summary>（Custom/QING_GenerateRandomQuest 用）随机任务点数，-1/≤0=默认使用叙事者当前威胁点数，与自然任务难度曲线一致</summary>
        public float questPoints = -1f;

        public bool IsValid
        {
            get
            {
                return rewardType switch
                {
                    TraitRewardType.Hediff => hediffDef != null,
                    TraitRewardType.Mood => !string.IsNullOrEmpty(thoughtDef),
                    TraitRewardType.SpawnItem => thingDef != null,
                    TraitRewardType.Incident => !string.IsNullOrEmpty(incidentDef),
                    TraitRewardType.Custom => !string.IsNullOrEmpty(customEffectId),
                    TraitRewardType.DevelopmentPoints => developmentPoints > 0,
                    TraitRewardType.SkillBoost => true,
                    TraitRewardType.AnomalyResearch => anomalyResearchAmount != 0,
                    TraitRewardType.PlantMatureAll => true,
                    TraitRewardType.FactionGoodwill => factionGoodwillChange != 0,
                    TraitRewardType.AbilityCooldownRefresh => true,
                    TraitRewardType.PsyfocusRestore => true,
                    // ===== 状态类奖励验证 =====
                    TraitRewardType.HediffRemove => hediffDefToRemove != null,
                    TraitRewardType.Explosion => explosionRadius > 0f,
                    TraitRewardType.AbilityGive => abilitiesToGive != null && abilitiesToGive.Count > 0,
                    TraitRewardType.SoundPlay => soundDef != null,
                    TraitRewardType.VisualEffect => visualEffectRadius > 0f,
                    TraitRewardType.HediffInRadius => hediffDef != null && targetRadius > 0f,
                    TraitRewardType.MoodInRadius => !string.IsNullOrEmpty(thoughtDef) && targetRadius > 0f,
                    TraitRewardType.Heal => healAmount > 0f || healPercentOfMax > 0f || healTendWounds,
                    TraitRewardType.HemogenGain => hemogenAmount > 0f || hemogenPercentOfMax > 0f,
                    // ===== 特性/基因类奖励验证 =====
                    TraitRewardType.TraitGive => traitDef != null,
                    TraitRewardType.TraitRemove => traitDef != null,
                    TraitRewardType.TraitReplace => sourceTraitDef != null && traitDef != null
                        && sourceTraitDef != traitDef && target != TraitRewardTarget.None
                        && TraitTransfer.Degree(sourceTraitDef, sourceTraitDegree) != null
                        && TraitTransfer.Degree(traitDef, traitDegree) != null,
                    // TraitRandom：候选来源至少有一处可用（特性池 key，或全库开关打开，或显式配置了候选池）
                    // 这里读的两个旧字段带 [Obsolete]，兼容分支必须能编译，故关掉 CS0618。
#pragma warning disable CS0618 // 类型或成员已过时
                    TraitRewardType.TraitRandom => !traitRandomPoolKey.NullOrEmpty() || traitRandomFromAll || (traitRandomPool != null && traitRandomPool.Count > 0),
#pragma warning restore CS0618 // 类型或成员已过时
                    TraitRewardType.GeneGive => geneDef != null,
                    TraitRewardType.GeneRandom => (geneRandomFromAll) || (genePool != null && genePool.Count > 0),
                    TraitRewardType.Weather => weatherDef != null,
                    TraitRewardType.WeaponUpgrade => true,   // 总是有效，槽位没有武器是运行时判定，配置本身合法
                    TraitRewardType.NextStage => nextStageHediffDef != null,
                    // ===== 灵感/荣誉类奖励验证 =====
                    TraitRewardType.Inspiration => inspirationDef != null,
                    TraitRewardType.Honor => honorPoints > 0,
                    // ===== 尸体/死亡类奖励验证 =====
                    // CorpseRise：尸体缺失、模式环境不支持（如未装 Anomaly 却要变蹒跚者）等
                    // 情况全部由执行器的守卫静默跳过，配置本身合法即算有效
                    TraitRewardType.CorpseRise => true,
                    // Divide：至少要配置一种分裂体（两侧都为空则无事可做）
                    TraitRewardType.Divide => (dividePawnKindOptions != null && dividePawnKindOptions.Count > 0)
                                              || (dividePawnKindAdditionalForced != null && dividePawnKindAdditionalForced.Count > 0),
                    _ => false
                };
            }
        }
    }

    /// <summary>
    /// 尸体复苏参数快照（通用奖励 CorpseRise 专用）
    ///
    /// 【为何需要这个类】TraitRewardConfig 是"从 Def 读出来的纯配置"，没有实现 IExposable，
    /// 无法直接进存档；而 corpseRiseDelayTicks &gt; 0 时复苏请求必须跨 Tick（乃至跨存档）保存。
    /// 因此把 CorpseRise 需要的字段摘出来做成可序列化快照，执行逻辑只写一份。
    /// </summary>
    public class CorpseRiseParams : IExposable
    {
        public CorpseRiseMode mode = CorpseRiseMode.Shambler;
        public string mutantDefName;
        public int lifespanTicks = -1;
        public CorpseRiseFaction factionMode = CorpseRiseFaction.Default;
        public string factionDefName;
        public bool ignoreIndoors = true;
        public string extraGeneName;
        public List<string> skipIfHediff;
        public bool requireAnomaly = false;
        public string effecterDefName;
        public string deathFx;

        /// <summary>从 XML 配置快照出运行期参数</summary>
        public static CorpseRiseParams FromConfig(TraitRewardConfig config)
        {
            if (config == null) return null;
            return new CorpseRiseParams
            {
                mode = config.corpseRiseMode,
                mutantDefName = config.corpseRiseMutantDefName,
                lifespanTicks = config.corpseRiseLifespanTicks,
                factionMode = config.corpseRiseFaction,
                factionDefName = config.corpseRiseFactionDefName,
                ignoreIndoors = config.corpseRiseIgnoreIndoors,
                extraGeneName = config.corpseRiseExtraGeneName,
                skipIfHediff = config.corpseRiseSkipIfHediff,
                requireAnomaly = config.corpseRiseRequireAnomaly,
                deathFx = config.deathFx,
                effecterDefName = config.corpseRiseEffecterDefName
            };
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref mode, "mode", CorpseRiseMode.Shambler);
            Scribe_Values.Look(ref mutantDefName, "mutantDefName");
            Scribe_Values.Look(ref lifespanTicks, "lifespanTicks", -1);
            Scribe_Values.Look(ref factionMode, "factionMode", CorpseRiseFaction.Default);
            Scribe_Values.Look(ref factionDefName, "factionDefName");
            Scribe_Values.Look(ref ignoreIndoors, "ignoreIndoors", true);
            Scribe_Values.Look(ref extraGeneName, "extraGeneName");
            Scribe_Collections.Look(ref skipIfHediff, "skipIfHediff", LookMode.Value);
            Scribe_Values.Look(ref requireAnomaly, "requireAnomaly", false);
            Scribe_Values.Look(ref deathFx, "deathFx");
            Scribe_Values.Look(ref effecterDefName, "effecterDefName");
        }
    }

    #endregion

    #region ==================== 通用效果配置接口 ====================

    public interface ITraitRewardEffectConfig
    {
        List<TraitRewardConfig> Rewards { get; }
        string LetterTitleKey { get; }
        string LetterTextKey { get; }
        string MessageText { get; }
        string MessageType { get; }
        bool IsValid { get; }
        int GetEffectiveCooldown(int fallbackGlobalCooldown);
    }

    #endregion

    #region ==================== 通用效果配置基类 ====================

    public abstract class TraitRewardEffectConfigBase : ITraitRewardEffectConfig
    {
        public List<TraitRewardConfig> rewards = [];

        public string letterTitleKey;
        public string letterTextKey;
        public string messageText;
        public string messageType = "Neutral";

        public virtual bool IsValid => rewards != null && rewards.Any(r => r.IsValid);

        public virtual int GetEffectiveCooldown(int fallbackGlobalCooldown)
        {
            return fallbackGlobalCooldown;
        }

        string ITraitRewardEffectConfig.LetterTitleKey => letterTitleKey;
        string ITraitRewardEffectConfig.LetterTextKey => letterTextKey;
        string ITraitRewardEffectConfig.MessageText => messageText;
        string ITraitRewardEffectConfig.MessageType => messageType;
        List<TraitRewardConfig> ITraitRewardEffectConfig.Rewards => rewards;
    }

    #endregion

    #region ==================== 通用效果扩展基类 ====================

    public abstract class TraitRewardEffectExtensionBase : DefModExtension
    {
        public bool enableEffects = true;
        public int globalCooldownTicks = -1;

        public abstract bool HasValidConfigs { get; }
    }

    #endregion

    #region ==================== 通用冷却状态 ====================

    public class TraitEffectCooldownEntry : IExposable
    {
        public TraitDef traitDef;
        public int configIndex;
        public int lastTriggerTick;
        public int cooldownDuration;

        public void ExposeData()
        {
            Scribe_Defs.Look(ref traitDef, "traitDef");
            Scribe_Values.Look(ref configIndex, "configIndex", -1);
            Scribe_Values.Look(ref lastTriggerTick, "lastTriggerTick", -1);
            Scribe_Values.Look(ref cooldownDuration, "cooldownDuration", 0);
        }
    }

    #endregion
}
