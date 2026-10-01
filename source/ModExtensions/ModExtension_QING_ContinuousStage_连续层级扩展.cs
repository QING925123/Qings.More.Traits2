using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 单条「连续曲线」属性配置
    ///
    /// 用两个锚点定义一条曲线：
    ///   - valueAtZero：层数为 0 时的数值
    ///   - valueAtMax：层数达到「归一化上限」时的数值
    /// 归一化上限默认取 def.maxSeverity，可用 maxLevelOverride 为本条属性单独指定。
    /// 中间层数按 curveType 在两点之间插值，因此数值天然有界，不会失控。
    /// </summary>
    public class ContinuousStatConfig
    {
        /// <summary>目标属性</summary>
        public StatDef stat;

        /// <summary>作用方式（Offset 走 statOffsets，Factor 走 statFactors）</summary>
        public QING_StatOperation operation = QING_StatOperation.Offset;

        /// <summary>曲线插值类型</summary>
        public QING_StatCurveType curveType = QING_StatCurveType.Linear;

        /// <summary>层数为 0 时的数值</summary>
        public float valueAtZero = 0f;

        /// <summary>层数达到上限时的数值</summary>
        public float valueAtMax = 0f;

        /// <summary>Diminishing 曲线专用：递减陡峭程度（越大越早趋近上限），默认 3</summary>
        public float curvePower = 3f;

        /// <summary>
        /// 本条属性专用的「归一化上限」（层数涨到该值即取满 valueAtMax，之后保持不变）。
        /// &lt;= 0（默认）表示不启用，回落到 def.maxSeverity / fallbackMaxLevel。
        ///
        /// 【用途】让不同属性拥有各自的「到顶层数」：
        ///   承伤系数按 30 层归一化，移速 12 层就到顶——两条曲线进度互不干扰。
        /// </summary>
        public float maxLevelOverride = 0f;

        /// <summary>
        /// 本条配置作用的、目标为「能力（PawnCapacityDef）」时填写（如 Consciousness 意识、Moving 移动）。
        /// 非空时输出到 HediffStage.capMods 的加法偏移，与 stat 二选一（两者都填时优先 capacity）。
        /// 说明：原版只有 capMods 能修改能力值，statOffsets 做不到。
        /// </summary>
        public PawnCapacityDef capacity;

        /// <summary>
        /// 【无上限递减模式】每 unitCount 个目标提供的增量（线性基准速率）。
        /// 与 unitCount 同时大于 0 时启用本模式：
        ///     value = unitValue × (目标数 / unitCount) ^ curvePower
        /// 此模式下忽略 valueAtZero / valueAtMax / maxLevelOverride，数值无上限但增长趋缓。
        /// 例：每 3 具尸体 +1% 且收益递减 → unitCount=3, unitValue=0.01, curvePower=0.5
        /// </summary>
        public float unitValue = 0f;

        /// <summary>【无上限递减模式】基准单位目标数（如 3 = 每 3 个目标 +unitValue）[0=不启用]</summary>
        public int unitCount = 0;
    }

    /// <summary>
    /// 连续层级扩展 —— 挂在 HediffDef 上，开启「运行时动态 Stage（平滑曲线）」模式
    ///
    /// 【设计意图】
    /// XML 手写的 stages 只能表达「阶梯式」档位（第 3 层跳一档、第 6 层再跳一档）。
    /// 但很多设计需要「平滑成长」或「收益递减」，例如：
    ///   - 受击系数 = 100 / (层数 + 100)（越堆收益越小）
    ///   - 移速加成 = 0.5 * sqrt(层数 / 上限)（前期涨得快）
    /// 这类曲线用阶梯表达需要写几十档，且曲线形状仍然不连续。
    ///
    /// 本扩展让 Hediff_QING_Level 在运行时按曲线公式算出一个动态 HediffStage，
    /// 直接返回给 CurStage，从而做到连续、平滑、有界。
    ///
    /// 【注意】
    ///  - 挂载本扩展后，该 HediffDef 的 XML stages 将不再生效（动态 Stage 优先）
    ///  - 与 ModExtension_QING_LevelStageFormula 互斥，同时配置时以本扩展为准并打警告
    ///  - 层数上限仍取 def.maxSeverity；未配置时取 fallbackMaxLevel。
    ///    每条属性还可用 maxLevelOverride 单独指定自己的「到顶层数」，
    ///    从而让不同属性拥有各自的成长进度（例如移速 12 层到顶、承伤 30 层到顶）
    ///
    /// 【使用方式】
    /// <modExtensions>
    ///   <li Class="QING_Traits.ModExtension_QING_ContinuousStage">
    ///     <fallbackMaxLevel>10</fallbackMaxLevel>
    ///     <stats>
    ///       <li>
    ///         <stat>IncomingDamageFactor</stat>
    ///         <operation>Factor</operation>
    ///         <curveType>Diminishing</curveType>
    ///         <valueAtZero>1.0</valueAtZero>
    ///         <valueAtMax>0.5</valueAtMax>
    ///         <curvePower>3</curvePower>
    ///         <!-- 本条属性 30 层到顶（不写则跟随 def.maxSeverity） -->
    ///         <maxLevelOverride>30</maxLevelOverride>
    ///       </li>
    ///       <li>
    ///         <stat>MoveSpeed</stat>
    ///         <operation>Offset</operation>
    ///         <curveType>Sqrt</curveType>
    ///         <valueAtZero>0</valueAtZero>
    ///         <valueAtMax>0.6</valueAtMax>
    ///         <!-- 移速 12 层就到顶，之后不再增长 -->
    ///         <maxLevelOverride>12</maxLevelOverride>
    ///       </li>
    ///     </stats>
    ///   </li>
    /// </modExtensions>
    ///
    /// 【能力（capMods）写法】用 capacity 代替 stat，可修改意识等 PawnCapacity；
    /// 配合 unitValue + unitCount 即为「无上限递减」模式（不写 valueAtZero/valueAtMax）：
    ///   <li>
    ///     <capacity>Consciousness</capacity>
    ///     <unitValue>0.01</unitValue>   <!-- 每 unitCount 个目标 +1% -->
    ///     <unitCount>3</unitCount>
    ///     <curvePower>0.5</curvePower>  <!-- 幂指数：&lt;1 为收益递减且无上限 -->
    ///   </li>
    /// </summary>
    public class ModExtension_QING_ContinuousStage : DefModExtension
    {
        /// <summary>曲线属性配置列表</summary>
        public List<ContinuousStatConfig> stats;

        /// <summary>def.maxSeverity 未配置（&lt;=0）时，用于归一化层数进度的兜底上限</summary>
        public float fallbackMaxLevel = 10f;

        /// <summary>
        /// 按当前「驱动值」构建动态 Stage。
        /// 驱动值在层数模式下是 level，在严重度模式下是 Severity。
        /// 每次调用都会新建一个 HediffStage（由调用方缓存，避免高频分配）。
        /// </summary>
        /// <param name="source">当前驱动值（层数 或 严重度）</param>
        /// <param name="def">宿主 HediffDef（用于读取 maxSeverity）</param>
        public HediffStage BuildStage(float source, HediffDef def)
        {
            HediffStage stage = new HediffStage();
            if (stats == null || stats.Count == 0)
            {
                return stage;
            }

            List<StatModifier> offsets = null;
            List<StatModifier> factors = null;
            List<PawnCapacityModifier> capMods = null;

            foreach (ContinuousStatConfig cfg in stats)
            {
                if (cfg == null) continue;

                float value = Evaluate(cfg, source, def);

                // 能力型（capMods）：原版唯一能修改 PawnCapacity 的途径，优先于 stat
                if (cfg.capacity != null)
                {
                    capMods ??= new List<PawnCapacityModifier>();
                    capMods.Add(new PawnCapacityModifier
                    {
                        capacity = cfg.capacity,
                        offset = value
                    });
                    continue;
                }

                // 属性型：XML 里漏填 stat 时跳过该条
                if (cfg.stat == null) continue;

                StatModifier modifier = new StatModifier
                {
                    stat = cfg.stat,
                    value = value
                };

                if (cfg.operation == QING_StatOperation.Factor)
                {
                    factors ??= new List<StatModifier>();
                    factors.Add(modifier);
                }
                else
                {
                    offsets ??= new List<StatModifier>();
                    offsets.Add(modifier);
                }
            }

            stage.statOffsets = offsets;
            stage.statFactors = factors;
            stage.capMods = capMods;
            return stage;
        }

        /// <summary>
        /// 构建悬浮提示文本：「当前数值」逐条列出。
        /// 文案走翻译 key，中英双语。
        /// </summary>
        /// <param name="source">当前驱动值（层数 或 严重度）</param>
        /// <param name="def">宿主 HediffDef</param>
        public string BuildTooltipText(float source, HediffDef def)
        {
            if (stats == null || stats.Count == 0)
            {
                return null;
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("QING_Level_ContinuousHeader".Translate());

            foreach (ContinuousStatConfig cfg in stats)
            {
                if (cfg == null) continue;

                // 与 BuildStage 共用同一套求值逻辑，保证提示文本与实际生效数值一致
                float value = Evaluate(cfg, source, def);

                // 能力型：offset 是加法偏移，0.01 即 +1%，用百分比显示更直观
                if (cfg.capacity != null)
                {
                    sb.AppendLine("QING_Level_ContinuousLine".Translate(
                        cfg.capacity.LabelCap, value.ToStringPercent()));
                    continue;
                }

                if (cfg.stat == null) continue;
                // ValueToString 会自动处理百分比/小数位等显示格式
                sb.AppendLine("QING_Level_ContinuousLine".Translate(cfg.stat.LabelCap, cfg.stat.ValueToString(value)));
            }

            return sb.ToString().TrimEnd('\r', '\n');
        }

        /// <summary>
        /// 解析出「本条属性」使用的归一化上限（层数涨到该值即取满 valueAtMax）。
        /// 优先级：maxLevelOverride &gt; def.maxSeverity &gt; fallbackMaxLevel &gt; 1。
        /// 任何一层都保证返回正数，避免除零导致 t 变成 Infinity。
        /// </summary>
        private float ResolveMaxLevel(ContinuousStatConfig cfg, HediffDef def)
        {
            // 1) 本条属性显式指定的专用上限优先
            if (cfg != null && cfg.maxLevelOverride > 0f)
            {
                return cfg.maxLevelOverride;
            }

            // 2) 回落到整个 HediffDef 的层数上限
            if (def != null && def.maxSeverity > 0f)
            {
                return def.maxSeverity;
            }

            // 3) 再回落到扩展级兜底值；仍非法时用 1 兜底
            return fallbackMaxLevel > 0f ? fallbackMaxLevel : 1f;
        }

        /// <summary>
        /// 统一求值入口，两种模式二选一：
        ///   1) 无上限递减模式（同时配了 unitValue 与 unitCount）：
        ///      value = unitValue × (目标数 / unitCount) ^ curvePower
        ///      数值无上限，curvePower 作幂指数（1 = 纯线性，&lt;1 = 收益递减）
        ///   2) 传统锚定模式：归一化到 [0,1] 后在 valueAtZero ~ valueAtMax 之间插值
        /// </summary>
        /// <param name="source">当前驱动值（层数 或 严重度）</param>
        /// <param name="def">宿主 HediffDef（锚定模式用于解析归一化上限）</param>
        private float Evaluate(ContinuousStatConfig cfg, float source, HediffDef def)
        {
            // —— 模式 1：无上限递减 ——
            if (cfg.unitCount > 0 && cfg.unitValue != 0f)
            {
                float units = source / cfg.unitCount;
                if (units < 0f) units = 0f;
                float exponent = Mathf.Clamp(cfg.curvePower, 0.01f, 1f);
                return cfg.unitValue * Mathf.Pow(units, exponent);
            }

            // —— 模式 2：两端锚定插值 ——
            float t = Mathf.Clamp01(source / ResolveMaxLevel(cfg, def));
            float k = EvaluateCurve(cfg, t);
            return cfg.valueAtZero + (cfg.valueAtMax - cfg.valueAtZero) * k;
        }

        /// <summary>
        /// 曲线形状：把归一化进度 t（0~1）映射为曲线系数 k（0~1）。
        /// </summary>
        private float EvaluateCurve(ContinuousStatConfig cfg, float t)
        {
            switch (cfg.curveType)
            {
                case QING_StatCurveType.Sqrt:
                    return Mathf.Sqrt(t);

                case QING_StatCurveType.Log:
                    // log10(1 + 9t)：t=0 → 0，t=1 → 1，比 sqrt 更平缓
                    return Mathf.Log(1f + 9f * t) / Mathf.Log(10f);

                case QING_StatCurveType.Diminishing:
                {
                    float power = Mathf.Max(0.01f, cfg.curvePower);
                    float denominator = 1f - Mathf.Exp(-power);
                    return denominator <= 0.0001f ? t : (1f - Mathf.Exp(-power * t)) / denominator;
                }

                default:
                    return t;
            }
        }
    }
}
