using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 精神能力使用检测器
    /// 检测是否使用了精神能力或灵能仪式（如奴役、记忆抹除、年龄修改等）
    /// 
    /// 核心逻辑：
    /// 1. 监听灵能仪式完成事件（PsychicRitualToil.Complete()）
    /// 2. 监听精神能力施放事件（Ability.TryCastComplete等）
    /// 3. 检查使用的具体类型是否在监控列表中
    /// 4. 可配置：目标能力列表、施法者/目标过滤条件等
    /// 
    /// 支持的精神能力类型：
    /// 
    /// 【灵能仪式类】（Biotech DLC）：
    /// - Chronophagy (时间吞噬) - 年龄修改，吞噬他人的生命时间
    /// - Brainwipe (脑白质切除) - 记忆抹除，清除角色的记忆
    /// - Philophagy (灵魂吞噬) - 奴役仪式，将角色变为奴隶
    /// - Psychophagy (心智吞噬) - 另一种奴役仪式
    /// 
    /// 【精神能力类】：
    /// - 各种精神控制、心灵感应能力
    /// - 奴隶相关的能力
    /// - 其他可配置的能力Def
    /// 
    /// 应用场景：
    /// - "灵能抗性"特性：被精神能力targeting时减少效果
    /// - "心灵敏感"特性：感知到附近灵能仪式时获得预警
    /// - "反奴役"特性：看到他人被奴役时触发愤怒或救援任务
    /// - 苦难点系统：频繁使用灵能能力 → 精神污染 → 特性变化
    /// 
    /// 参考 Geneva Checklist 的 CrimeChecker_MentalAbility:
    /// - OnCastAbility(abilityDefName, target) → 检测奴役能力
    /// - OnRitualToilComplete(ritual, toil) → 检测Philophagy/Psychophagy/Chronophagy/Brainwipe
    /// </summary>
    public class PawnMentalAbilityChecker : CombatEthicsCheckerBase
    {
        #region 配置属性

        #region 灵能仪式配置

        /// <summary>
        /// 要监控的灵能仪式步骤类型列表
        /// 当这些类型的仪式步骤完成时触发检测
        /// 支持通过XML配置自定义
        /// </summary>
        public List<PsychicRitualRoleDef> TargetRitualRoleDefs { get; set; }

        /// <summary>
        /// 目标仪式步骤类型名称列表（备用）
        /// 用于XML字符串配置，优先级低于 TargetRitualRoleDefs
        /// </summary>
        public List<string> TargetRitualRoleDefNames { get; set; }

        /// <summary>
        /// 是否监控年龄修改仪式 (Chronophagy)
        /// true = 检测时间吞噬仪式
        /// 默认true
        /// </summary>
        public bool CheckAgeAlteration { get; set; } = true;

        /// <summary>
        /// 是否监控记忆抹除仪式 (Brainwipe)
        /// true = 检测脑白质切除仪式
        /// 默认true
        /// </summary>
        public bool CheckMemoryAlteration { get; set; } = true;

        /// <summary>
        /// 是否监控奴役仪式 (Philophagy / Psychophagy)
        /// true = 检测灵魂/心智吞噬仪式
        /// 默认true
        /// </summary>
        public bool CheckEnslavement { get; set; } = true;

        #endregion

        #region 精神能力配置

        /// <summary>
        /// 要监控的精神能力定义列表
        /// 当这些能力被施放时触发检测
        /// 支持通过XML配置自定义
        /// </summary>
        public List<AbilityDef> TargetAbilityDefs { get; set; }

        /// <summary>
        /// 目标能力定义名称列表（备用）
        /// 用于XML字符串配置，优先级低于 TargetAbilityDefs
        /// </summary>
        public List<string> TargetAbilityDefNames { get; set; }

        /// <summary>
        /// 是否包含所有奴役相关的能力
        /// true = 自动检测所有与奴役相关的能力Def
        /// 默认false（需要明确指定）
        /// </summary>
        public bool IncludeAllEnslavementAbilities { get; set; } = false;

        #endregion

        #region 过滤条件

        /// <summary>
        /// 是否只检测敌方施法者的行为
        /// true = 只关心敌人使用精神能力
        /// false = 检测所有单位（包括殖民者）
        /// 默认false（通常需要知道己方也使用了）
        /// </summary>
        public bool CheckOnlyEnemyCaster { get; set; } = false;

        /// <summary>
        /// 是否只检测针对非玩家派系的使用
        /// true = 只检测对NPC使用精神能力
        /// false = 检测所有目标（包括玩家派系）
        /// 默认true（符合战争罪定义）
        /// </summary>
        public bool CheckOnlyOnNonPlayerFaction { get; set; } = true;

        /// <summary>
        /// 是否忽略对动物/非人类种族使用精神能力
        /// true = 动物不算违规目标
        /// false = 对动物使用也算违规
        /// 默认true（通常不关注动物权利问题）
        /// </summary>
        public bool IgnoreNonHumanlikeTargets { get; set; } = true;

        #endregion

        #endregion

        #region 基础属性

        public override CombatEthicsCheckMode EthicsMode => CombatEthicsCheckMode.UseMentalAbility;

        public override string CheckerId => "PawnMentalAbility";

        public override string Label => "精神能力使用检测";

        public override string Description => 
            "检测精神能力或灵能仪式的使用（如奴役、记忆抹除、年龄修改等）。" +
            "这些行为可能涉及严重的伦理问题。";

        /// <summary>
        /// 解析后的缓存数据（避免重复查找）
        /// </summary>
        private List<PsychicRitualRoleDef> resolvedRitualRoles;
        private List<AbilityDef> resolvedAbilityDefs;

        #endregion

        #region 初始化

        /// <summary>
        /// 解析并缓存配置的定义
        /// 支持延迟初始化，在首次使用时调用
        /// </summary>
        private void ResolveDefs()
        {
            if (resolvedRitualRoles != null && resolvedAbilityDefs != null)
                return;

            // 解析灵能仪式角色
            ResolveRitualRoleDefs();

            // 解析精神能力
            ResolveAbilityDefs();
        }

        /// <summary>
        /// 解析灵能仪式角色定义
        /// </summary>
        private void ResolveRitualRoleDefs()
        {
            resolvedRitualRoles = [];

            // 如果启用了默认的仪式类型检查
            if (CheckAgeAlteration || CheckMemoryAlteration || CheckEnslavement)
            {
                // 尝试添加常见的仪式步骤类型
                if (CheckAgeAlteration)
                {
                    TryAddRitualRole("Victim");  // Chronophagy 的受害者角色
                }
                if (CheckMemoryAlteration)
                {
                    TryAddRitualRole("Target");   // Brainwipe 的目标角色
                }
                if (CheckEnslavement)
                {
                    TryAddRitualRole("Victim");  // Philophagy 的受害者角色
                    TryAddRitualRole("Target");   // Psychophagy 的目标角色
                }
            }

            // 添加用户配置的角色
            if (TargetRitualRoleDefs != null)
            {
                foreach (var roleDef in TargetRitualRoleDefs)
                {
                    if (roleDef != null && !resolvedRitualRoles.Contains(roleDef))
                    {
                        resolvedRitualRoles.Add(roleDef);
                    }
                }
            }

            // 通过名称添加
            if (TargetRitualRoleDefNames != null)
            {
                foreach (string defName in TargetRitualRoleDefNames)
                {
                    PsychicRitualRoleDef roleDef = DefDatabase<PsychicRitualRoleDef>.GetNamedSilentFail(defName);
                    if (roleDef != null && !resolvedRitualRoles.Contains(roleDef))
                    {
                        resolvedRitualRoles.Add(roleDef);
                    }
                }
            }
        }

        /// <summary>
        /// 解析精神能力定义
        /// </summary>
        private void ResolveAbilityDefs()
        {
            resolvedAbilityDefs = [];

            // 添加用户配置的能力
            if (TargetAbilityDefs != null)
            {
                foreach (var abilityDef in TargetAbilityDefs)
                {
                    if (abilityDef != null && !resolvedAbilityDefs.Contains(abilityDef))
                    {
                        resolvedAbilityDefs.Add(abilityDef);
                    }
                }
            }

            // 通过名称添加
            if (TargetAbilityDefNames != null)
            {
                foreach (string defName in TargetAbilityDefNames)
                {
                    AbilityDef abilityDef = DefDatabase<AbilityDef>.GetNamedSilentFail(defName);
                    if (abilityDef != null && !resolvedAbilityDefs.Contains(abilityDef))
                    {
                        resolvedAbilityDefs.Add(abilityDef);
                    }
                }
            }

            // 如果启用自动包含奴役能力
            if (IncludeAllEnslavementAbilities)
            {
                AddEnslavementAbilities();
            }
        }

        /// <summary>
        /// 安全地添加仪式角色定义
        /// </summary>
        private void TryAddRitualRole(string defName)
        {
            if (string.IsNullOrEmpty(defName))
                return;

            PsychicRitualRoleDef roleDef = DefDatabase<PsychicRitualRoleDef>.GetNamedSilentFail(defName);
            if (roleDef != null && !resolvedRitualRoles.Contains(roleDef))
            {
                resolvedRitualRoles.Add(roleDef);
            }
        }

        /// <summary>
        /// 自动查找并添加所有奴役相关的能力
        /// 通过扫描AbilityDef数据库中包含特定关键词的能力
        /// </summary>
        private void AddEnslavementAbilities()
        {
            try
            {
                var enslavementKeywords = new[] { "enslave", "enslavement", "slave", "subdue", "captivate" };
                
                foreach (AbilityDef abilityDef in DefDatabase<AbilityDef>.AllDefs)
                {
                    if (abilityDef == null)
                        continue;

                    string defNameLower = abilityDef.defName.ToLower();
                    
                    if (enslavementKeywords.Any(keyword => defNameLower.Contains(keyword)))
                    {
                        if (!resolvedAbilityDefs.Contains(abilityDef))
                        {
                            resolvedAbilityDefs.Add(abilityDef);
                            DebugLog($"自动添加奴役能力: {abilityDef.defName}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning($"[PawnMentalAbility] 自动查找奴役能力失败: {ex}");
            }
        }

        #endregion

        #region 核心检测逻辑（重写基类方法）

        protected override bool DoCheck(ConditionCheckContext context)
        {
            // 此检测器主要通过事件驱动，DoCheck方法主要用于手动测试
            // 实际的逻辑在 OnAbilityUsed 和 OnRitualComplete 中
            return false;
        }

        /// <summary>
        /// 处理精神能力使用事件
        /// 由CombatEthicsEventBridge.NotifyAbilityUsed()调用
        /// </summary>
        public override bool OnAbilityUsed(Pawn caster, Pawn target, AbilityDef abilityDef)
        {
            // 安全检查
            if (caster == null || abilityDef == null)
                return false;

            // 过滤条件：只检测敌方施法者
            if (CheckOnlyEnemyCaster && !caster.HostileTo(Faction.OfPlayer))
                return false;

            // 过滤条件：忽略非人类目标
            if (IgnoreNonHumanlikeTargets && target != null && !target.RaceProps.Humanlike)
                return false;

            // 解析配置
            ResolveDefs();

            // 核心检查：验证能力是否在监控列表中
            if (!IsAbilityMonitored(abilityDef))
            {
                DebugLog($"能力 {abilityDef.defName} 不在监控列表中");
                return false;
            }

            // 创建上下文并触发检测
            var context = new ConditionCheckContext(target ?? caster)
            {
                Instigator = caster,
                Source = "MentalAbility_Ability"
            };
            context.ExtraData["AbilityDef"] = abilityDef;

            context.ResultDetail = FormatAbilityResult(caster, target, abilityDef);

            OnConditionMet(context);
            return true;
        }

        /// <summary>
        /// 处理灵能仪式完成事件
        /// 由CombatEthicsEventBridge.NotifyRitualComplete()调用
        /// </summary>
        public override bool OnRitualComplete(PsychicRitual ritual, PsychicRitualToil toil)
        {
            // 安全检查
            if (ritual == null || toil == null)
                return false;

            // 解析配置
            ResolveDefs();

            // 核心检查：验证仪式步骤类型是否在监控列表中
            string ritualType = IdentifyRitualType(toil);
            
            if (!IsRitualMonitored(toil, ritualType))
            {
                DebugLog($"仪式步骤 {toil.GetType().Name} ({ritualType}) 不在监控列表中");
                return false;
            }

            // 获取目标Pawn
            Pawn target = GetRitualTarget(ritual);
            if (target == null)
            {
                DebugLog($"无法获取仪式目标");
                return false;
            }

            // 过滤条件：只检测针对非玩家派系的仪式
            if (CheckOnlyOnNonPlayerFaction && target.HomeFaction?.IsPlayer == true)
            {
                DebugLog($"目标 {target.Name} 属于玩家派系，跳过");
                return false;
            }

            // 过滤条件：忽略非人类目标
            if (IgnoreNonHumanlikeTargets && !target.RaceProps.Humanlike)
            {
                DebugLog($"目标 {target.Name} 非人类，跳过");
                return false;
            }

            // 创建上下文并触发检测
            var context = new ConditionCheckContext(target)
            {
                Source = "MentalAbility_Ritual"
            };
            context.ExtraData["RitualType"] = ritualType;
            context.ExtraData["ToilType"] = toil.GetType().Name;

            context.ResultDetail = FormatRitualResult(target, toil, ritualType);

            OnConditionMet(context);
            return true;
        }

        #endregion

        #region 核心判断方法

        /// <summary>
        /// 判断能力是否在监控列表中
        /// </summary>
        private bool IsAbilityMonitored(AbilityDef abilityDef)
        {
            if (abilityDef == null || resolvedAbilityDefs == null || resolvedAbilityDefs.Count == 0)
                return false;

            return resolvedAbilityDefs.Contains(abilityDef);
        }

        /// <summary>
        /// 判断仪式步骤是否在监控列表中
        /// </summary>
        private bool IsRitualMonitored(PsychicRitualToil toil, string ritualType)
        {
            if (toil == null)
                return false;

            // 检查具体的仪式步骤类型
            return ritualType switch
            {
                "Chronophagy" => CheckAgeAlteration,
                "Brainwipe" => CheckMemoryAlteration,
                "Philophagy" or "Psychophagy" => CheckEnslavement,
                _ => resolvedRitualRoles != null && resolvedRitualRoles.Count > 0,// 对于未知类型，检查是否有匹配的角色定义
            };
        }

        /// <summary>
        /// 识别仪式步骤的类型
        /// 基于toil的具体类型进行判断
        /// </summary>
        private string IdentifyRitualType(PsychicRitualToil toil)
        {
            if (toil == null)
                return "Unknown";

            string toilTypeName = toil.GetType().FullName ?? "";

            if (toilTypeName.Contains("Chronophagy") || toilTypeName.Contains("chronophagy"))
                return "Chronophagy";
            if (toilTypeName.Contains("Brainwipe") || toilTypeName.Contains("brainwipe"))
                return "Brainwipe";
            if (toilTypeName.Contains("Philophagy") || toilTypeName.Contains("philophagy"))
                return "Philophagy";
            if (toilTypeName.Contains("Psychophagy") || toilTypeName.Contains("psychophagy"))
                return "Psychophagy";

            return "Other";
        }

        /// <summary>
        /// 获取仪式的目标Pawn
        /// 尝试从仪式分配中获取受害者/目标
        /// </summary>
        private Pawn GetRitualTarget(PsychicRitual ritual)
        {
            if (ritual?.assignments == null)
                return null;

            // 尝试获取第一个分配的目标
            if (resolvedRitualRoles != null && resolvedRitualRoles.Count > 0)
            {
                foreach (var roleDef in resolvedRitualRoles)
                {
                    if (roleDef != null)
                    {
                        Pawn assigned = ritual.assignments.FirstAssignedPawn(roleDef);
                        if (assigned != null)
                            return assigned;
                    }
                }
            }

            // 备用方案：尝试通用的角色名
            TryGetRitualTargetByName(ritual, "Victim", out Pawn victim);
            if (victim != null) return victim;

            TryGetRitualTargetByName(ritual, "Target", out Pawn target);
            if (target != null) return target;

            return null;
        }

        /// <summary>
        /// 尝试通过角色名称获取仪式目标
        /// </summary>
        private bool TryGetRitualTargetByName(PsychicRitual ritual, string roleName, out Pawn result)
        {
            result = null;
            try
            {
                var roleDef = DefDatabase<PsychicRitualRoleDef>.GetNamedSilentFail(roleName);
                if (roleDef != null)
                {
                    result = ritual.assignments.FirstAssignedPawn(roleDef);
                    return result != null;
                }
            }
            catch
            {
                // 忽略错误
            }
            return false;
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 格式化能力检测结果详情
        /// </summary>
        private string FormatAbilityResult(Pawn caster, Pawn target, AbilityDef abilityDef)
        {
            return $"使用精神能力 | 施法者: {caster.Name?.ToStringFull ?? "未知"}" +
                   (target != null ? $" | 目标: {target.Name?.ToStringFull ?? "未知"}" : "") +
                   $" | 能力: {abilityDef.label} ({abilityDef.defName})";
        }

        /// <summary>
        /// 格式化仪式检测结果详情
        /// </summary>
        private string FormatRitualResult(Pawn target, PsychicRitualToil toil, string ritualType)
        {
            return $"执行灵能仪式 | 类型: {ritualType}" +
                   $" | 目标: {target.Name?.ToStringFull ?? "未知"}" +
                   $" | 仪式步骤: {toil.GetType().Name}";
        }

        /// <summary>
        /// 输出调试日志
        /// </summary>
        private void DebugLog(string message)
        {
            CombatEthicsEventBridge.DebugLog($"[PawnMentalAbility] {message}");
        }

        /// <summary>
        /// 获取当前生效的监控数量（用于调试）
        /// </summary>
        public void GetMonitoringStats(out int ritualCount, out int abilityCount)
        {
            ResolveDefs();
            ritualCount = resolvedRitualRoles?.Count ?? 0;
            abilityCount = resolvedAbilityDefs?.Count ?? 0;
        }

        #endregion
    }
}
