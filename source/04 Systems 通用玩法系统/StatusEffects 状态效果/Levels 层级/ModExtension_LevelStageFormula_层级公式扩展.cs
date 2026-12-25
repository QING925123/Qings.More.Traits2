using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 属性作用方式
    /// </summary>
    public enum QING_StatOperation
    {
        /// <summary>加算：写入 stage.statOffsets（如 MeleeDamageFactor +0.05）</summary>
        Offset,

        /// <summary>乘算：写入 stage.statFactors（如 IncomingDamageFactor 0.9）</summary>
        Factor
    }

    /// <summary>
    /// 阶梯档位的成长类型（用于按公式批量生成 stages）
    /// </summary>
    public enum QING_StatGrowthType
    {
        /// <summary>
        /// 线性：第 n 档数值 = baseValue + growthPerStage * n（n 从 0 开始）
        /// </summary>
        Linear,

        /// <summary>
        /// 指数：第 n 档数值 = baseValue * growthPerStage ^ n
        /// growthPerStage 为「每档乘数」，例如 1.05 表示每档在上一档基础上 +5%
        /// </summary>
        Exponential,

        /// <summary>
        /// 递减：总增幅 = growthPerStage，按 1-exp(-k*t) 曲线铺开到最后一档（收益递减）
        /// 适合「越堆越强但增幅趋缓」的设计，curvePower 控制递减陡峭程度
        /// </summary>
        Diminishing
    }

    /// <summary>
    /// 连续曲线的插值类型（t 为 0~1 的归一化层数进度）
    /// </summary>
    public enum QING_StatCurveType
    {
        /// <summary>线性：k = t</summary>
        Linear,

        /// <summary>平方根：k = sqrt(t)，前期涨得快、后期趋缓</summary>
        Sqrt,

        /// <summary>对数：k = log10(1 + 9t)，比 sqrt 更平缓</summary>
        Log,

        /// <summary>指数趋近：k = (1-exp(-p*t)) / (1-exp(-p))，曲线最平滑，收益递减最明显</summary>
        Diminishing
    }

    /// <summary>
    /// 单条「按公式生成档位」的属性配置
    /// </summary>
    public class StatFormulaConfig
    {
        /// <summary>目标属性</summary>
        public StatDef stat;

        /// <summary>作用方式（Offset 走 statOffsets，Factor 走 statFactors）</summary>
        public QING_StatOperation operation = QING_StatOperation.Offset;

        /// <summary>第 1 档的基础数值</summary>
        public float baseValue = 0f;

        /// <summary>成长类型</summary>
        public QING_StatGrowthType growthType = QING_StatGrowthType.Linear;

        /// <summary>
        /// Linear：每档增量；Exponential：每档乘数；Diminishing：总增幅
        /// </summary>
        public float growthPerStage = 0.1f;

        /// <summary>Diminishing 专用：递减陡峭程度（越大越早趋近上限），默认 3</summary>
        public float curvePower = 3f;

        /// <summary>是否启用数值上限保护</summary>
        public bool useCap = false;

        /// <summary>上限值（按 baseValue 的正负方向钳制）</summary>
        public float cap = 0f;
    }

    /// <summary>
    /// 层级公式扩展 —— 挂在 HediffDef 上，用公式批量生成 stages
    ///
    /// 【设计意图】
    /// 手写 N 个 stage 很啰嗦（尤其是指数成长，如每层 ×1.05 到 20 层）。
    /// 本扩展允许在 XML 里只声明「档位数 + 起止间距 + 属性公式」，
    /// 由 QING_LevelStageFormulaApplier 在游戏启动阶段（Def 加载完成后）一次性生成 stages。
    ///
    /// 【与「实用特性」做法的关键差异】
    ///  - 只在启动阶段构建一次，不在运行时修改全局 def
    ///  - 不擅自修改 def.maxSeverity（层数上限仍由 XML 的 maxSeverity 控制）
    ///  - 若该 def 已有手写 stages，则跳过生成并打警告，绝不覆盖手写配置
    ///
    /// 【使用方式】
    /// <modExtensions>
    ///   <li Class="QING_Traits.ModExtension_QING_LevelStageFormula">
    ///     <stageCount>20</stageCount>
    ///     <startSeverity>1</startSeverity>
    ///     <severityStep>1</severityStep>
    ///     <statFormulas>
    ///       <li>
    ///         <stat>MeleeDamageFactor</stat>
    ///         <operation>Offset</operation>
    ///         <baseValue>0.03</baseValue>
    ///         <growthType>Exponential</growthType>
    ///         <growthPerStage>1.05</growthPerStage>
    ///       </li>
    ///     </statFormulas>
    ///   </li>
    /// </modExtensions>
    /// </summary>
    public class ModExtension_QING_LevelStageFormula : DefModExtension
    {
        /// <summary>生成的档位数量</summary>
        public int stageCount = 10;

        /// <summary>第 1 档的 minSeverity</summary>
        public float startSeverity = 1f;

        /// <summary>每档之间的 minSeverity 间距</summary>
        public float severityStep = 1f;

        /// <summary>
        /// 档位名称的翻译 key（默认 QING_LevelStage_Label = "{0}层"）。
        /// 需要自定义命名风格时（如「骸御·{0}」），在此填写自己的 key。
        /// </summary>
        public string labelKey = "QING_LevelStage_Label";

        /// <summary>属性公式列表</summary>
        public List<StatFormulaConfig> statFormulas;

        /// <summary>
        /// 按公式生成完整的 stages 列表。
        /// 档位 label 走 labelKey 指定的翻译 key（{0} = 档位序号，从 1 开始）。
        /// </summary>
        public List<HediffStage> BuildStages()
        {
            int count = Mathf.Max(1, stageCount);
            List<HediffStage> stages = new List<HediffStage>(count);

            // 未配置 labelKey 时回落到默认 key，保证档位名始终有值
            string stageLabelKey = labelKey.NullOrEmpty() ? "QING_LevelStage_Label" : labelKey;

            for (int i = 0; i < count; i++)
            {
                HediffStage stage = new HediffStage
                {
                    minSeverity = startSeverity + i * severityStep,
                    label = stageLabelKey.Translate(i + 1)
                };

                if (statFormulas != null)
                {
                    List<StatModifier> offsets = null;
                    List<StatModifier> factors = null;

                    foreach (StatFormulaConfig cfg in statFormulas)
                    {
                        // 防御性检查：XML 里漏填 stat 时跳过该条，不影响其它条目
                        if (cfg?.stat == null) continue;

                        StatModifier modifier = new StatModifier
                        {
                            stat = cfg.stat,
                            value = Evaluate(cfg, i)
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
                }

                stages.Add(stage);
            }

            return stages;
        }

        /// <summary>
        /// 计算第 stageIndex 档（从 0 开始）的数值
        /// </summary>
        private float Evaluate(StatFormulaConfig cfg, int stageIndex)
        {
            int count = Mathf.Max(1, stageCount);
            float value;

            switch (cfg.growthType)
            {
                case QING_StatGrowthType.Exponential:
                    // 第 n 档 = base * 乘数^n
                    value = cfg.baseValue * Mathf.Pow(Mathf.Max(0f, cfg.growthPerStage), stageIndex);
                    break;

                case QING_StatGrowthType.Diminishing:
                {
                    // 把总增幅按 1-exp(-k*t) 铺开到最后一档，t 为 0~1 的档位进度
                    float power = Mathf.Max(0.01f, cfg.curvePower);
                    float denominator = 1f - Mathf.Exp(-power);
                    float t = count <= 1 ? 0f : (float)stageIndex / (count - 1);
                    float k = denominator <= 0.0001f ? t : (1f - Mathf.Exp(-power * t)) / denominator;
                    value = cfg.baseValue + cfg.growthPerStage * k;
                    break;
                }

                default:
                    // 线性：第 n 档 = base + 增量*n
                    value = cfg.baseValue + cfg.growthPerStage * stageIndex;
                    break;
            }

            if (cfg.useCap)
            {
                // 钳制方向按「成长方向」判断，而不是按 baseValue 的正负：
                // Factor 型配置的 baseValue 恒为正（如 1.0），但 growthPerStage 可能为负（递减），
                // 若按 baseValue 判断会把整条递减曲线误压到 cap 上。
                //   Exponential —— growthPerStage 是「每档乘数」，>= 1 表示增长
                //   Linear / Diminishing —— growthPerStage 是「增量/总增幅」，>= 0 表示增长
                bool increasing = cfg.growthType == QING_StatGrowthType.Exponential
                    ? cfg.growthPerStage >= 1f
                    : cfg.growthPerStage >= 0f;

                // 增长时保护上限，衰减时保护下限
                value = increasing ? Mathf.Min(value, cfg.cap) : Mathf.Max(value, cfg.cap);
            }

            return value;
        }
    }
}
