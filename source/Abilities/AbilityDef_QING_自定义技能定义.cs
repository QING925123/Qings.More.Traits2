using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// QING_ 自定义技能目标模式
    /// 仿照 VPE 的 AbilityTargetingMode，控制技能如何圈选目标：
    /// - Self：以施法者自身为目标（无需圈选，对应"对自身释放"）
    /// - Pawn：圈选任意一个小人（可通过 verbProperties.targetParams 限制含自身/敌我）
    /// - Location：圈选地图上的一个位置
    /// - AoE：圈选一个位置，再以 radius 影响范围内所有目标（范围减益/治疗等）
    /// </summary>
    public enum QING_AbilityTargetMode
    {
        /// <summary>未指定，完全遵循原版 verbProperties.targetParams 行为</summary>
        None,
        /// <summary>自动以自身为目标</summary>
        Self,
        /// <summary>圈选单个小人</summary>
        Pawn,
        /// <summary>圈选单个地图位置</summary>
        Location,
        /// <summary>圈选位置 + 半径范围影响</summary>
        AoE
    }

    /// <summary>
    /// QING_ 自定义技能定义（继承原版 AbilityDef）
    /// 
    /// 设计意图：
    /// 原版 AbilityDef 只有 verbProperties + comps 两个配置入口，"给自身/目标加状态"要么靠
    /// 原版 CompProperties_AbilityGiveHediff（字段少、目标规则死板、无观感），要么每个技能写一堆 comps。
    /// 
    /// 本类在保留原版全部字段（verbProperties/comps/statBases/cooldownTicksRange 等）的同时，
    /// 仿照 VPE 新增一层"数据驱动"字段：
    /// - targetMode：目标模式（自身/任意小人/位置/AoE）
    /// - radius：AoE 影响半径（tick 级便捷字段，自动写入 Ability_EffectRadius）
    /// - castTimeTicks：施法前摇（自动写入 verbProperties.warmupTime）
    /// - durationTimeTicks：状态持续时长（自动写入 Ability_Duration）
    /// - showRadiusRing：施法预览是否绘制范围环
    /// 
    /// 效果逻辑不写死，而是通过 modExtensions 挂载 QING_AbilityExtension 扩展（可堆叠多个），
    /// 由 QING_Ability 在施法时统一驱动。XML 根节点使用 &lt;QING_Traits.QING_AbilityDef&gt;。
    /// </summary>
    public class QING_AbilityDef : AbilityDef
    {
        /// <summary>目标模式（默认 Self，对自身释放）</summary>
        public QING_AbilityTargetMode targetMode = QING_AbilityTargetMode.Self;

        /// <summary>
        /// AoE 影响半径（格）。
        /// 仅 targetMode=AoE 时生效；写 0 表示不使用范围影响。
        /// </summary>
        public float radius;

        /// <summary>
        /// 显示用范围圈半径（格），仅用于鼠标悬停/预览时绘制提示圈。
        /// 与 radius 的区别：displayRadius 只负责视觉提示，不会写入
        /// statBases.Ability_EffectRadius，因此不会触发原版 AoE 目标展开逻辑。
        /// 适用于"以自身为中心的范围效果"技能（如范围治疗/范围减益），
        /// 用于显示与效果范围一致（或更符合直觉）的圈。
        /// </summary>
        public float displayRadius;

        /// <summary>
        /// 施法前摇时间（tick）。0 表示不覆盖，沿用 verbProperties.warmupTime。
        /// 60 tick = 1 秒。
        /// </summary>
        public int castTimeTicks;

        /// <summary>
        /// 状态持续时长（tick）。0 表示不覆盖，沿用 statBases 的 Ability_Duration。
        /// 60 tick = 1 秒，60000 tick = 1 天。
        /// 扩展（如 QING_AbilityExtension_Hediff）可在此基础上叠加 durationMultiplier。
        /// </summary>
        public int durationTimeTicks;

        /// <summary>施法预览（鼠标悬停/圈选时）是否绘制范围环，默认 true</summary>
        public bool showRadiusRing = true;

        /// <summary>
        /// 对自身释放（targetMode=Self）时是否显示施法前摇读秒圈（扇形瞄准圈），默认 true。
        /// 原版读秒圈由 Stance_Warmup.StanceDraw 绘制，前提是 verbProperties.drawAimPie=true；
        /// 本框架在 Self 模式下自动开启 drawAimPie，让"对自身释放"也有普通技能的前摇视觉反馈。
        /// </summary>
        public bool showAimPieOnSelfCast = true;

        /// <summary>
        /// 无参构造：默认使用 QING_Ability 作为运行时能力类。
        /// XML 里也可用 &lt;abilityClass&gt;QING_Traits.QING_Ability&lt;/abilityClass&gt; 显式覆盖。
        /// </summary>
        public QING_AbilityDef()
        {
            abilityClass = typeof(QING_Ability);
        }

        /// <summary>
        /// 解析期字段规整（1.6 加载时序警告：此处严禁跨查其他 Def！）。
        /// 
        /// RimWorld 1.6 中 PostLoad 由 DirectXmlToObjectNew 的源生成解析器在
        /// "逐节点 XML 解析期" 立即调用（调用堆栈：DefFromNodeNew → ParseAndReturnDef → PostLoad）。
        /// 此刻全部 Def 尚未解析入库，任何 DefDatabase.GetNamed* 查询其他类型 Def 都必然返回 null
        /// （旧代码在此查询 Ability_Duration/Ability_EffectRadius，导致每次启动刷 4 条 null 警告，
        /// 且 statBases 静默写入失败）。
        /// 
        /// 因此这里只做"不依赖其他 Def"的规整：
        /// 1. targetMode=Self → 自动以自身为目标（targetRequired=false + canTargetSelf=true）
        /// 2. castTimeTicks &gt; 0 → 写入 verbProperties.warmupTime（单位秒）
        /// 
        /// 需要跨查 StatDef 的映射（radius / durationTimeTicks → statBases）
        /// 已迁移到 ResolveReferences()（全部 Def 入库并完成跨引用回填后才执行）。
        /// </summary>
        public override void PostLoad()
        {
            base.PostLoad();

            // 确保 verbProperties 存在（Self 模式必需，其他模式也建议有）
            if (verbProperties == null)
            {
                verbProperties = new VerbProperties
                {
                    verbClass = typeof(Verb_CastAbility)
                };
            }

            // targetMode=Self：自动以自身为目标，跳过目标圈选
            if (targetMode == QING_AbilityTargetMode.Self)
            {
                targetRequired = false;
                if (verbProperties.targetParams == null)
                {
                    verbProperties.targetParams = new TargetingParameters();
                }
                verbProperties.targetParams.canTargetSelf = true;
                verbProperties.targetParams.canTargetPawns = false;
                verbProperties.targetParams.canTargetLocations = false;

                // 对自身释放也要有施法前摇读秒圈：开启 drawAimPie（Stance_Warmup 据此绘制扇形瞄准圈）
                if (showAimPieOnSelfCast)
                {
                    verbProperties.drawAimPie = true;
                }
            }

            // 施法前摇：写入 verbProperties.warmupTime（秒）
            // 仅涉及本 Def 自身字段，不跨查其他 Def，可安全在解析期执行
            if (castTimeTicks > 0)
            {
                verbProperties.warmupTime = castTimeTicks / 60f;
            }
        }

        /// <summary>
        /// 引用解析阶段的 statBases 映射（跨 Def 查询的官方安全时机）。
        /// 
        /// 由 DefDatabase&lt;T&gt;.ResolveAllReferences 在 PlayDataLoader.DoPlayLoad 流程中
        /// "全部 Def 入库 → XML 跨引用回填 → DefOf 重绑定" 完成之后统一调用，
        /// 此时从 DefDatabase 查询任何 StatDef 都必然有效。
        /// 
        /// 映射规则：
        /// 1. radius &gt; 0 → 写入 statBases.Ability_EffectRadius（原版 HasAreaOfEffect 依赖它）
        /// 2. durationTimeTicks &gt; 0 → 写入 statBases.Ability_Duration（单位秒）
        /// 
        /// 此时 XML 手写的 &lt;statBases&gt; 已完成跨引用回填，SetStatBase 的
        /// "同名覆盖、否则新增"逻辑可与手写配置正确共存。
        /// 框架会对 DefDatabase&lt;QING_AbilityDef&gt; 单独解析一次，不会与 AbilityDef 基类重复执行。
        /// </summary>
        public override void ResolveReferences()
        {
            base.ResolveReferences();

            // AoE 半径：写入原版 Ability_EffectRadius，让原版 AoE 目标展开机制生效
            if (radius > 0f)
            {
                SetStatBase(DefDatabase<StatDef>.GetNamedSilentFail("Ability_EffectRadius"), radius);
            }

            // 持续时长：写入原版 Ability_Duration（秒）
            if (durationTimeTicks > 0)
            {
                SetStatBase(DefDatabase<StatDef>.GetNamedSilentFail("Ability_Duration"), durationTimeTicks / 60f);
            }
        }

        /// <summary>
        /// 向 statBases 写入（或覆盖）一个统计值。
        /// statBases 可能为 null，需先初始化；防御性空值检查。
        /// </summary>
        /// <param name="stat">目标 StatDef</param>
        /// <param name="value">写入的值</param>
        private void SetStatBase(StatDef stat, float value)
        {
            if (stat == null)
            {
                LogUtil.Warning($"[QING_AbilityDef] SetStatBase: 传入 stat 为 null，defName={defName}");
                return;
            }
            if (statBases == null)
            {
                statBases = [];
            }
            // 若已有同名 stat 则覆盖值，否则新增条目
            for (int i = 0; i < statBases.Count; i++)
            {
                if (statBases[i].stat == stat)
                {
                    statBases[i].value = value;
                    return;
                }
            }
            statBases.Add(new StatModifier { stat = stat, value = value });
        }
    }
}
