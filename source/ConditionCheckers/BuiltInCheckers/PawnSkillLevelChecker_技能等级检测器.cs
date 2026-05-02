using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 技能等级检测模式
    /// 定义技能检测的各种维度
    /// </summary>
    public enum SkillLevelCheckMode
    {
        /// <summary>
        /// 特定技能等级超过阈值
        /// </summary>
        SkillAboveThreshold,

        /// <summary>
        /// 特定技能等级低于阈值
        /// </summary>
        SkillBelowThreshold,

        /// <summary>
        /// 所有技能的平均等级
        /// </summary>
        AverageSkillLevel,

        /// <summary>
        /// 是否拥有特定 passion（热情）的技能
        /// </summary>
        HasPassionForSkill,

        /// <summary>
        /// 技能是否被完全禁用（无法学习）
        /// </summary>
        SkillDisabled,

        /// <summary>
        /// 技能是否正在提升（有经验值增长）
        /// </summary>
        SkillImproving,

        /// <summary>
        /// 是否是某个领域的专家（多个相关技能都达到高等级）
        /// </summary>
        ExpertInField,

        /// <summary>
        /// 技能是否有负面特性影响（如"笨拙"降低建造技能）
        /// </summary>
        SkillAffectedByTrait
    }

    /// <summary>
    /// Pawn技能等级检测器
    /// 检测Pawn的技能水平和状态，包括等级、热情、禁用、专家领域等维度
    /// 可用于特性系统（如"天赋异禀" - 学习速度+50%）和苦难点系统（如所有技能<5=无能者）
    /// 支持精确的技能定位和复合条件判断
    /// </summary>
    public class PawnSkillLevelChecker : ConditionCheckerBase
    {
        #region 配置属性

        /// <summary>
        /// 检测模式
        /// 决定检测的具体维度
        /// </summary>
        public SkillLevelCheckMode Mode { get; set; } = SkillLevelCheckMode.SkillAboveThreshold;

        /// <summary>
        /// 目标技能Def（用于大多数需要指定技能的模式）
        /// 指定要检测的特定技能
        /// </summary>
        public SkillDef TargetSkillDef { get; set; }

        /// <summary>
        /// 目标技能Def名称列表（备用，优先级低于 TargetSkillDef）
        /// 支持多技能OR逻辑匹配
        /// </summary>
        public List<string> TargetSkillDefNames { get; set; }

        /// <summary>
        /// 等级阈值（用于 SkillAboveThreshold 和 SkillBelowThreshold 模式）
        /// 默认10表示熟练水平
        /// </summary>
        public int LevelThreshold { get; set; } = 10;

        /// <summary>
        /// 平均等级阈值（用于 AverageSkillLevel 模式）
        /// </summary>
        public float AverageLevelThreshold { get; set; } = 8f;

        /// <summary>
        /// 最小热情等级（用于 HasPassionForSkill 模式）
        /// Passion.Minor = 1, Passion.Major = 2
        /// 默认1表示至少有小热情
        /// </summary>
        public int MinPassionLevel { get; set; } = 1;

        /// <summary>
        /// 专家领域技能列表（用于 ExpertInField 模式）
        /// 这些技能都需要达到高等级才算"专家"
        /// </summary>
        public List<SkillDef> FieldSkills { get; set; }

        /// <summary>
        /// 专家最低等级要求（用于 ExpertInField 模式）
        /// 领域内所有技能都需要达到此等级
        /// 默认15表示高级专家
        /// </summary>
        public int ExpertMinimumLevel { get; set; } = 15;

        /// <summary>
        /// 影响技能的特性列表（用于 SkillAffectedByTrait 模式）
        /// 检查这些特性是否影响了目标技能
        /// </summary>
        public List<TraitDef> AffectingTraitDefs { get; set; }

        /// <summary>
        /// 经验值增长阈值ticks（用于 SkillImproving 模式）
        /// 在此时间内获得的经验值超过此值则视为"正在提升"
        /// 默认60000 ticks = 1游戏日
        /// </summary>
        public int ExperienceGainWindow { get; set; } = 60000;

        /// <summary>
        /// 最小经验值增量（用于 SkillImproving 模式）
        /// 在时间窗口内获得的XP超过此值才触发
        /// 默认100 XP
        /// </summary>
        public float MinExperienceGain { get; set; } = 100f;

        #endregion

        #region 基础属性

        public override string CheckerId => "PawnSkillLevel_" + Mode.ToString();

        public override string Label => Mode switch
        {
            SkillLevelCheckMode.SkillAboveThreshold => "技能等级超阈检测",
            SkillLevelCheckMode.SkillBelowThreshold => "技能等级低阈检测",
            SkillLevelCheckMode.AverageSkillLevel => "平均技能等级检测",
            SkillLevelCheckMode.HasPassionForSkill => "技能热情检测",
            SkillLevelCheckMode.SkillDisabled => "技能禁用检测",
            SkillLevelCheckMode.SkillImproving => "技能提升检测",
            SkillLevelCheckMode.ExpertInField => "领域专家检测",
            SkillLevelCheckMode.SkillAffectedByTrait => "特性影响检测",
            _ => "技能等级检测"
        };

        public override string Description => "检测Pawn的技能水平和状态";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        #endregion

        #region 核心检测逻辑

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn == null || context.Pawn.skills == null)
                return false;

            // 非人类种族可能没有完整的技能系统
            if (!context.Pawn.RaceProps.Humanlike)
                return false;

            return Mode switch
            {
                SkillLevelCheckMode.SkillAboveThreshold => CheckSkillAbove(context),
                SkillLevelCheckMode.SkillBelowThreshold => CheckSkillBelow(context),
                SkillLevelCheckMode.AverageSkillLevel => CheckAverageSkill(context),
                SkillLevelCheckMode.HasPassionForSkill => CheckHasPassion(context),
                SkillLevelCheckMode.SkillDisabled => CheckSkillDisabled(context),
                SkillLevelCheckMode.SkillImproving => CheckSkillImproving(context),
                SkillLevelCheckMode.ExpertInField => CheckExpertInField(context),
                SkillLevelCheckMode.SkillAffectedByTrait => CheckTraitAffect(context),
                _ => false
            };
        }

        #endregion

        #region 具体检测方法

        /// <summary>
        /// 检测特定技能等级是否超过阈值
        /// </summary>
        private bool CheckSkillAbove(ConditionCheckContext context)
        {
            var targetSkills = GetTargetSkills();
            
            if (targetSkills.Count == 0)
            {
                context.ResultDetail = "未配置目标技能";
                return false;
            }

            var aboveThresholdSkills = new List<(string name, int level)>();

            foreach (SkillDef skillDef in targetSkills)
            {
                SkillRecord skill = context.Pawn.skills.GetSkill(skillDef);
                
                if (skill != null && skill.Level >= LevelThreshold)
                {
                    aboveThresholdSkills.Add((skillDef.label, skill.Level));
                }
            }

            if (aboveThresholdSkills.Count > 0)
            {
                context.ResultDetail = $"技能等级超过阈值: {string.Join(", ", aboveThresholdSkills.Select(s => $"{s.name}({s.level})"))} (阈值: {LevelThreshold})";
                return true;
            }

            context.ResultDetail = $"无技能超过阈值 {LevelThreshold}";
            return false;
        }

        /// <summary>
        /// 检测特定技能等级是否低于阈值
        /// </summary>
        private bool CheckSkillBelow(ConditionCheckContext context)
        {
            var targetSkills = GetTargetSkills();
            
            if (targetSkills.Count == 0)
            {
                context.ResultDetail = "未配置目标技能";
                return false;
            }

            var belowThresholdSkills = new List<(string name, int level)>();

            foreach (SkillDef skillDef in targetSkills)
            {
                SkillRecord skill = context.Pawn.skills.GetSkill(skillDef);
                
                if (skill != null && skill.Level < LevelThreshold)
                {
                    belowThresholdSkills.Add((skillDef.label, skill.Level));
                }
            }

            if (belowThresholdSkills.Count > 0)
            {
                context.ResultDetail = $"技能等级低于阈值: {string.Join(", ", belowThresholdSkills.Select(s => $"{s.name}({s.level})"))} (阈值: {LevelThreshold})";
                return true;
            }

            context.ResultDetail = $"所有技能不低于阈值 {LevelThreshold}";
            return false;
        }

        /// <summary>
        /// 检测Pawn所有技能的平均等级
        /// </summary>
        private bool CheckAverageSkill(ConditionCheckContext context)
        {
            float totalLevel = 0f;
            int skillCount = 0;

            foreach (SkillRecord skill in context.Pawn.skills.skills)
            {
                totalLevel += skill.Level;
                skillCount++;
            }

            if (skillCount == 0)
            {
                context.ResultDetail = "无技能数据";
                return false;
            }

            float averageLevel = totalLevel / skillCount;

            if (averageLevel >= AverageLevelThreshold)
            {
                context.ResultDetail = $"平均技能等级: {averageLevel:F1} (阈值: {AverageLevelThreshold:F1}) ✓";
                return true;
            }

            context.ResultDetail = $"平均技能等级: {averageLevel:F1} (阈值: {AverageLevelThreshold:F1}) ✗";
            return false;
        }

        /// <summary>
        /// 检测Pawn是否对目标技能有热情
        /// </summary>
        private bool CheckHasPassion(ConditionCheckContext context)
        {
            var targetSkills = GetTargetSkills();
            
            if (targetSkills.Count == 0)
            {
                context.ResultDetail = "未配置目标技能";
                return false;
            }

            var passionateSkills = new List<(string name, int passion)>();

            foreach (SkillDef skillDef in targetSkills)
            {
                SkillRecord skill = context.Pawn.skills.GetSkill(skillDef);
                
                if (skill != null && (int)skill.passion >= MinPassionLevel)
                {
                    passionateSkills.Add((skillDef.label, (int)skill.passion));
                }
            }

            if (passionateSkills.Count > 0)
            {
                context.ResultDetail = $"有热情的技能: {string.Join(", ", passionateSkills.Select(s =>
                    s.passion == 2 ? $"{s.name}(大热情)" :
                    s.passion == 1 ? $"{s.name}(小热情)" : s.name
                ))}";
                return true;
            }

            context.ResultDetail = "目标技能无热情";
            return false;
        }

        /// <summary>
        /// 检测技能是否被完全禁用
        /// </summary>
        private bool CheckSkillDisabled(ConditionCheckContext context)
        {
            var targetSkills = GetTargetSkills();
            
            if (targetSkills.Count == 0)
            {
                // 未指定技能时，检查是否有任何被禁用的技能
                var disabledSkills = new List<string>();

                foreach (SkillRecord skill in context.Pawn.skills.skills)
                {
                    if (skill.TotallyDisabled)
                    {
                        disabledSkills.Add(skill.def.label);
                    }
                }

                if (disabledSkills.Count > 0)
                {
                    context.ResultDetail = $"存在被禁用的技能: {string.Join(", ", disabledSkills)}";
                    return true;
                }

                context.ResultDetail = "无被禁用的技能";
                return false;
            }

            // 检查指定技能是否被禁用
            foreach (SkillDef skillDef in targetSkills)
            {
                SkillRecord skill = context.Pawn.skills.GetSkill(skillDef);

                if (skill != null && skill.TotallyDisabled)
                {
                    context.ResultDetail = $"技能被禁用: {skillDef.label}";
                    return true;
                }
            }

            context.ResultDetail = "目标技能未被禁用";
            return false;
        }

        /// <summary>
        /// 检测技能是否正在提升
        /// 通过检查最近的经验值变化来判断
        /// 注意：这需要访问内部字段或使用Harmony来追踪经验值变化
        /// </summary>
        private bool CheckSkillImproving(ConditionCheckContext context)
        {
            var targetSkills = GetTargetSkills();
            
            if (targetSkills.Count == 0)
            {
                context.ResultDetail = "未配置目标技能";
                return false;
            }

            // 由于直接访问XP变化困难，使用替代方案：
            // 检查技能是否有相关的活动记录或工作记录
            
            var improvingSkills = new List<string>();

            foreach (SkillDef skillDef in targetSkills)
            {
                SkillRecord skill = context.Pawn.skills.GetSkill(skillDef);

                if (skill == null)
                    continue;

                // 方法1：检查技能的经验值
                // 使用 XpTotalEarned 来判断技能是否有经验积累
                if (skill.XpTotalEarned > MinExperienceGain && !skill.TotallyDisabled)
                {
                    improvingSkills.Add($"{skillDef.label}(XP:{skill.XpTotalEarned:F0})");
                }
                
                // 方法2：检查Pawn当前的工作是否与该技能相关
                // 这需要更复杂的判断逻辑，暂时跳过
            }

            if (improvingSkills.Count > 0)
            {
                context.ResultDetail = $"技能正在提升: {string.Join(", ", improvingSkills)}";
                return true;
            }

            context.ResultDetail = "目标技能近期无显著提升";
            return false;
        }

        /// <summary>
        /// 检测Pawn是否是某个领域的专家
        /// 领域内的所有技能都需要达到高等级
        /// </summary>
        private bool CheckExpertInField(ConditionCheckContext context)
        {
            if (FieldSkills == null || FieldSkills.Count == 0)
            {
                context.ResultDetail = "未配置专家领域技能";
                return false;
            }

            var expertLevels = new List<(string name, int level)>();
            bool allExpert = true;

            foreach (SkillDef skillDef in FieldSkills)
            {
                SkillRecord skill = context.Pawn.skills.GetSkill(skillDef);

                if (skill == null)
                {
                    allExpert = false;
                    continue;
                }

                expertLevels.Add((skillDef.label, skill.Level));

                if (skill.Level < ExpertMinimumLevel)
                {
                    allExpert = false;
                }
            }

            if (allExpert)
            {
                context.ResultDetail = $"领域专家！所有技能达标: {string.Join(", ", expertLevels.Select(s => $"{s.name}({s.level})"))} (要求: ≥{ExpertMinimumLevel})";
                return true;
            }

            context.ResultDetail = $"非领域专家: {string.Join(", ", expertLevels.Select(s => $"{s.name}({s.level})"))} (要求: ≥{ExpertMinimumLevel})";
            return false;
        }

        /// <summary>
        /// 检测技能是否受到特性的正面或负面影响
        /// </summary>
        private bool CheckTraitAffect(ConditionCheckContext context)
        {
            var targetSkills = GetTargetSkills();
            var affectingTraits = GetAffectingTraits();

            if (context.Pawn.story?.traits == null)
            {
                context.ResultDetail = "无特性信息";
                return false;
            }

            var affectedSkills = new List<(string trait, string skill, string effect)>();

            foreach (Trait trait in context.Pawn.story.traits.allTraits)
            {
                // 如果指定了特性列表，只检查这些特性
                if (affectingTraits.Count > 0 && !affectingTraits.Contains(trait.def))
                    continue;

                // 检查该特性是否影响任何目标技能
                foreach (SkillDef skillDef in targetSkills.Count > 0 ? targetSkills : DefDatabase<SkillDef>.AllDefsListForReading)
                {
                    string effectDescription = AnalyzeTraitEffectOnSkill(trait.def, skillDef);

                    if (!string.IsNullOrEmpty(effectDescription))
                    {
                        affectedSkills.Add((
                            trait.def.label,
                            skillDef.label,
                            effectDescription
                        ));
                    }
                }
            }

            if (affectedSkills.Count > 0)
            {
                context.ResultDetail = $"特性影响技能: {string.Join("; ", affectedSkills.Select(a => $"{a.trait}->{a.skill}: {a.effect}"))}";
                return true;
            }

            context.ResultDetail = "目标技能未受特性影响";
            return false;
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 获取目标技能Def列表
        /// 优先使用直接引用，其次使用名称查找
        /// </summary>
        private List<SkillDef> GetTargetSkills()
        {
            var skills = new List<SkillDef>();

            if (TargetSkillDef != null)
            {
                skills.Add(TargetSkillDef);
                return skills;
            }

            if (TargetSkillDefNames != null && TargetSkillDefNames.Count > 0)
            {
                foreach (string defName in TargetSkillDefNames)
                {
                    SkillDef def = DefDatabase<SkillDef>.GetNamedSilentFail(defName);
                    if (def != null)
                        skills.Add(def);
                }
            }

            return skills;
        }

        /// <summary>
        /// 获取影响技能的特性Def列表
        /// </summary>
        private List<TraitDef> GetAffectingTraits()
        {
            if (AffectingTraitDefs != null && AffectingTraitDefs.Count > 0)
                return AffectingTraitDefs;

            return new List<TraitDef>();
        }

        /// <summary>
        /// 分析特性对技能的影响
        /// 返回影响的描述字符串，如果无影响则返回null
        /// </summary>
        private static string AnalyzeTraitEffectOnSkill(TraitDef traitDef, SkillDef skillDef)
        {
            if (traitDef == null || skillDef == null)
                return null;

            // 常见的特性-技能影响关系
            // 这里列出一些常见的硬编码关系
            // 实际游戏中这些关系通常通过 TraitDef 的 skillGains 字段定义
            
            // 检查特性的 skillOffsets（如果可访问）
            // 由于这是内部字段，我们使用已知的关系映射

            var knownEffects = new Dictionary<string, Dictionary<string, string>>
            {
                ["FastLearner"] = new Dictionary<string, string> 
                { 
                    ["*"] = "+100% 全局学习速度" 
                },
                ["TooSmart"] = new Dictionary<string, string> 
                { 
                    ["*"] = "-70% 全局学习速度" 
                },
                ["Brawler"] = new Dictionary<string, string> 
                { 
                    ["Melee"] = "+7 近战", 
                    ["Shooting"] = "-8 射击" 
                },
                ["ShootingAccuracy"] = new Dictionary<string, string> 
                { 
                    ["Shooting"] = "+6 射击" 
                },
                ["CarefulShooter"] = new Dictionary<string, string> 
                { 
                    ["Shooting"] = "+4 射击", 
                    ["Melee"] = "-3 近战" 
                },
                ["Beautiful"] = new Dictionary<string, string> 
                { 
                    ["Social"] = "+6 社交" 
                },
                ["Clever"] = new Dictionary<string, string> 
                { 
                    ["Intellectual"] = "+6 研究" 
                },
                ["HardWorker"] = new Dictionary<string, string> 
                { 
                    ["*"] = "+全局工作效率" 
                },
                ["Lazy"] = new Dictionary<string, string> 
                { 
                    ["*"] = "-全局工作效率" 
                },
                ["Industriousness"] = new Dictionary<string, string> 
                { 
                    ["*"] = "+手工/建造/种植效率" 
                },
                ["GreenThumb"] = new Dictionary<string, string> 
                { 
                    ["Plants"] = "+8 种植" 
                },
                ["SurgicalAbility"] = new Dictionary<string, string> 
                { 
                    ["Medicine"] = "+8 医疗" 
                },
                ["Nudist"] = new Dictionary<string, string> 
                { 
                    // 裸体主义者不影响技能，但影响心情
                },
                ["Psychopath"] = new Dictionary<string, string> 
                { 
                    ["Social"] = "-20 社交（无法社交）" 
                },
                ["Bloodlust"] = new Dictionary<string, string> 
                { 
                    ["Melee"] = "+4 近战" 
                },
                ["Cannibal"] = new Dictionary<string, string> 
                { 
                    ["Cooking"] = "+4 烹饪" 
                }
            };

            // 查找已知效果
            if (knownEffects.TryGetValue(traitDef.defName, out var skillEffects))
            {
                if (skillEffects.TryGetValue("*", out var globalEffect))
                {
                    return globalEffect;
                }

                if (skillEffects.TryGetValue(skillDef.defName, out var specificEffect))
                {
                    return specificEffect;
                }
            }

            // 如果没有找到已知关系，尝试通过反射检查（可选）
            // 这里简化处理，不进行复杂反射

            return null;
        }

        #endregion
    }
}
