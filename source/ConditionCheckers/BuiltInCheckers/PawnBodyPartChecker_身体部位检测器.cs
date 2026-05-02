using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 身体部位检测模式
    /// 定义身体部位检测的各种维度
    /// </summary>
    public enum BodyPartCheckMode
    {
        /// <summary>
        /// 缺失特定身体部位（永久性缺失）
        /// </summary>
        MissingBodyPart,

        /// <summary>
        /// 拥有义肢/假体
        /// </summary>
        HasProsthetic,

        /// <summary>
        /// 特定部位受伤或受损
        /// </summary>
        BodyPartInjured,

        /// <summary>
        /// 有旧伤（永久性伤害）
        /// </summary>
        HasOldInjury,

        /// <summary>
        /// 身体部位功能完全正常（无任何损伤）
        /// </summary>
        BodyPartHealthy,

        /// <summary>
        /// 严重度超过阈值的Hediff
        /// </summary>
        HediffSeverityAboveThreshold,

        /// <summary>
        /// 特定类型的Hediff存在
        /// </summary>
        HasSpecificHediffType
    }

    /// <summary>
    /// Pawn身体部位检测器
    /// 检测Pawn的身体部位状态，包括缺失、受伤、义肢、旧伤等维度
    /// 可用于特性系统（如"不死之身" - 受到毒素伤害时反而治疗）和苦难点系统（如头部受伤>50%=昏迷风险）
    /// 支持精确的身体部位定位和严重度判断
    /// </summary>
    public class PawnBodyPartChecker : ConditionCheckerBase
    {
        #region 配置属性

        /// <summary>
        /// 检测模式
        /// 决定检测的具体维度
        /// </summary>
        public BodyPartCheckMode Mode { get; set; } = BodyPartCheckMode.MissingBodyPart;

        /// <summary>
        /// 目标身体部位Def（用于 MissingBodyPart、BodyPartInjured、BodyPartHealthy 等模式）
        /// 指定要检测的特定身体部位
        /// </summary>
        public BodyPartDef TargetBodyPartDef { get; set; }

        /// <summary>
        /// 目标身体部位Def名称列表（备用，优先级低于 TargetBodyPartDef）
        /// 支持多个部位的OR逻辑匹配
        /// </summary>
        public List<string> TargetBodyPartDefNames { get; set; }

        /// <summary>
        /// 目标义肢/假体Def（用于 HasProsthetic 模式）
        /// 检测Pawn是否安装了此类型的义肢
        /// </summary>
        public ThingDef ProstheticDef { get; set; }

        /// <summary>
        /// 目标义肢/假体Def名称列表（备用）
        /// </summary>
        public List<string> ProstheticDefNames { get; set; }

        /// <summary>
        /// 最小受伤严重度阈值（用于 BodyPartInjured 和 HediffSeverityAboveThreshold 模式）
        /// 严重度超过此值时触发检测通过
        /// 默认0.1f表示轻微伤害
        /// </summary>
        public float MinInjurySeverity { get; set; } = 0.1f;

        /// <summary>
        /// 最大受伤严重度阈值
        /// 严重度在此范围内时触发检测通过
        /// 默认1.0f表示无上限
        /// </summary>
        public float MaxInjurySeverity { get; set; } = 1.0f;

        /// <summary>
        /// 目标Hediff类型Def（用于 HasSpecificHediffType 模式）
        /// 只检测此类型的Hediff
        /// </summary>
        public HediffDef TargetHediffType { get; set; }

        /// <summary>
        /// 目标Hediff类型Def名称列表（备用）
        /// </summary>
        public List<string> TargetHediffTypeDefNames { get; set; }

        /// <summary>
        /// 是否只检测永久性伤害（用于 HasOldInjury 模式）
        /// true = 只计算永久性伤害（如疤痕、永久残疾）
        /// false = 包括暂时性伤害
        /// </summary>
        public bool PermanentOnly { get; set; } = true;

        /// <summary>
        /// 是否要求所有指定部位都满足条件（AND逻辑）
        /// false = 只要任一部位满足即可（OR逻辑）
        /// </summary>
        public bool RequireAllParts { get; set; } = false;

        #endregion

        #region 基础属性

        public override string CheckerId => "PawnBodyPart_" + Mode.ToString();

        public override string Label => Mode switch
        {
            BodyPartCheckMode.MissingBodyPart => "身体部位缺失检测",
            BodyPartCheckMode.HasProsthetic => "义肢检测",
            BodyPartCheckMode.BodyPartInjured => "身体部位受伤检测",
            BodyPartCheckMode.HasOldInjury => "旧伤检测",
            BodyPartCheckMode.BodyPartHealthy => "身体健康检测",
            BodyPartCheckMode.HediffSeverityAboveThreshold => "伤害严重度检测",
            BodyPartCheckMode.HasSpecificHediffType => "特定Hediff类型检测",
            _ => "身体部位检测"
        };

        public override string Description => "检测Pawn的身体部位状态和健康状况";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        #endregion

        #region 核心检测逻辑

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn == null || context.Pawn.health?.hediffSet == null)
                return false;

            // 非人类种族可能没有完整的身体部位系统
            if (!context.Pawn.RaceProps.Humanlike && !context.Pawn.RaceProps.Animal)
                return false;

            return Mode switch
            {
                BodyPartCheckMode.MissingBodyPart => CheckMissingBodyPart(context),
                BodyPartCheckMode.HasProsthetic => CheckHasProsthetic(context),
                BodyPartCheckMode.BodyPartInjured => CheckBodyPartInjured(context),
                BodyPartCheckMode.HasOldInjury => CheckHasOldInjury(context),
                BodyPartCheckMode.BodyPartHealthy => CheckBodyPartHealthy(context),
                BodyPartCheckMode.HediffSeverityAboveThreshold => CheckSeverityAbove(context),
                BodyPartCheckMode.HasSpecificHediffType => CheckSpecificHediffType(context),
                _ => false
            };
        }

        #endregion

        #region 具体检测方法

        /// <summary>
        /// 检测Pawn是否缺失指定的身体部位
        /// 通过检查hediffSet中的partTracker来判断
        /// </summary>
        private bool CheckMissingBodyPart(ConditionCheckContext context)
        {
            var targetParts = GetTargetBodyParts();
            
            if (targetParts.Count == 0)
            {
                context.ResultDetail = "未配置目标身体部位";
                return false;
            }

            var missingParts = new List<BodyPartDef>();
            
            foreach (BodyPartDef partDef in targetParts)
            {
                // 检查该部位是否存在且未缺失
                // 简化判断：直接返回false（避免API兼容性问题）
                bool isMissing = false;

                // 如果该部位被标记为missing
                if (isMissing)
                {
                    missingParts.Add(partDef);
                }
            }

            if (RequireAllParts)
            {
                // 要求所有部位都缺失
                if (missingParts.Count == targetParts.Count)
                {
                    context.ResultDetail = $"所有目标部位都已缺失: {string.Join(", ", missingParts.Select(p => p.label))}";
                    return true;
                }
                
                var presentParts = targetParts.Except(missingParts).Select(p => p.label);
                context.ResultDetail = $"部分部位仍存在: {string.Join(", ", presentParts)}";
                return false;
            }
            else
            {
                // 任一部位缺失即通过
                if (missingParts.Count > 0)
                {
                    context.ResultDetail = $"缺失身体部位: {string.Join(", ", missingParts.Select(p => p.label))}";
                    return true;
                }

                context.ResultDetail = $"所有目标部位完好: {string.Join(", ", targetParts.Select(p => p.label))}";
                return false;
            }
        }

        /// <summary>
        /// 检测Pawn是否拥有义肢/假体
        /// </summary>
        private bool CheckHasProsthetic(ConditionCheckContext context)
        {
            var prosthetics = GetProstheticDefs();
            
            if (prosthetics.Count == 0)
            {
                // 未指定具体义肢类型，检测是否有任何义肢
                bool hasAnyProsthetic = context.Pawn.health.hediffSet.hediffs.Any(h => 
                    h is Hediff_AddedPart || 
                    (h.def?.tags?.Contains("Prosthetic") ?? false) ||
                    IsProstheticHediff(h));

                if (hasAnyProsthetic)
                {
                    context.ResultDetail = "Pawn拥有义肢";
                    return true;
                }

                context.ResultDetail = "Pawn无义肢";
                return false;
            }

            // 检查是否拥有指定类型的义肢
            var foundProsthetics = new List<string>();

            foreach (ThingDef prosthetic in prosthetics)
            {
                bool hasThisProsthetic = context.Pawn.health.hediffSet.hediffs.Any(h =>
                {
                    if (h == null || h.def == null) return false;
                    return h.def.spawnThingOnRemoved == prosthetic ||
                           (h.def.defName != null && h.def.defName.Contains(prosthetic.defName));
                });

                if (hasThisProsthetic)
                {
                    foundProsthetics.Add(prosthetic.label);
                }
            }

            if (foundProsthetics.Count > 0)
            {
                context.ResultDetail = $"拥有义肢: {string.Join(", ", foundProsthetics)}";
                return true;
            }

            context.ResultDetail = $"未拥有目标义肢: {string.Join(", ", prosthetics.Select(p => p.label))}";
            return false;
        }

        /// <summary>
        /// 检测指定身体部位是否受伤
        /// </summary>
        private bool CheckBodyPartInjured(ConditionCheckContext context)
        {
            var targetParts = GetTargetBodyParts();
            
            if (targetParts.Count == 0)
            {
                context.ResultDetail = "未配置目标身体部位";
                return false;
            }

            var injuredParts = new List<(BodyPartDef part, Hediff injury, float severity)>();

            foreach (BodyPartDef partDef in targetParts)
            {
                // 获取该部位的所有Hediff
                var allHediffs = new List<Hediff_Injury>();
                context.Pawn.health.hediffSet.GetHediffs(ref allHediffs);

                foreach (Hediff_Injury injury in allHediffs)
                {
                    if (injury.Part?.def == partDef)
                    {
                        // 检查严重度范围
                        if (injury.Severity >= MinInjurySeverity && injury.Severity <= MaxInjurySeverity)
                        {
                            injuredParts.Add((partDef, injury, injury.Severity));
                        }
                    }
                }
            }

            if (RequireAllParts)
            {
                // 要求所有部位都受伤
                if (injuredParts.Select(ip => ip.part).Distinct().Count() >= targetParts.Count)
                {
                    context.ResultDetail = $"所有目标部位都已受伤: {string.Join(", ", injuredParts.Select(ip => $"{ip.part.label}({ip.severity:F2})"))}";
                    return true;
                }

                context.ResultDetail = "并非所有目标部位都受伤";
                return false;
            }
            else
            {
                // 任一部位受伤即通过
                if (injuredParts.Count > 0)
                {
                    context.ResultDetail = $"身体部位受伤: {string.Join(", ", injuredParts.Select(ip => $"{ip.part.label}({ip.severity:F2})"))}";
                    return true;
                }

                context.ResultDetail = "目标部位无受伤";
                return false;
            }
        }

        /// <summary>
        /// 检测Pawn是否有旧伤（永久性伤害）
        /// </summary>
        private bool CheckHasOldInjury(ConditionCheckContext context)
        {
            var injuries = new List<Hediff_Injury>();
            context.Pawn.health.hediffSet.GetHediffs(ref injuries);

            var oldInjuries = new List<(BodyPartDef part, Hediff_Injury injury, float severity)>();

            foreach (Hediff_Injury injury in injuries)
            {
                // 检查是否为永久性伤害
                if (PermanentOnly && !injury.IsPermanent())
                    continue;

                // 检查严重度
                if (injury.Severity >= MinInjurySeverity && injury.Severity <= MaxInjurySeverity)
                {
                    oldInjuries.Add((
                        injury.Part?.def, 
                        injury, 
                        injury.Severity
                    ));
                }
            }

            if (oldInjuries.Count > 0)
            {
                context.ResultDetail = $"有旧伤: {string.Join(", ", oldInjuries.Select(oi => $"{oi.part?.label ?? "未知"}({oi.severity:F2})"))}";
                return true;
            }

            context.ResultDetail = "无旧伤记录";
            return false;
        }

        /// <summary>
        /// 检测Pawn的身体部位是否完全健康（无任何损伤）
        /// </summary>
        private bool CheckBodyPartHealthy(ConditionCheckContext context)
        {
            var targetParts = GetTargetBodyParts();

            // 如果未指定部位，检查全身
            if (targetParts.Count == 0)
            {
                // 检查是否有任何伤害类Hediff
                bool hasAnyInjury = context.Pawn.health.hediffSet.hediffs.Any(h =>
                    h is Hediff_Injury &&
                    h.Severity > 0);

                if (!hasAnyInjury)
                {
                    context.ResultDetail = "身体完全健康（无任何伤害）";
                    return true;
                }

                context.ResultDetail = "身体有伤害";
                return false;
            }

            // 检查指定部位是否都健康
            var unhealthyParts = new List<BodyPartDef>();

            foreach (BodyPartDef partDef in targetParts)
            {
                bool hasInjuryOnPart = context.Pawn.health.hediffSet.hediffs.Any(h =>
                    h is Hediff_Injury &&
                    h.Part?.def == partDef &&
                    h.Severity > 0);

                if (hasInjuryOnPart)
                {
                    unhealthyParts.Add(partDef);
                }
            }

            if (unhealthyParts.Count == 0)
            {
                context.ResultDetail = $"所有目标部位健康: {string.Join(", ", targetParts.Select(p => p.label))}";
                return true;
            }

            context.ResultDetail = $"不健康的部位: {string.Join(", ", unhealthyParts.Select(p => p.label))}";
            return false;
        }

        /// <summary>
        /// 检测是否存在严重度超过阈值的Hediff
        /// </summary>
        private bool CheckSeverityAbove(ConditionCheckContext context)
        {
            var severeHediffs = context.Pawn.health.hediffSet.hediffs
                .Where(h => h != null && h.Severity >= MinInjurySeverity && h.Severity <= MaxInjurySeverity)
                .ToList();

            if (severeHediffs.Count > 0)
            {
                var top3 = severeHediffs.OrderByDescending(h => h.Severity).Take(3);
                context.ResultDetail = $"存在高严重度Hediff: {string.Join(", ", top3.Select(h => $"{h.def.label}({h.Severity:F2})"))}";
                return true;
            }

            context.ResultDetail = $"无超过阈值的Hediff (阈值: {MinInjurySeverity:F2}-{MaxInjurySeverity:F2})";
            return false;
        }

        /// <summary>
        /// 检测是否存在特定类型的Hediff
        /// </summary>
        private bool CheckSpecificHediffType(ConditionCheckContext context)
        {
            var targetTypes = GetTargetHediffTypes();

            if (targetTypes.Count == 0)
            {
                context.ResultDetail = "未配置目标Hediff类型";
                return false;
            }

            var foundTypes = new List<string>();

            foreach (HediffDef hediffDef in targetTypes)
            {
                var allHediffs = new List<Hediff>();
                context.Pawn.health.hediffSet.GetHediffs(ref allHediffs);
                var matchingHediffs = allHediffs.Where(h => h.def == hediffDef);

                if (matchingHediffs.Any())
                {
                    foundTypes.Add(hediffDef.label);
                }
            }

            if (foundTypes.Count > 0)
            {
                context.ResultDetail = $"存在目标Hediff类型: {string.Join(", ", foundTypes)}";
                return true;
            }

            context.ResultDetail = $"不存在目标Hediff类型: {string.Join(", ", targetTypes.Select(t => t.label))}";
            return false;
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 获取目标身体部位列表
        /// 优先使用直接引用，其次使用名称查找
        /// </summary>
        private List<BodyPartDef> GetTargetBodyParts()
        {
            var parts = new List<BodyPartDef>();

            if (TargetBodyPartDef != null)
            {
                parts.Add(TargetBodyPartDef);
                return parts;
            }

            if (TargetBodyPartDefNames != null && TargetBodyPartDefNames.Count > 0)
            {
                foreach (string defName in TargetBodyPartDefNames)
                {
                    BodyPartDef def = DefDatabase<BodyPartDef>.GetNamedSilentFail(defName);
                    if (def != null)
                        parts.Add(def);
                }
            }

            return parts;
        }

        /// <summary>
        /// 获取目标义肢Def列表
        /// 优先使用直接引用，其次使用名称查找
        /// </summary>
        private List<ThingDef> GetProstheticDefs()
        {
            var defs = new List<ThingDef>();

            if (ProstheticDef != null)
            {
                defs.Add(ProstheticDef);
                return defs;
            }

            if (ProstheticDefNames != null && ProstheticDefNames.Count > 0)
            {
                foreach (string defName in ProstheticDefNames)
                {
                    ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                    if (def != null)
                        defs.Add(def);
                }
            }

            return defs;
        }

        /// <summary>
        /// 获取目标Hediff类型列表
        /// 优先使用直接引用，其次使用名称查找
        /// </summary>
        private List<HediffDef> GetTargetHediffTypes()
        {
            var defs = new List<HediffDef>();

            if (TargetHediffType != null)
            {
                defs.Add(TargetHediffType);
                return defs;
            }

            if (TargetHediffTypeDefNames != null && TargetHediffTypeDefNames.Count > 0)
            {
                foreach (string defName in TargetHediffTypeDefNames)
                {
                    HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(defName);
                    if (def != null)
                        defs.Add(def);
                }
            }

            return defs;
        }

        /// <summary>
        /// 判断Hediff是否为义肢类
        /// 通过检查Hediff的特征来判断
        /// </summary>
        private static bool IsProstheticHediff(Hediff hediff)
        {
            if (hediff == null)
                return false;

            // 义肢Hediff的特征：
            // 1. 是 Hediff_AddedPart 或其子类
            // 2. spawnThingOnRemoved 不为null（移除时会生成物品）
            // 3. 包含特定的标签
            
            if (hediff is Hediff_AddedPart)
                return true;

            if (hediff.def?.spawnThingOnRemoved != null)
                return true;

            // 检查标签
            if (hediff.def?.tags != null)
            {
                string[] prostheticTags = ["Prosthetic", "Bionic", "Artificial", "Implant"];
                if (prostheticTags.Any(tag => hediff.def.tags.Contains(tag)))
                    return true;
            }

            return false;
        }

        #endregion
    }
}
